// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.MeshEditing;
using NCWE.Formats;
using NCWE.Render;

namespace NCWE.Studio.Session;

// Building with the cursor: a window or a door chosen in the Library stands in the wall under the
// cursor, facing out, a door on the floor and a window at its usual height, and the wall is drawn
// with the hole it will get. The click makes the piece and its opening in one undo step
// (EditorDocument.PlaceInWall). Nothing of the preview is in the project.
internal sealed partial class StudioSession
{
    private const string BuildGhostId = "a:~build";
    // What stands before a wall within this distance of it (a curtain, a pipe) does not hide it (metres).
    private const float BeforeWall = .6f;

    private sealed record BuildGhost(string Wall, PlacementTransform At, CutBoxOp Cut, float Height);

    // The mesh the Place tool holds (the window's asset list owns it), or null.
    public ArchiveResource? ArmedMesh
    {
        get => _armedMesh;
        set { if (ReferenceEquals(_armedMesh, value)) return; _armedMesh = value; SyncBuildPiece(); if (!BuildArmed) ClearBuild(); }
    }
    private ArchiveResource? _armedMesh;

    private string? _buildPath;
    private WallPieceKind? _buildKind;
    private float _buildHeight;
    private bool _buildFlip, _buildWanted, _buildMoved;
    private BuildGhost? _buildGhost;
    private string? _publishedOpening;

    // The wall drawn with its hole: under one of two keys, so that a new hole never changes a mesh in use.
    private sealed class BuildWall
    {
        public required string Id;
        public required EditableMesh Base;       // the wall without the new hole
        public required EditableSource Source;
        public required PlacementTransform At;
        public required string Appearance;
        public CutBoxOp? Shown;                  // the hole in what is drawn
        public ulong Key;                        // 0: nothing to draw yet
        public MeshAsset? Asset;
        public (CutBoxOp Cut, Task<(EditableMesh Mesh, MeshAsset Asset)> Task)? Work;
    }
    private BuildWall? _buildWall;
    // The wall under the cursor while its hole is not ready: still drawn as it is.
    private BuildWall? _buildNext;
    private int _buildGeneration;
    private long _buildRevision = -1;
    // Walls read for the cursor alone: the last few are kept.
    private readonly List<ulong> _buildSources = [];

    // A mesh or a door template is on the cursor, and fitting into walls is on.
    public bool BuildArmed { get { SyncBuildPiece(); return _buildPath is not null && Settings.FitWalls && !MeshEditing; } }
    // For automation: what is on the cursor and where it would go.
    internal object BuildState => new
    {
        armed = BuildArmed, kind = _buildKind?.ToString().ToLowerInvariant(), height = _buildHeight, flipped = _buildFlip, wall = _buildGhost?.Wall,
        position = _buildGhost is { } g ? new[] { g.At.Position.X, g.At.Position.Y, g.At.Position.Z } : null, yaw = _buildGhost is { } y ? EulerAngles.FromQuaternion(y.At.Rotation).Yaw : (float?)null,
        parts = BuildPiece(PlacementTransform.Identity) is { Element: { } e } && ElementParts(e) is { IsDefaultOrEmpty: false } own
            ? own.Select(p => new { mesh = Path.GetFileName(p.Mesh.Path), size = _assets.ContainsKey(p.Mesh.Hash) ? new[] { PartSize(p).X, PartSize(p).Y, PartSize(p).Z } : null }).ToArray() : null,
        hole = _buildWall is { Key: not 0 } w && _buildGhost is { } now && w.Id == now.Wall && w.Shown == now.Cut
    };

    // The door or entity template the Elements tool holds, when it can stand in a wall.
    private ElementStamp? BuildStamp => ArmedElement is { Template: null, NifHelper: null, Properties.Kind: ElementKind.Door or ElementKind.Entity } stamp
        && ElevatorTypes.FindByTemplate(stamp.Properties.Resource) is null ? stamp : null;

    // Another piece: what it is comes from its name, and its height from what it is.
    private void SyncBuildPiece()
    {
        string? path = _armedMesh?.Path ?? BuildStamp?.Properties.Resource;
        if (path == _buildPath) return;
        _buildPath = path; _buildFlip = false;
        SetBuildKind(path is null ? null : WallFit.KindOf(path) ?? (BuildStamp?.Properties.Kind == ElementKind.Door ? WallPieceKind.Door : null));
    }

