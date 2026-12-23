// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.Lights;
using NCWE.Core.MeshEditing;
using NCWE.Render;

namespace NCWE.Studio.Session;

// The room around a point as its light needs it (RoomSurvey): measured on what is loaded there, the project's
// and the game's, so that a room put together from loose pieces is read as well as one drawn with a kit.
internal sealed partial class StudioSession
{
    // Survey null: Why says what kept it from being read.
    public sealed record RoomReading(Vector3 At, RoomSurvey? Survey, RoomSurvey.Failure Failure, long Revision, double Milliseconds)
    {
        // What its probes and the game's lights leave to look at (RoomLightChecks).
        public ImmutableArray<RoomLightChecks.Finding> Findings { get; init; } = [];
    }

    // The last one read, drawn in the Interiors layer and read again when the project changes.
    public RoomReading? Room => _roomReading;
    private RoomReading? _roomReading;
    private Task<RoomReading>? _roomRead;
    private (long Revision, double Since) _roomChanged;
    private const float RoomReach = 31, RoomBelow = 4, RoomAbove = 21;
    // What is smaller than this is no part of a room's shell.
    private const float RoomPiece = .3f;

    // Chosen by hand, or what the openings say.
    public RoomLightKind? RoomKindChosen => _roomReading?.Survey is { } room ? Document.RoomLightOf(room)?.Kind : null;

    public async Task<RoomReading> ReadRoomLight(Vector3 at) { _roomReading = await MeasureRoom(at); _roomIndirect = RoomIndirectNow; return _roomReading; }

    // Measured and not shown: the project check goes through many rooms.
    private async Task<RoomReading> MeasureRoom(Vector3 at)
    {
        while (_roomRead is { } other) { try { await other; } catch (Exception) { } if (ReferenceEquals(_roomRead, other)) _roomRead = null; }
        // What each piece is, told here: the document is not for other threads.
        var grid = Grid; long revision = Document.Revision; var source = _renderer.MaterialSource;
        (Vector3 Low, Vector3 High) Box(float reach) => (at - new Vector3(reach, reach, RoomBelow), at + new Vector3(reach, reach, RoomAbove));
        var surfaces = new Dictionary<string, RoomSurvey.Surface?>(StringComparer.Ordinal); var worn = new Dictionary<(string Id, string Path), (ulong Key, string? Look, bool Own)>();
        foreach (var (id, mesh, _) in grid.Within(Box(RoomReach).Low, Box(RoomReach).High, RoomPiece))
        {
            if (!surfaces.TryGetValue(id, out var known)) surfaces[id] = known = SurfaceOf(id);
            if (known == RoomSurvey.Surface.Solid && !worn.ContainsKey((id, mesh.ResourcePath)) && LookOf(id, mesh.ResourcePath) is { } look) worn[(id, mesh.ResourcePath)] = look;
        }
        var (probes, lights) = RoomLights(at); var indirect = IndirectAround(at);
        // What stands in for far buildings is still there behind the real ones.
        var aside = grid.Within(Box(RoomReach).Low, Box(RoomReach).High, 0).Select(p => p.Id).ToHashSet(StringComparer.Ordinal); aside.UnionWith(Document.Objects().Where(o => IsFarStandIn(o)).Select(o => o.Id));
        _roomRead = Task.Run(() =>
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            IReadOnlyList<RoomSurvey.Piece> near = [];
            IReadOnlyList<RoomSurvey.Piece> Around(float reach)
            {
                var (low, high) = Box(reach); var there = grid.Within(low, high, RoomPiece).Where(p => surfaces.GetValueOrDefault(p.Id) is not null).ToArray();
                Parallel.ForEach(there.Select(p => worn.GetValueOrDefault((p.Id, p.Mesh.ResourcePath)).Key).Where(k => k != 0 && !_roomLooks.ContainsKey(k)).Distinct(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, key => _roomLooks[key] = Look(key));
                var pieces = new List<RoomSurvey.Piece>();
                foreach (var (id, mesh, model) in there)
                {
                    var named = surfaces[id]; var materials = worn.TryGetValue((id, mesh.ResourcePath), out var wear) ? _roomLooks.GetValueOrDefault(wear.Key)?.For(wear.Look) : null;
                    // A pane is often a part of its wall: told apart by what each part is made of.
                    foreach (var parts in Enumerable.Range(0, mesh.Parts.Length).GroupBy(i => materials is not null && materials.Length == mesh.Parts.Length ? RoomPieces.SurfaceOf(named, materials[i]) : named))
                        if (parts.Key is { } surface && PlacementGrid.Triangles(mesh, parts, model, low, high) is { Length: > 0 } points) pieces.Add(new(id, surface, points));
                }
                return near = pieces;
            }
            MeshSurface? Look(ulong key)
            {
                try { return source?.ReadSurfaceAsync(key, _shutdown.Token).GetAwaiter().GetResult(); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or ArgumentException or InvalidCastException) { return null; }
            }
            var survey = RoomSurvey.Read(Around, at, out var failure, (from, outward) => SeesSky(grid, near, aside, from, outward));
            // A mesh edited or dressed keeps its key when it changes: asked for again the next time.
            foreach (ulong key in worn.Values.Where(w => w.Own).Select(w => w.Key).Distinct()) _roomLooks.TryRemove(key, out _);
            var findings = survey is null ? [] : RoomLightChecks.Run(survey, probes, lights, indirect);
            return new RoomReading(at, survey, failure, revision, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds) { Findings = findings };
        });
        var read = _roomRead;
        try { return await read; }
        finally { if (ReferenceEquals(_roomRead, read)) _roomRead = null; }
    }

