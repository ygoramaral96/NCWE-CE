// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;
using NCWE.Core.MeshEditing;
using NCWE.Render;

namespace NCWE.Studio.Session;

// Openings that go with their window or door (EditorDocument.Openings): the box to cut for a piece,
// the wall it stands in, "Open the wall here" on a selection, and a piece dragged onto another
// wall, which closes the first and opens the second in the same undo step.
internal sealed partial class StudioSession
{
    // How far from the piece's middle its wall may be, past half the piece's own thickness (metres).
    private const float WallReach = .5f;

    // The opening for a piece whose box (its own game axes, unscaled) is given, in the piece's mesh
    // space. The thin horizontal side crosses the wall, the other is the width. The gap is world
    // metres; a piece standing on the floor (a door) has none below.
    internal static CutBoxOp OpeningFor(Bounds3 box, Vector3 scale, float gap, bool standing, float depth, bool jambs = true)
    {
        scale = Vector3.Abs(scale);
        var size = box.Size * scale;
        if (size.Z <= 0 || Math.Max(size.X, size.Y) <= 0) throw new InvalidOperationException("The piece has no measurable box.");
        bool thinIsY = size.Y <= size.X;
        float width = (thinIsY ? size.X : size.Y) + 2 * gap, height = size.Z + (standing ? gap : 2 * gap);
        var center = box.Center + new Vector3(0, 0, standing ? gap / 2 / scale.Z : 0);
        var half = new Vector3(width / 2 / (thinIsY ? scale.X : scale.Y), height / 2 / scale.Z, Math.Max(.01f, depth / 2) / (thinIsY ? scale.Y : scale.X));
        // Mesh space is the view's: up is Y, and the game's north is -Z.
        return new(Coordinates.GameToView(center), thinIsY ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), half, jambs);
    }

    // A loaded entity part's size in its entity's game axes.
    private Vector3 PartSize(EntityPart part)
    {
        var size = InstanceBounds.From(_assets[part.Mesh.Hash].Bounds, part.Local.ViewMatrix).Extents * 2;
        return new(size.X, size.Z, size.Y);
    }

    // The box of loaded pieces together, in the axes of the first (unscaled), or null. An entity
    // counts by the parts its opening is measured by.
    private Bounds3? PieceBox(IReadOnlyList<ScenePlacement> pieces, PlacementTransform frame, bool whole = false)
    {
        if (!Matrix4x4.Invert((frame with { Position = Vector3.Zero }).ViewMatrix, out var inverse)) return null;
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        void Add(Bounds3 bounds, Matrix4x4 local, PlacementTransform at)
        {
            var matrix = local * (at with { Position = at.Position - frame.Position }).ViewMatrix * inverse;
            for (int i = 0; i < 8; i++)
            {
                var corner = Coordinates.ViewToGame(Vector3.Transform(new((i & 1) == 0 ? bounds.Min.X : bounds.Max.X, (i & 2) == 0 ? bounds.Min.Y : bounds.Max.Y, (i & 4) == 0 ? bounds.Min.Z : bounds.Max.Z), matrix));
                min = Vector3.Min(min, corner); max = Vector3.Max(max, corner);
            }
        }
        foreach (var piece in pieces)
        {
            var parts = piece.Original?.EntityParts is { IsDefaultOrEmpty: false } own ? own : piece.Element is { } element ? ElementParts(element) : default;
            if (!parts.IsDefaultOrEmpty)
            {
                var loaded = parts.Where(part => _assets.ContainsKey(part.Mesh.Hash)).ToArray();
                // Half a door says nothing of its opening.
                if (loaded.Length < parts.Length && piece.Id == BuildGhostId) return null;
                foreach (int i in whole ? Enumerable.Range(0, loaded.Length) : WallFit.OpeningParts([.. loaded.Select(part => (part.Mesh.Path, PartSize(part)))])) Add(_assets[loaded[i].Mesh.Hash].Bounds, loaded[i].Local.ViewMatrix, piece.Transform);
            }
            else if (piece.Mesh is not null && _assets.TryGetValue(MeshKeyFor(piece.Id, piece.Mesh), out var mesh)) Add(mesh.Bounds, Matrix4x4.Identity, piece.Transform);
        }
        return float.IsFinite(min.X) ? new(min, max) : null;
    }

    // The wall an opening (in the piece's mesh space) goes through, with each module of it that the
    // opening reaches, and the cut in each: the nearest wall, or the one that already has the piece.
    // Empty: no wall there.
    internal List<(string Wall, CutBoxOp Cut)> WallAt(CutBoxOp opening, PlacementTransform at, IReadOnlySet<string> pieces, IReadOnlyCollection<string>? has = null, string? only = null)
    {
        var model = at.ViewMatrix; var half = WallFit.HalfOf(opening, at);
        Vector3 World(Vector3 local) => Coordinates.ViewToGame(Vector3.Transform(opening.Center + Vector3.Transform(local, opening.Rotation), model));
        var centre = World(Vector3.Zero);
        var through = World(new(0, 0, opening.HalfSize.Z)) - centre;
        float reach = through.Length();
        var normal = through / reach;
        // Rays leave from the middle and from just outside each side: a wall already open there still counts.
        const float beside = 1.08f;
        Vector3[] starts = [centre, .. new[] { beside, -beside, .95f, -.95f, .75f, -.75f, .5f, -.5f, .25f, -.25f, .05f, -.05f }.Select(x => World(new(opening.HalfSize.X * x, 0, 0))), World(new(0, opening.HalfSize.Y * beside, 0))];
        var found = (has ?? []).Append(only ?? "").Where(id => id.Length > 0).Distinct().ToDictionary(id => id, _ => float.MaxValue, StringComparer.Ordinal);
        foreach (var start in starts)
            foreach (var direction in new[] { normal, -normal })
            {
                var ignore = new HashSet<string>(pieces, StringComparer.Ordinal);
                for (int i = 0; i < 10 && RaycastGame(start, direction, reach, ignore) is { } hit; i++)
                {
                    ignore.Add(hit.Id);
                    if (!found.TryGetValue(hit.Id, out float known) || hit.Distance < known) found[hit.Id] = hit.Distance;
                }
            }
        // A wall is as tall as the piece at least (a picture, a curtain or a pipe is not), and the piece takes something off it.
        var walls = found.OrderBy(f => f.Value).Select(f => Document.TryGetObject(f.Key)).Where(w => w is { Mesh: not null, Deleted: false } && !IsStandIn(w.Id) && Document.CanEditMesh(w.Id, out _) && _assets.ContainsKey(MeshKeyFor(w.Id, w.Mesh)))
            .Select(w => (Wall: w!, Span: WallFit.Span(_assets[MeshKeyFor(w!.Id, w.Mesh!)].Bounds, w.Transform, opening, at)))
            .Where(w => w.Span.Max.Y - w.Span.Min.Y >= half.Y * 1.9f && WallFit.Taken(w.Span, half) > 0).ToList();
        foreach (var wall in walls.OrderByDescending(w => has?.Contains(w.Wall.Id) == true))
        {
            if (only is not null && wall.Wall.Id != only) continue;
            var row = walls.Where(w => w.Wall.Id == wall.Wall.Id || WallFit.SameRow(wall.Span, w.Span)).OrderByDescending(w => w.Wall.Id == wall.Wall.Id).ToList();
            // As wide as the piece, by itself or with its neighbours.
            if (wall.Span.Max.X - wall.Span.Min.X < half.X * 1.9f && row.Sum(w => WallFit.Taken(w.Span, half)) < half.X * 1.9f) continue;
            return [.. row.Select(w => (w.Wall.Id, OpeningLink.Of("piece", at, opening, at).Cut(at, w.Wall.Transform, opening.Jambs) with { Link = null }))];
        }
        return [];
    }

    // A distant stand-in of a building: loaded with it, not drawn this close, and often before its real wall.
    private bool IsStandIn(string id) => Document.TryGetObject(id)?.Original is { } game && NodeFamilies.IsProxy(game.Source.NodeType);

    // The opening's depth reaches walls a little in front of or behind the piece.
    private float OpeningDepth(Bounds3 box, Vector3 scale)
    {
        var size = box.Size * Vector3.Abs(scale);
        return Math.Max(CutDepth, Math.Min(size.X, size.Y) + 2 * WallReach);
    }

    // Opens the wall the selection stands in (a window, a door, or one made of several objects moved
    // together: the opening goes with the first). One undo step; the selection does not move.
    public bool OpenWallForSelection()
    {
        var pieces = SelectedObjects().Where(o => !o.Deleted && !o.IsCollision && (o.Mesh is not null || o.Element is not null || o.Original?.EntityParts is { IsDefaultOrEmpty: false })).ToList();
        if (pieces.Count == 0) { Error = Loc.T("Select a window or a door first."); return false; }
        // The one that already has the opening keeps it.
        var lead = pieces.FirstOrDefault(p => Document.WallOf(p.Id) is not null) ?? pieces.FirstOrDefault(p => p.Id == SelectedId) ?? pieces[0];
        if (PieceBox(pieces, lead.Transform) is not { } box) { Error = Loc.T("The selection is still loading: try again."); return false; }
        if (pieces.Count == 1 && lead.Mesh is { } stair && BuildCatalog.PartOf(stair.Path) == BuildCatalog.Part.Stairs) return OpenFloorForStair(lead.Id);
        var ids = pieces.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        string name = lead.Name;
        bool done = Apply(() =>
        {
            var probe = OpeningFor(box, lead.Transform.Scale, WallFit.Gap, false, OpeningDepth(box, lead.Transform.Scale), CutJambs);
            var walls = WallAt(probe, lead.Transform, ids, [.. Document.OpeningsOf([lead.Id]).Select(o => o.Wall)]);
            if (walls.Count == 0) throw new InvalidOperationException(Loc.T("No wall found where the selection stands: move it into the wall first."));
            if (RefuseRemoteLocked(walls.Select(w => w.Wall))) throw new InvalidOperationException(Error);
            Document.PlaceInWall(walls[0].Wall, null, lead.Id, lead.Transform, walls[0].Cut, Loc.T("Open the wall"), beside: walls[1..]);
        });
        if (done) Status = Loc.F("Wall opened for {0}: the opening follows it.", name);
        return done;
    }

    public bool HasOpening(IEnumerable<string> ids) => ids.Any(id => Document.WallOf(id) is not null);

    public void UnlinkOpenings(IReadOnlyList<string> ids)
    {
        if (Apply(() => { foreach (var id in ids) Document.UnlinkOpening(id); })) Status = Loc.T("The opening stays where it is.");
    }

    // Commits a move. A window that left its wall for another takes its opening along: the old wall
    // closes, the new one opens. Over the seam of two modules both open. Anywhere else the document
    // moves the opening within its own wall.
    private void CommitTransforms(IReadOnlyDictionary<string, PlacementTransform> moves)
    {
        if (MoveRoom(moves) || MoveStair(moves)) return;
        if (OtherWall(moves) is not { } other) { Document.TransformMany(moves); return; }
        Document.PlaceInWall(other.Walls[0].Wall, null, other.Piece, moves[other.Piece], other.Walls[0].Cut, Loc.T("Move to another wall"), moves, beside: other.Walls[1..]);
    }

    private (List<(string Wall, CutBoxOp Cut)> Walls, string Piece)? OtherWall(IReadOnlyDictionary<string, PlacementTransform> moves)
    {
        if (moves.Count > 200) return null;
        var linked = Document.OpeningsOf(moves.Keys);
        // Several windows, or a window moved with its wall: each opening stays in its own wall.
        if (linked.Count == 0 || linked.Any(l => l.Piece != linked[0].Piece || moves.ContainsKey(l.Wall))) return null;
        var (_, piece, link) = linked[0]; var has = linked.Select(l => l.Wall).ToHashSet(StringComparer.Ordinal);
        var at = moves[piece];
        var walls = WallAt(new CutBoxOp(link.Center, link.Rotation, link.HalfSize, CutJambs), at, moves.Keys.ToHashSet(StringComparer.Ordinal), has);
        if (walls.Count == 0 || has.SetEquals(walls.Select(w => w.Wall)) || walls.Any(w => RemoteLockOwner?.Invoke(w.Wall) is not null)) return null;
        return (walls, piece);
    }
}
