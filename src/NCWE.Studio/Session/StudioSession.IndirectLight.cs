// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using System.Runtime.CompilerServices;
using NCWE.Core;
using NCWE.Core.Lights;

namespace NCWE.Studio.Session;

// Volumes of baked indirect light (ElementKind.IndirectLight, the game's worldGIShapeNode): the project's are drawn
// and picked in the Interiors layer, with the zones; the ones a room lacks are made to meet the ones it has.
internal sealed partial class StudioSession
{
    public static readonly Vector4 IndirectLightColor = new(.35f, .9f, .45f, 1);
    public static readonly Vector3 DefaultIndirectSize = new(8, 8, 3.2f);

    public IEnumerable<AuthoredElement> IndirectLights { get { _ = ElementList; return _indirectList; } }

    // The unit cube on what a box of the layer covers: an indirect light's shape is seldom one.
    private static Matrix4x4 LayerBox(AuthoredElement box, PlacementTransform at)
    {
        if (box.Properties.Indirect is not { } light) return InteriorModel(at);
        var (min, max) = light.Bounds; return Matrix4x4.CreateScale(Vector3.Max(max - min, new(.01f))) * Matrix4x4.CreateTranslation((min + max) / 2) * at.GameMatrix;
    }

    private static readonly ConditionalWeakTable<IndirectLightSettings, ShapeMesh> IndirectShapes = new();

    // Its faces, and the edges where two of them bend: the cuts within a flat side say nothing.
    private static ShapeMesh IndirectShape(IndirectLightSettings light) => IndirectShapes.GetValue(light, l =>
    {
        // Points in one place are one: the game's shapes repeat some.
        var first = new Dictionary<Vector3, int>(); int[] same = [.. l.Points.Select((p, i) => first.TryAdd(p, i) ? i : first[p])];
        var sides = new Dictionary<(int, int), List<Vector3>>();
        for (int t = 0; t + 2 < l.Triangles.Length; t += 3)
        {
            Vector3 a = l.Points[l.Triangles[t]], n = Vector3.Cross(l.Points[l.Triangles[t + 1]] - a, l.Points[l.Triangles[t + 2]] - a); if (n.LengthSquared() < 1e-10f) continue;
            n = Vector3.Normalize(n);
            for (int k = 0; k < 3; k++)
            {
                int i = same[l.Triangles[t + k]], j = same[l.Triangles[t + (k + 1) % 3]]; var key = i < j ? (i, j) : (j, i);
                if (!sides.TryGetValue(key, out var there)) sides[key] = there = []; there.Add(n);
            }
        }
        return new([.. l.Points], [.. l.Triangles], [.. sides.Where(s => s.Value.Count != 2 || MathF.Abs(Vector3.Dot(s.Value[0], s.Value[1])) < .999f).SelectMany(s => new[] { s.Key.Item1, s.Key.Item2 })]);
    });

    // A new one standing on a point of the ground (game space), set as the game's.
    public string? AddIndirectLightAt(Vector3 point, Vector3? size = null)
    {
        var element = new AuthoredElement(AuthoredElement.NewId(), UniqueName(Loc.T("Indirect light")), ElementProperties.Preset(ElementKind.IndirectLight),
            PlacementTransform.Identity with { Position = point, Scale = size ?? DefaultIndirectSize });
        string? id = null;
        if (Apply(() => id = Document.AddElement(element))) { Select(id, recordHistory: false); ElementVersion++; Status = Loc.F("{0} added: size it with the Scale tool (4). Where it covers another one, the place is lit twice.", element.Name); }
        return id;
    }

    public static string DescribeIndirect(IndirectLightSettings light, Vector3 scale)
    {
        var (min, max) = light.Bounds; var size = Vector3.Abs((max - min) * scale);
        return Loc.F("Indirect light · {0:0.#} × {1:0.#} × {2:0.#} m · priority {3}", size.X, size.Y, size.Z, light.Priority);
    }

    // Every volume near a point, the project's and the game's (deleted ones left out).
    private IndirectVolume[] IndirectAround(Vector3 at) => [.. Document.Objects().Where(o => !o.Deleted && o.ElementProperties?.Indirect is not null)
        .Select(o => new IndirectVolume(o.Id, o.Name, o.Element is not null, o.ElementProperties!.Indirect!, o.Transform))
        .Where(v => v.Min.X < at.X + RoomReach && v.Max.X > at.X - RoomReach && v.Min.Y < at.Y + RoomReach && v.Max.Y > at.Y - RoomReach && v.Min.Z < at.Z + RoomAbove && v.Max.Z > at.Z - RoomBelow)];

    // Those that reach into the room shown.
    public IndirectVolume[] RoomIndirectNow => _roomReading is not { Survey: { } room } now ? [] : [.. IndirectAround(now.At).Where(v => v.Max.Z > room.Floor && v.Min.Z < room.Ceiling
        && RoomLightChecks.Grid(room).Any(p => v.Contains(new(p, (room.Floor + room.Ceiling) / 2))))];

    // The volumes the room shown lacks: from wall to wall, up to where the ones it has end, set as they are. One undo step.
    public async Task<bool> FillRoomIndirect()
    {
        if (_roomReading is not { Survey: { } room } now) return false;
        var there = IndirectAround(now.At);
        var (made, like) = await Task.Run(() => (IndirectFill.Around(room, RoomProbes.Joined(room, RoomProbes.Fit(room)), there), IndirectFill.Like(room, there)));
        if (!ReferenceEquals(_roomReading, now) || now.Revision != Document.Revision) { Error = Loc.T("The project changed while the room was measured: read the room again."); return false; }
        if (made.Length == 0)
        {
            Error = now.Findings.Any(f => f.Problem == RoomLightChecks.Problem.IndirectEnds) ? Loc.T("The room's indirect light ends between its floor and its ceiling: make the volume taller by hand.") : Loc.T("The whole room has indirect light already.");
            return false;
        }
        var elements = made.Select((m, i) =>
        {
            // On the middle of its base, so that the tools turn and size it there.
            Vector2 low = m.Outline.Aggregate(Vector2.Min), high = m.Outline.Aggregate(Vector2.Max), middle = (low + high) / 2;
            var shape = IndirectLightSettings.Prism([.. m.Outline.Select(p => p - middle)], 0, m.High - m.Low);
            return new AuthoredElement(AuthoredElement.NewId(), made.Length == 1 ? Loc.T("Room indirect light") : Loc.F("Room indirect light {0}", i + 1),
                new(ElementKind.IndirectLight) { Indirect = like with { Points = shape.Points, Triangles = shape.Triangles } }, PlacementTransform.Identity with { Position = new(middle, m.Low) });
        }).ToArray();
        if (!Apply(() => Document.AddBatch([], elements, [], "Room indirect light"))) return false;
        ElementVersion++; Relit(now);
        Status = Loc.F("{0} indirect light volume(s) made for the room. What they do is seen in the game only.", made.Length);
        return true;
    }

    // Where the volumes of the room shown end, on its floor.
    private void RoomIndirectOverlay(RoomSurvey room, Action<Vector3, Vector3, Vector4> line)
    {
        foreach (var volume in _roomIndirect)
            foreach (var (a, b) in volume.Section((room.Floor + room.Ceiling) / 2)) line(new(a, room.Floor + .05f), new(b, room.Floor + .05f), IndirectLightColor);
    }
    // Asked for once per reading: the overlay is drawn on every frame.
    private IndirectVolume[] _roomIndirect = [];
}