    public void ForgetRoom() => _roomReading = null;

    // The probes that can light a room around a point, the project's and the game's, and the game's own lights
    // that reach it. The project's lights are its author's business; the ones in the game's lamps (entities) are not read.
    private (RoomLightChecks.Probe[] Probes, RoomLightChecks.Light[] Lights) RoomLights(Vector3 at)
    {
        var probes = new List<RoomLightChecks.Probe>(); var lights = new List<RoomLightChecks.Light>();
        foreach (var item in Document.Objects())
        {
            if (item.ElementProperties is not { } p) continue;
            float far = Vector3.Distance(item.Transform.Position, at);
            if (p.Kind == ElementKind.ReflectionProbe && far < RoomReach + item.Transform.Scale.Length()) probes.Add(new(item.Id, item.Name, item.Transform, (p.Probe ?? new()).EdgeScale));
            else if (p.Kind == ElementKind.Light && item.Element is null && !p.Shadows && far < RoomReach + p.Radius)
                lights.Add(GameLight(item.Id, item.Name, item.Transform, p, LightNodeState.At(item.Original?.Transform.Position ?? item.Transform.Position)));
        }
        return ([.. probes], [.. lights]);
    }

    // With what its node says beyond what Studio reads, once that was read: its unit, a capsule's cone, a panel's one side.
    private static RoomLightChecks.Light GameLight(string id, string name, PlacementTransform at, ElementProperties p, LightNodeState.LightNode? node)
    {
        bool area = p.LightType == LightKind.Area; double candela = node is null ? double.NaN
            : LightStore.CandelaOf(node.Intensity, node.Unit, node.SourceRadius, node.CapsuleLength, area && node.AreaShape == "ALS_Capsule") * Math.Pow(2, node.EV);
        return new(id, name, at.Position, at.Rotation, p.Radius, p.LightType == LightKind.Spot || area && node is { SpotCapsule: true } ? p.OuterAngle : null, p.Shadows,
            double.IsFinite(candela) ? (float)candela : p.Intensity / (4 * MathF.PI), area && node is { AreaTwoSided: false });
    }

    // Every room with a probe of the project in it, or a kind chosen by hand: what its light leaves to look at.
    // Only what is loaded can be measured: the others are counted.
    public async Task<(IReadOnlyList<RoomReading> Rooms, int NotRead)> CheckRoomLights()
    {
        var spots = Document.Project.Changes.Elements.Values.Where(e => e.Properties.Kind == ElementKind.ReflectionProbe).Select(e => e.Transform.Position)
            .Concat(Document.RoomLights.Values.Select(l => l.At)).ToArray();
        var rooms = new List<RoomReading>(); int not = 0;
        foreach (var at in spots)
        {
            if (rooms.Any(r => r.Survey!.Contains(at))) continue;
            var read = await MeasureRoom(at); if (read.Survey is null) not++; else rooms.Add(read);
        }
        return (rooms, not);
    }