    private void SetBuildKind(WallPieceKind? kind) { _buildKind = kind; _buildHeight = kind == WallPieceKind.Window ? WallFit.WindowSill : 0; _buildWanted = true; ClearBuild(); }

    public void FlipBuild() { if (_buildKind is not null) _buildFlip = !_buildFlip; }

    // Window, door, neither: for meshes whose name does not say it.
    public void NextBuildKind()
    {
        SetBuildKind(_buildKind switch { WallPieceKind.Window => WallPieceKind.Door, WallPieceKind.Door => null, _ => WallPieceKind.Window });
        Status = _buildKind switch
        {
            WallPieceKind.Window => Loc.T("Placed as a window: point at a wall."),
            WallPieceKind.Door => Loc.T("Placed as a door: point at a wall."),
            _ => Loc.T("Placed like any other object.")
        };
    }

    // The wheel over a piece standing in a wall. False: the wheel keeps its usual use.
    public bool BuildWheel(float notches, bool fine)
    {
        if (_buildGhost is null) return false;
        _buildHeight = Math.Clamp(MathF.Round(_buildHeight + notches * (fine ? .01f : .05f), 3), 0, 20);
        return true;
    }

    // The piece as an object of the scene (not in the project).
    private ScenePlacement? BuildPiece(PlacementTransform at)
    {
        if (_armedMesh is { } mesh) return new(BuildGhostId, "", new(mesh.Hash, mesh.Path), at, null, false, false, null);
        return BuildStamp is { } stamp ? new(BuildGhostId, "", null, at, null, false, false, null) { Element = new(BuildGhostId, stamp.Name, Resolved(stamp).Properties, at) } : null;
    }

    // Its meshes, for the streamer: asked for as soon as it is chosen.
    private IEnumerable<ScenePlacement> BuildMeshes()
    {
        if (_buildKind is null || !BuildArmed || BuildPiece(PlacementTransform.Identity with { Position = Coordinates.ViewToGame(Camera.Eye) }) is not { } piece) return [];
        if (piece.Element is not { } element) return [piece];
        var parts = ElementParts(element);
        return parts.IsDefaultOrEmpty ? [] : parts.Select((part, i) => new ScenePlacement($"{BuildGhostId}#{i}", "", part.Mesh, element.Transform.Apply(part.Local), null, false, false, null)).ToArray();
    }