    public static string Tell(RoomLightChecks.Finding f) => f.Problem switch
    {
        RoomLightChecks.Problem.NoProbe => Loc.T("The room has no probe of its own: it takes the light of the street."),
        RoomLightChecks.Problem.WallOutside => Loc.F("Wall {0}: {1:0.00} m out of what the probes light in full. It can shine in a dark room.", f.Side, f.Amount),
        RoomLightChecks.Problem.Gap => Loc.F("{0}: {1:0.00} m between the two probes that neither lights in full.", f.Name, f.Amount),
        RoomLightChecks.Problem.NextRoom => Loc.F("{0} goes {1:0.00} m into the room behind wall {2}.", f.Name, f.Amount, f.Side),
        RoomLightChecks.Problem.IndirectEnds => Loc.F("The indirect light \"{0}\" ends inside the room: {1:0.0} m² of it are without, and a straight line can show there.", f.Name, f.Amount),
        RoomLightChecks.Problem.IndirectTwice => Loc.F("\"{0}\" covers another indirect light on {1:0.0} m² of the room: it is lit twice there.", f.Name, f.Amount),
        _ => Loc.F("{0} game light(s) without shadows reach in through the walls, the floor or the ceiling. The strongest: {1}. They are only pointed out.", f.Lights.Length, string.Join(", ", f.Strong.Take(3).Select(l => l.Name)))
    };

    // A finding of the room shown: its probe or light selected.
    public void GoToFinding(RoomLightChecks.Finding f) { if (f.Subject is { } id && Document.TryGetObject(id) is not null) { Select(id); FrameSelection(); } }

    // Once a frame while the Interiors layer shows it: after an edit, once the meshes had the time to follow.
    public void UpdateRoomLight()
    {
        if (_roomReading is not { } last || _roomRead is not null || last.Revision == Document.Revision) return;
        if (_roomChanged.Revision != Document.Revision) { _roomChanged = (Document.Revision, _now); return; }
        if (_now - _roomChanged.Since > 1.2) _ = Again(last.At);
        async Task Again(Vector3 at) { try { await ReadRoomLight(at); } catch (Exception ex) { _roomReading = null; Error = ex.Message; } }
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<ulong, MeshSurface?> _roomLooks = new();

    // The surface a mesh of an object wears: its own drawable's (Own: edited, or in project materials), or the game mesh's.
    private (ulong Key, string? Look, bool Own)? LookOf(string id, string path)
    {
        if (Document.TryGetObject(id) is not { } item) return null;
        if (item.Mesh is { } mesh) { ulong key = MeshKeyFor(id, mesh); return (key, mesh.Appearance, key != mesh.Hash); }
        return item.Original?.EntityParts is { IsDefaultOrEmpty: false } parts && parts.FirstOrDefault(p => string.Equals(p.Mesh.Path, path, StringComparison.OrdinalIgnoreCase)) is { } part ? (part.Mesh.Hash, part.Mesh.Appearance, false) : null;
    }

    // Null: not part of any room's shell (a distant stand-in, a mesh the game never shows).
    private RoomSurvey.Surface? SurfaceOf(string id)
    {
        if (Document.TryGetObject(id) is not { } item) return RoomSurvey.Surface.Solid;
        if (item.Deleted || IsFarStandIn(item) || Outliner.EntryOf(id).SunCap) return null;
        if (item.ElementProperties?.Kind == ElementKind.Door) return RoomPieces.SurfaceOf("", door: true);
        return RoomPieces.SurfaceOf(item.Mesh?.Path ?? item.Original?.Entity?.Template ?? item.ElementProperties?.Resource ?? "");
    }

    private static bool IsFarStandIn(ScenePlacement item) => item.Original?.Source.NodeType is { } type && (NodeFamilies.IsProxy(type) || type == "worldBuildingProxyMeshNode");

    // Any way up and out that is open for a street's width: with buildings across it, it is still outdoors. A ceiling is met sooner.
    private const float StreetWide = 18;
    private static bool SeesSky(PlacementGrid grid, IReadOnlyList<RoomSurvey.Piece> near, IReadOnlySet<string> aside, Vector3 from, Vector3 outward)
    {
        var start = Coordinates.GameToView(from); var side = new Vector3(-outward.Y, outward.X, 0);
        foreach (float up in new[] { 60f, 35f, 15f })
            foreach (float turn in new[] { 0f, 40f, -40f })
            {
                var (sinUp, cosUp) = MathF.SinCos(up * MathF.PI / 180); var (sin, cos) = MathF.SinCos(turn * MathF.PI / 180);
                var way = (outward * cos + side * sin) * cosUp + Vector3.UnitZ * sinUp;
                if (grid.RaycastHit(new(start, Coordinates.GameToView(way)), StreetWide, ignoreIds: aside) is null && !RoomSurvey.Meets(near, from, way, StreetWide)) return true;
            }
        return false;
    }

    // Chosen by hand; null: back to what the openings say. One undo step.
    public bool SetRoomKind(RoomLightKind? kind)
    {
        if (_roomReading is not { Survey: { } room } now) return false;
        if (!Apply(() => Document.SetRoomLightKind(room, now.At, kind))) return false;
        Relit(now);
        Status = Loc.F("This room: {0}", RoomKindName(kind ?? room.Kind));
        return true;
    }

    // The room is as it was: only what lights it changed.
    private void Relit(RoomReading now)
    {
        var (probes, lights) = RoomLights(now.At);
        _roomReading = now with { Revision = Document.Revision, Findings = RoomLightChecks.Run(now.Survey!, probes, lights, IndirectAround(now.At)) };
        _roomIndirect = RoomIndirectNow;
    }

    // The project's probes that stand in the room shown, and what the ones made here hold (or will).
    public AuthoredElement[] RoomProbesNow => _roomReading?.Survey is { } room ? Document.ProbesIn(room) : [];
    public RoomProbeLook RoomLook => (_roomReading?.Survey is { } room ? Document.RoomLightOf(room)?.Look : null) ?? _roomLook;
    private RoomProbeLook _roomLook = new();

    // Chosen for the room shown: its probes take it at once, the next ones made too.
    public bool SetRoomLook(RoomProbeLook look)
    {
        if (_roomReading is not { Survey: { } room } now) return false;
        if (!Apply(() => { look = look.Validated(); Document.SetRoomLook(room, look, NearestCapture(now.At)); })) return false;
        _roomLook = look; Relit(now); return true;
    }

    // The interior zones of the room shown, and how it sounds: as they do, or by what it is and how large.
    public AuthoredElement[] RoomZonesNow => _roomReading?.Survey is { } room ? Document.ZonesIn(room) : [];
    public InteriorSettings? RoomSound => _roomReading?.Survey is not { } room ? null : RoomZonesNow.FirstOrDefault()?.Properties.Interior ?? RoomZones.Heard(RoomKindChosen ?? room.Kind, room.Area);

    // The boxes that light the room shown in full (RoomProbes), and the zones that make it an interior: those boxes, or one around them.
    // instead: the ones that stand in it already are replaced (a new zone sounds as the old one did); without it, a room
    // that has some is left alone. One undo step for both.
    public async Task<bool> MakeRoomSet(bool probes, bool zone, bool instead)
    {
        if (_roomReading is not { Survey: { } room } now) return false;
        string[] lit = probes ? [.. Document.ProbesIn(room).Select(e => e.Id)] : [], heard = zone ? [.. Document.ZonesIn(room).Select(e => e.Id)] : [];
        if (!instead && lit.Length > 0) { Error = Loc.T("This room has probes already: ask for them to be made again."); return false; }
        if (!instead && heard.Length > 0) { Error = Loc.T("This room has an interior zone already: ask for it to be made again."); return false; }
        var (boxes, around) = await Task.Run(() => RoomProbes.Fit(room) is var fit ? (fit, RoomProbes.Joined(room, fit)) : default);
        if (!ReferenceEquals(_roomReading, now) || now.Revision != Document.Revision) { Error = Loc.T("The project changed while the room was measured: read the room again."); return false; }
        string Named(string one, string many, int of, int i) => of == 1 ? Loc.T(one) : Loc.F(many, i + 1);
        var sound = RoomSound!;
        if (!Apply(() => Document.SetRoomSet(room, now.At,
            probes ? new(boxes, RoomLook, NearestCapture(now.At), lit, i => Named("Room probe", "Room probe {0}", boxes.Length, i)) : null,
            zone ? new(around, sound, heard, i => Named("Room zone", "Room zone {0}", around.Length, i)) : null))) return false;
        if (zone) ElementVersion++;
        Relit(now);
        Status = !zone ? Loc.F("{0} probe(s) made for the room", boxes.Length) : !probes ? Loc.F("{0} interior zone(s) made for the room", around.Length) : Loc.F("{0} probe(s) and {1} interior zone(s) made for the room", boxes.Length, around.Length);
        return true;
    }

    private string? NearestCapture(Vector3 at) => Document.Objects().Where(o => o.Element is null && o.ElementProperties is { Kind: ElementKind.ReflectionProbe, Resource.Length: > 0 })
        .MinBy(o => Vector3.DistanceSquared(o.Transform.Position, at))?.ElementProperties!.Resource;

    public static string RoomKindName(RoomLightKind kind) => kind switch
    {
        RoomLightKind.Windowed => Loc.T("with windows"), RoomLightKind.Corridor => Loc.T("corridor"), _ => Loc.T("no windows (no daylight)")
    };

    public static string Describe(RoomSurvey room)
    {
        int windows = room.Openings.Count(o => o.Kind == RoomOpeningKind.Window), sky = room.Openings.Count(o => o.Kind == RoomOpeningKind.Window && o.Outdoors);
        return Loc.F("{0:0.0} m² · {1:0.0} × {2:0.0} m, {3:0.0} m high · {4} sides · windows: {5} ({6} to the open) · doors: {7} · open ways: {8}", room.Area, room.Length, room.Width, room.Ceiling - room.Floor,
            room.Sides.Count, windows, sky, room.Openings.Count(o => o.Kind == RoomOpeningKind.Door), room.Openings.Count(o => o.Kind == RoomOpeningKind.Passage));
    }

    public static string Explain(RoomSurvey.Failure failure) => failure.Why switch
    {
        RoomSurvey.Refusal.NoFloor => Loc.T("No floor is loaded under the point."),
        RoomSurvey.Refusal.NoCeiling => Loc.T("Nothing is overhead: a room needs a ceiling."),
        RoomSurvey.Refusal.InWall => Loc.T("The point is in a wall: look at the middle of the floor."),
        _ => failure.Leak is null ? Loc.T("The walls here do not close a room.") : Loc.T("The walls here do not close a room: the red mark shows where it is open.")
    };

    // The room's face on the floor, the middle of its walls (as far as its light goes) and its openings.
    private void RoomLightOverlay()
    {
        if (Layer != EditLayer.Interior || _roomReading is not { } now) return;
        void Line(Vector3 a, Vector3 b, Vector4 color) => _renderer.OverlayLines.Add(new(Coordinates.GameToView(a), Coordinates.GameToView(b), color));
        if (now.Survey is not { } room)
        {
            if (now.Failure.Leak is { } leak) for (int i = 0; i < 3; i++) Line(new(leak + new Vector2(i == 0 ? .5f : 0, i == 1 ? .5f : 0), now.At.Z + (i == 2 ? 1 : 0)), new(leak - new Vector2(i == 0 ? .5f : 0, i == 1 ? .5f : 0), now.At.Z - (i == 2 ? 1 : 0)), new(1, .3f, .25f, 1));
            return;
        }
        Vector4 face = new(.35f, .85f, 1, 1), middle = new(.35f, .85f, 1, .4f); float z = room.Floor + .03f;
        foreach (var side in room.Sides)
        {
            Line(new(side.A, z), new(side.B, z), face); Line(new(side.A, room.Ceiling - .03f), new(side.B, room.Ceiling - .03f), middle);
            if (side.Thickness is { } thick) { var off = side.Outward * thick / 2; Line(new(side.A + off, z), new(side.B + off, z), middle); }
        }
        RoomIndirectOverlay(room, Line);
        foreach (var o in room.Openings)
        {
            var side = room.Sides[o.Side]; Vector2 a = side.A + side.Along * o.From - side.Outward * .02f, b = side.A + side.Along * o.To - side.Outward * .02f;
            var color = o.Kind switch { RoomOpeningKind.Window when o.Outdoors => new Vector4(1, .85f, .3f, 1), RoomOpeningKind.Window => new(.7f, .7f, .7f, 1), RoomOpeningKind.Door => new(1, .55f, .2f, 1), _ => new(.6f, 1, .6f, 1) };
            Line(new(a, o.Bottom), new(b, o.Bottom), color); Line(new(a, o.Top), new(b, o.Top), color); Line(new(a, o.Bottom), new(a, o.Top), color); Line(new(b, o.Bottom), new(b, o.Top), color);
        }
        // What is wrong with its light: a red cross where it is worst, the whole foot of a wall its probes miss.
        Vector4 wrong = new(1, .2f, .2f, 1);
        foreach (var f in now.Findings)
        {
            if (f.Problem == RoomLightChecks.Problem.WallOutside && f.Side is { } missed)
                for (int i = 1; i <= 3; i++) { var s = room.Sides[missed]; Line(new(s.A - s.Outward * .02f, room.Floor + .04f * i), new(s.B - s.Outward * .02f, room.Floor + .04f * i), wrong); }
            foreach (var at in f.Problem == RoomLightChecks.Problem.GameLight ? f.Strong.Take(3).Select(l => l.At) : [f.At])
                foreach (var axis in new[] { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ }) Line(at - axis * .2f, at + axis * .2f, wrong);
        }
    }
}