    // The cursor moved, or something of the piece changed. True while the piece stands in a wall.
    public bool UpdateBuild(Vector2? pixel, Vector2 viewport, bool free)
    {
        if (free || pixel is not { } at || !BuildArmed || _buildKind is not { } kind || BuildPiece(PlacementTransform.Identity) is not { } piece) { ClearBuild(); return false; }
        if (PieceBox([piece], PlacementTransform.Identity) is not { } box) { ClearBuild(); return false; }
        // An edit, an undo: what was read of the walls may no longer hold.
        if (_buildRevision != Document.Revision) { ClearBuild(); _buildRevision = Document.Revision; }
        if (_renderer.RenderedWorldCamera is not { } frame) return _buildGhost is not null;
        var ray = ScenePicking.ViewRay(at, viewport, frame.View, frame.Projection);
        if (WallUnder(new(ray.Origin + frame.Origin, ray.Direction), box) is not { } found) { ClearBuild(); return false; }
        var (wall, point, normal) = found;

        bool door = kind == WallPieceKind.Door; const float gap = WallFit.Gap;
        var size = box.Size; float width = MathF.Max(size.X, size.Y), thin = MathF.Min(size.X, size.Y);
        var model = wall.At.ViewMatrix;
        // Across: in the middle of the wall's thickness. Along: whole within the wall; by steps along it while Snap is on.
        float thickness = WallFit.Thickness(wall.Base, model, point, normal);
        var along = Vector3.Cross(Vector3.UnitZ, normal);
        float place = Vector3.Dot(point, along), origin = Vector3.Dot(wall.At.Position, along);
        if (Snapping.StudioSnapOn && Snapping.TranslateStep > 0) place = origin + MathF.Round((place - origin) / Snapping.TranslateStep) * Snapping.TranslateStep;
        var (from, to) = WallFit.Extent(wall.Base, model, along);
        place = WallFit.Within(place, width + 2 * gap, from, to);
        // A working door's leaf slides into the wall: in a wall too thin to hide it (often a single sheet),
        // the casing comes level with the face and the leaf runs behind it.
        float behind = door && piece.Element is not null && thickness < thin ? thin / 2 - .01f : thickness / 2;
        var centre = point + along * (place - Vector3.Dot(point, along)) - normal * behind;
        float floor = FloorBefore(wall, centre + normal * behind, point.Z, normal, along, width, thin) ?? point.Z;
        // A working door's origin is on the floor, its threshold a little under it, as the game places them.
        float sunk = door && piece.Element is not null && box.Min.Z is < 0 and > -.1f ? box.Min.Z : 0;
        var stands = WallFit.Stand(box, Vector3.One, centre, floor + _buildHeight + sunk, normal, _buildFlip);
        var opening = OpeningFor(box, Vector3.One, gap, door && _buildHeight == 0, MathF.Max(CutDepth, MathF.Max(thickness, thin) + .2f), CutJambs);
        var cut = OpeningLink.Of(BuildGhostId, stands, opening, stands).Cut(stands, wall.At, CutJambs) with { Link = null };
        if (_buildGhost is { } same && same.Wall == wall.Id && Vector3.Distance(same.At.Position, stands.Position) < .002f && MathF.Abs(Quaternion.Dot(same.At.Rotation, stands.Rotation)) > .99999f && same.Height == _buildHeight) return true;
        _buildGhost = new(wall.Id, stands, cut, _buildHeight); _buildMoved = true;
        // Another wall: the one left closes at once.
        if (_buildWall?.Id != wall.Id) { DropBuildWall(); _buildNext = wall; } else _buildNext = null;
        string height = _buildHeight.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture);
        Status = door ? Loc.F("Door {0} m from the floor · click: place · wheel: height · R: turn round · T: window or door · Alt: free", height)
            : Loc.F("Window {0} m from the floor · click: place · wheel: height · R: turn round · T: window or door · Alt: free", height);
        return true;
    }

    // The wall a ray (view axes) meets: its geometry, the point and the upright normal facing the viewer.
    private (BuildWall Wall, Vector3 Point, Vector3 Normal)? WallUnder(Ray3 ray, Bounds3 box)
    {
        float reach = _renderer.DrawDistance > 0 ? MathF.Min(400, _renderer.DrawDistance) : 400;
        // The wall shown with its hole is looked at as it is without it.
        var current = _buildWall;
        (float Distance, Vector3 Normal)? own = current is null ? null : WallFit.Hit(current.Base, current.At.ViewMatrix, ray, reach);
        var ignore = new HashSet<string>(StringComparer.Ordinal) { BuildGhostId };
        if (current is not null) ignore.Add(current.Id);
        float first = float.PositiveInfinity;
        for (int i = 0; i < 10; i++)
        {
            var hit = Grid.RaycastHit(ray, reach, ignoreIds: ignore, frontOnly: PickFronts);
            if (own is { } o && (hit is null || o.Distance <= hit.Value.Distance))
                return o.Distance <= first + BeforeWall && Upright(o.Normal) is { } n ? (current!, Coordinates.ViewToGame(ray.Origin + ray.Direction * o.Distance), n) : null;
            if (hit is not { } h || h.Distance > first + BeforeWall) return null;
            if (IsStandIn(h.Id)) { ignore.Add(h.Id); continue; }
            first = MathF.Min(first, h.Distance);
            if (WallOf(h.Id, box) is { } wall && WallFit.Hit(wall.Base, wall.At.ViewMatrix, ray, reach) is { } face && Upright(face.Normal) is { } normal)
                return (wall, Coordinates.ViewToGame(ray.Origin + ray.Direction * face.Distance), normal);
            ignore.Add(h.Id);
        }
        return null;
    }

    private static Vector3? Upright(Vector3 normal) => MathF.Abs(normal.Z) > .35f ? null : Vector3.Normalize(new Vector3(normal.X, normal.Y, 0));

    // An object as a wall for a piece: a mesh the project can open, large enough to hold it, once read.
    private BuildWall? WallOf(string id, Bounds3 piece)
    {
        if (_buildNext is { } next && next.Id == id) return next;
        if (Document.TryGetObject(id) is not { Mesh: { } mesh, Deleted: false } item || !Document.CanEditMesh(id, out _) || RemoteLockOwner?.Invoke(id) is not null || IsLocked(id)) return null;
        if (GameBounds(item) is not { } bounds || bounds.Size.Z < piece.Size.Z * .95f
            || new Vector2(bounds.Size.X, bounds.Size.Y).Length() < MathF.Max(piece.Size.X, piece.Size.Y) * .95f) return null;
        var reading = EditSource(mesh.Hash);
        KeepBuildSource(mesh.Hash);
        if (!reading.IsCompletedSuccessfully || MeshEditPending(id)) return null;
        return new() { Id = id, Base = EditedCommitted(id) ?? reading.Result.Mesh, Source = reading.Result, At = item.Transform, Appearance = mesh.Appearance };
    }

    // The cursor may pass over many walls: only the last ones read stay in memory (an edited mesh keeps its own source).
    private void KeepBuildSource(ulong hash)
    {
        if (_buildSources.Count > 0 && _buildSources[^1] == hash) return;
        _buildSources.Remove(hash); _buildSources.Add(hash);
        while (_buildSources.Count > 12) { _editSources.Remove(_buildSources[0]); _buildSources.RemoveAt(0); }
    }

    // The floor before the wall, below the cursor's height: the middle one of a few places, so that a
    // table or a step under the window does not count. The wall's own foot when no floor is near it.
    private float? FloorBefore(BuildWall wall, Vector3 face, float height, Vector3 normal, Vector3 along, float width, float thin)
    {
        var ignore = new HashSet<string>(StringComparer.Ordinal) { BuildGhostId, wall.Id };
        var found = new List<float>();
        float near = thin / 2 + .3f;
        foreach (var (side, away) in new[] { (0f, near), (-width / 2, near + .3f), (width / 2, near + .3f), (0f, near + .6f), (0f, near + 1) })
        {
            var from = face + along * side + normal * away;
            if (GroundBelow(new(from.X, from.Y, height), .05f, 40, ignore) is { } ground) found.Add(ground.Z);
        }
        float? foot = Document.TryGetObject(wall.Id) is { } item && GameBounds(item) is { } bounds ? bounds.Min.Z : null;
        if (found.Count == 0) return foot;
        found.Sort(); float floor = found[found.Count / 2];
        // Ground far under the wall (a floor not built yet, a wall over the street) is not its floor.
        return foot is { } f && f > floor + .3f ? f : floor;
    }

    // The click: the piece and its opening, one undo step.
    public string? PlaceBuild()
    {
        if (_buildGhost is not { } ghost || BuildPiece(ghost.At) is not { } piece || _buildKind is not { } kind) return null;
        if (RefuseRemoteLocked([ghost.Wall])) return null;
        AuthoredPlacement? mesh = null; AuthoredElement? element = null; AuthoredCollision? collision = null; string name;
        if (_armedMesh is { } resource)
        {
            name = CustomMeshes.ByHash(resource.Hash)?.Name ?? Path.GetFileNameWithoutExtension(resource.Path);
            mesh = new(EditorDocument.NewObjectId(), name, piece.Mesh!, ghost.At);
            // The collision every placed mesh gets, in the same step. Not on a door: it would close the way through.
            if (kind == WallPieceKind.Window && DefaultCollision.Enabled && PieceBox([piece], ghost.At) is { } box)
                collision = new(AuthoredCollision.NewId(), name + " collision", ghost.At, [CollisionShape.Box(Vector3.Max(box.Size / 2, new(.02f)), box.Center)]);
        }
        else
        {
            var stamp = Resolved(BuildStamp!); name = stamp.Name;
            element = new(AuthoredElement.NewId(), UniqueName(stamp.Name), stamp.Properties, ghost.At);
        }
        string? id = null;
        if (!Apply(() => id = Document.PlaceInWall(ghost.Wall, mesh, null, ghost.At, ghost.Cut, kind == WallPieceKind.Door ? "Place door" : "Place window", element: element, collision: collision).Piece)) return null;
        ClearBuild();
        Select(id, recordHistory: false); _nextPlan = 0;
        if (element is not null) ElementVersion++;
        Status = Loc.F("{0} placed in the wall: its opening follows it. Click again for another, Esc to stop.", name);
        return id;
    }

    // --- Preview ------------------------------------------------------------------------------------------

    private void ClearBuild()
    {
        if (_buildGhost is null && _buildWall is null && _buildNext is null) return;
        _buildGhost = null; _buildNext = null; _buildMoved = true;
        DropBuildWall();
    }

    private void DropBuildWall()
    {
        if (_buildWall is not { } wall) return;
        _buildWall = null; _sceneDirty = true;
        ForgetBuildAsset(wall.Key);
    }

    private void ForgetBuildAsset(ulong key)
    {
        if (key == 0 || !_assets.Remove(key)) return;
        _editedMaterials?.Remove(key); _renderer.UpdateWorld(_assets, [key], []);
    }

    // Every frame: the hole follows the piece. It is cut on another thread, the last place asked for
    // each time; until a new wall's first hole is ready that wall is drawn as it is.
    private void UpdateBuildWall()
    {
        if (_buildGhost is not null && !BuildArmed) ClearBuild();
        if (_buildGhost is not { } ghost || (_buildNext ?? _buildWall) is not { } wall || wall.Id != ghost.Wall) return;
        if (wall.Work is { } work)
        {
            if (!work.Task.IsCompleted) return;
            wall.Work = null;
            if (work.Task.IsCompletedSuccessfully) ShowBuildWall(wall, work.Cut, work.Task.Result.Mesh, work.Task.Result.Asset);
            else wall.Shown = work.Cut;   // refused: the click says why
        }
        // A wall in project materials keeps its look: only the opening's outline shows.
        if (wall.Shown == ghost.Cut || _dressedKeys.ContainsKey(wall.Id)) return;
        var cut = ghost.Cut; string print = $"build:{++_buildGeneration}", path = wall.Source.Path; var mesh = wall.Base;
        wall.Work = (cut, Task.Run(() => { var open = MeshEditor.Apply(mesh, [cut]); return (open, open.ToAsset(path, print)); }));
    }

    private void ShowBuildWall(BuildWall wall, CutBoxOp cut, EditableMesh mesh, MeshAsset asset)
    {
        if (Document.TryGetObject(wall.Id)?.Mesh is not { } own) return;
        if (_buildWall != wall) { DropBuildWall(); _buildWall = wall; _buildNext = null; _sceneDirty = true; }
        ulong before = wall.Key, key = EditedKey("~build:0") == before ? EditedKey("~build:1") : EditedKey("~build:0");
        asset = WithCustomLook(own.Hash, wall.Source, mesh, asset);
        wall.Key = key; wall.Asset = asset; wall.Shown = cut;
        _assets[key] = asset;
        RegisterEditedSurface(new() { Key = key, Source = wall.Source, SourceHash = own.Hash }, mesh, asset);
        _renderer.UpdateWorld(_assets, [], [key]);
        _buildMoved = true;
        if (before != key) ForgetBuildAsset(before);
    }

    // After the drawable table is rebuilt from the streamer, the wall being opened goes back in it.
    private bool AddBuildAssets()
    {
        if (_buildWall is not { Key: not 0, Asset: { } asset } wall || _assets.ContainsKey(wall.Key)) return false;
        _assets[wall.Key] = asset;
        return true;
    }

    private void AddBuildInstances(List<RenderPlacement> instances)
    {
        if (_buildWall is { Key: not 0 } wall) instances.Add(SpaceMode.Placement(wall.Id, wall.Key, wall.At.ViewMatrix, false, appearance: wall.Appearance));
        if (_buildGhost is not { } ghost || BuildPiece(ghost.At) is not { } piece) return;
        AddInstance(instances, piece.Id, piece.Mesh, ghost.At, true, parts: piece.Element is { } element ? ElementParts(element) : default);
    }

    // The opening's edges, at once and through what hides them.
    private void BuildOpeningOverlay()
    {
        if (_buildGhost is not { } ghost || Document.TryGetObject(ghost.Wall) is not { } wall) return;
        var frame = Matrix4x4.CreateFromQuaternion(ghost.Cut.Rotation) * Matrix4x4.CreateTranslation(ghost.Cut.Center) * wall.Transform.ViewMatrix;
        D3DRenderer.AddBox(_renderer.OverlayLines, new(-ghost.Cut.HalfSize, ghost.Cut.HalfSize), frame, new(.35f, .85f, 1, .8f));
    }
}
