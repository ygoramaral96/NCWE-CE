// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Nodes;
using NCWE.Core;
using NCWE.Core.MeshEditing;
using NCWE.Mcp;

static void Check(bool condition, string scenario)
{
    if (!condition) throw new Exception(scenario);
    Console.WriteLine($"PASS {scenario}");
}

var sector = new ResourceIdentity(0xabcd, @"base\sample.streamingsector", "sample");
SourcePlacement Mesh(int n) => new(new(sector, n, n, -1, (ulong)n + 1, "worldMeshNode", 4, 0),
    $"Lamp {n}", new(42, @"base\lamp.mesh"), new(new(n, 0, 0), Quaternion.Identity, Vector3.One),
    PlacementSupport.NodeTransform) { Occluder = new("Default") };
var doc = new EditorDocument(ProjectData.Create("Restore"));
var snapshot = new SectorSnapshot(sector, 4, 1, "exterior", [Mesh(0), Mesh(1), Mesh(2), Mesh(3)], []);
doc.Attach(snapshot);
var ids = snapshot.Placements.Select(p => p.Id).ToArray();
var moved = new PlacementTransform(new(10, 0, 0), Quaternion.Identity, Vector3.One);
doc.TransformMany(new Dictionary<string, PlacementTransform> { [ids[1]] = moved });
doc.DeleteMany(ids.Take(3));
var (total, items) = doc.ListDeleted("ABCD", "mesh", "lamp", 1);
Check(total == 3 && items.Single().Id == ids[0] && doc.ListDeleted(name: "missing").Total == 0, "filtered and capped list");

var reopened = new EditorDocument(doc.Project);
Check(reopened.ListDeleted("sample").Total == 3 && reopened.Undelete([ids[0]]).Single().Status == "restored"
    && reopened.ListDeleted().Total == 2, "restore without loaded geometry");

reopened.ReadOnly = true;
try { reopened.Undelete([ids[1]]); throw new Exception("Viewer could edit"); }
catch (InvalidOperationException) { Check(reopened.ListDeleted().Total == 2, "read-only session"); }

var changes = doc.Project.Changes;
var actor = new SourceAnchor(sector, 3, 3, -1, 4, "worldCollisionNode", 4, 0);
var deletion = new PlacementEdit(actor, Deleted: true) { DisabledShapes = [1] };
var collision = new EditorDocument(doc.Project with
{
    Changes = changes with { Modified = changes.Modified.Add(actor.ObjectId, deletion) }
});
collision.RestoreMany([actor.ObjectId]);
Check(collision.Project.Changes.Modified[actor.ObjectId] == (deletion with { Deleted = false }), "keep disabled shapes");

var results = doc.Undelete([ids[0], ids[1], ids[0], "unknown", ids[3]]);
Check(results.Select(r => r.Status).SequenceEqual(["restored", "restored", "not_found", "not_deleted"]), "mixed batch");
var edits = doc.Project.Changes.Modified;
Check(!edits.ContainsKey(ids[0]) && edits[ids[1]].Transform == moved && !edits[ids[1]].Deleted
    && edits[ids[2]].Deleted, "preserve movement and unrelated deletion");
Check(doc.Undelete([ids[0]]).Single().Status == "not_deleted", "already restored");
doc.Undo();
Check(doc.ListDeleted().Total == 3, "one undo after no-op");
doc.Redo();
Check(doc.ListDeleted().Items.Single().Id == ids[2], "redo batch");

var copy = doc.SetOccluder(ids[3], new("None"));
doc.RestoreMany([ids[3]]);
Check(doc.ListDeleted().Items.Any(i => i.ReplacedBy == copy) &&
    doc.Undelete([ids[3]]).Single() == new UndeleteResult(ids[3], "replaced", copy), "protect replacement");
Check(doc.RestoreOriginal([copy]).Single() == ids[3] && !doc.Project.Changes.Added.ContainsKey(copy)
    && doc.Project.Changes.Modified[ids[2]].Deleted, "restore original only");
doc.Undo();
Check(doc.Project.Changes.Added.ContainsKey(copy), "undo original restore");
doc.Redo();
Check(!doc.Project.Changes.Added.ContainsKey(copy), "redo original restore");

var studio = new RecordingStudio();
var catalog = new ToolCatalog(studio, new());
var tools = catalog.ListJson();
foreach (var (name, op) in new[] { ("list_deleted", "api.deleted"), ("undelete", "api.undelete"), ("restore_original", "api.restore") })
{
    var tool = tools.Single(t => (string?)t!["name"] == name)!;
    var input = name == "list_deleted" ? new JsonObject { ["limit"] = 1 } : new JsonObject { ["ids"] = new JsonArray(ids[0]) };
    await catalog.CallAsync(name, input, default);
    Check((bool)tool["annotations"]!["readOnlyHint"]! == (name == "list_deleted")
        && (bool)tool["annotations"]!["destructiveHint"]! == (name == "restore_original")
        && studio.Operation == op && JsonNode.DeepEquals(input, studio.Input), $"discover and forward {name}");
}

// A new project mesh never occludes unless set; a copy of a game node keeps the game's setting.
var piece = new AuthoredPlacement("a:piece", "Wall", new(42, @"base\lamp.mesh"), PlacementTransform.Identity);
ScenePlacement Shown(AuthoredPlacement added) => new(added.Id, added.Name, added.Mesh, added.Transform, null, false, false, null) { Added = added };
Check(Shown(piece).Occluder == MeshOccluder.ProjectDefault && MeshOccluder.ProjectDefault.Type == "None", "project mesh occluder defaults to None");
Check(Shown(piece with { Occluder = new("Exterior") }).Occluder?.Type == "Exterior", "project mesh keeps its own occluder");
Check(Shown(piece with { Template = snapshot.Placements[0].Source }).Occluder is null, "copy of a game node keeps the game's occluder");
// Probe sky scale: projects without it read the game's 1; it is validated and kept in the project file.
var oldProbe = System.Text.Json.JsonSerializer.Deserialize<ReflectionProbeSettings>("""{"HideSkyColor":true}""")!;
Check(oldProbe.SkyScale == 1 && oldProbe.HideSkyColor, "probe without sky scale reads 1");
Check(System.Text.Json.JsonSerializer.Deserialize<ReflectionProbeSettings>(System.Text.Json.JsonSerializer.Serialize(oldProbe with { SkyScale = 0 }))!.SkyScale == 0, "probe sky scale round trip");
try { _ = (oldProbe with { SkyScale = -1 }).Validated(); Check(false, "negative sky scale refused"); }
catch (InvalidDataException) { Check(true, "negative sky scale refused"); }

// An opening belongs to its window: it follows the window, closes with it, and is copied with it.
{
    var wallAt = new PlacementTransform(new(-2210.5f, 1840.25f, 12), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, .7f), new(1, 1, 1.5f));
    var windowAt = new PlacementTransform(wallAt.Position + new Vector3(0, 0, 1), wallAt.Rotation, Vector3.One);
    AuthoredPlacement New(string id, ulong mesh, PlacementTransform at) => new(id, id, new(mesh, $@"base\{mesh}.mesh"), at);
    var house = new EditorDocument(ProjectData.Create("Openings"));
    house.AddBatch([New("a:wall", 7, wallAt), New("a:other", 7, wallAt with { Position = wallAt.Position + new Vector3(30, 0, 0) })], [], [], "Walls");
    ImmutableArray<MeshEditOp> Ops(string id) => house.Project.Changes.Added[id].MeshEdit?.Ops ?? [];
    CutBoxOp Cut(string id) => Ops(id).OfType<CutBoxOp>().Single();
    // The opening's centre in the world (game axes).
    Vector3 Where(string id) => Coordinates.ViewToGame(Vector3.Transform(Cut(id).Center, house.Project.Changes.Added[id].Transform.ViewMatrix));
    bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .002f;
    Matrix4x4.Invert(wallAt.ViewMatrix, out var toWall);
    var local = Vector3.Transform(Coordinates.GameToView(windowAt.Position), toWall);
    var box = new CutBoxOp(local, Quaternion.Identity, new(.6f, .5f, .3f));

    house.PlaceInWall("a:wall", New("a:window", 9, windowAt), null, windowAt, box, "Place window");
    Check(house.WallOf("a:window") == "a:wall" && OpeningLink.Same(Cut("a:wall"), box, 1e-4f) && Near(Where("a:wall"), windowAt.Position), "opening made for a window");
    house.Undo();
    Check(!house.Project.Changes.Added.ContainsKey("a:window") && house.Project.Changes.Added["a:wall"].MeshEdit is null, "window and opening are one undo step");
    house.Redo();

    var kept = Cut("a:wall");
    house.RenameObject("a:window", "Window 1");
    Check(ReferenceEquals(Cut("a:wall"), kept), "an unrelated edit leaves the opening alone");
    var slid = windowAt with { Position = windowAt.Position + new Vector3(.4f, .3f, .2f) };
    house.Transform("a:window", slid);
    Check(Near(Where("a:wall"), slid.Position), "opening follows the window");
    house.Transform("a:window", slid with { Scale = new(2, 1, 1) });
    Check(MathF.Abs(Cut("a:wall").HalfSize.X - 1.2f) < 1e-3f && MathF.Abs(Cut("a:wall").HalfSize.Y - .5f) < 1e-3f, "opening is resized with the window");
    house.Undo(); house.Undo();
    Check(Near(Where("a:wall"), windowAt.Position), "undo brings the opening back");

    var step = new Vector3(5, -3, 0);
    kept = Cut("a:wall");
    house.TransformMany(new Dictionary<string, PlacementTransform> { ["a:wall"] = wallAt with { Position = wallAt.Position + step }, ["a:window"] = windowAt with { Position = windowAt.Position + step } });
    Check(ReferenceEquals(Cut("a:wall"), kept), "wall and window moved together keep the same cut");
    house.Undo();

    var copies = house.DuplicateMany(["a:wall", "a:window"]);
    Check(house.WallOf(copies[1]) == copies[0] && house.WallOf("a:window") == "a:wall", "copied wall opens for the copied window");
    house.Transform("a:window", slid);
    Check(Near(Where("a:wall"), slid.Position) && Near(Where(copies[0]), windowAt.Position), "each window moves its own opening");
    house.Undo(); house.Undo();
    var alone = house.DuplicateMany(["a:wall"]).Single();
    Check(Ops(alone).Single() is CutBoxOp { Link: null } && house.WallOf("a:window") == "a:wall", "a wall copied alone keeps a plain opening");
    house.Undo();

    var file = System.Text.Json.JsonSerializer.Deserialize<ProjectData>(System.Text.Json.JsonSerializer.Serialize(house.Project, ProjectStorage.JsonOptions), ProjectStorage.JsonOptions)!;
    EditorDocument.ValidateProject(file);
    Check(file.Changes.Added["a:wall"].MeshEdit!.Ops.Single() is CutBoxOp { Link.Piece: "a:window" }, "link is kept in the project file");
    var edit = house.Project.Changes.Added["a:wall"].MeshEdit!;
    Check(MeshEdits.Signature(edit) == MeshEdits.Signature(edit with { Ops = [Cut("a:wall") with { Link = null }] })
        && !System.Text.Json.JsonSerializer.Serialize<MeshEditOp>(box, ProjectStorage.JsonOptions).Contains("Link"), "link changes neither the cooked mesh's name nor older projects");

    var there = windowAt with { Position = windowAt.Position + new Vector3(30, 0, 0) };
    house.PlaceInWall("a:other", null, "a:window", there, box, "Move window");
    Check(Ops("a:wall").IsEmpty && house.WallOf("a:window") == "a:other", "a window moved to another wall closes the first");
    house.Undo();

    house.Delete("a:window");
    Check(Ops("a:wall").IsEmpty, "deleting the window closes the wall");
    house.Undo();
    Check(Ops("a:wall").Length == 1, "undo opens it again");

    // Faces named by number after the cut would point elsewhere if it moved.
    house.EditMesh("a:wall", [new DeleteFacesOp([new(0, [0])])]);
    kept = Cut("a:wall");
    house.Transform("a:window", slid);
    Check(ReferenceEquals(Cut("a:wall"), kept), "an opening under later face edits stays");
    house.Delete("a:window");
    Check(Cut("a:wall").Link is null, "and becomes a plain opening when its window goes");
    house.Undo(); house.Undo(); house.Undo();
    Check(house.UnlinkOpening("a:window") && house.WallOf("a:window") is null && Ops("a:wall").Length == 1, "unlink keeps the opening");
}

// Rooms drawn with a kit (RoomPlan): whole pieces, closed corners, faces the right way, a floor without gaps.
{
    var kit = new[] { new RoomPlan.Wall(3, -3, 0, .2f), new(2, -2, 0, .2f), new(1, -1, 0, .2f), new(6, -6, 0, .2f) };
    float[] Lengths(float span) => [.. RoomPlan.Fit(span, kit).Pieces.Select(i => kit[i].Length)];
    Check(Lengths(8.1f).SequenceEqual([6f, 2]) && Lengths(.1f).SequenceEqual([1f]) && Lengths(4.6f).SequenceEqual([3f, 2]), "a side is the nearest sum of whole pieces, the fewest");
    Check(RoomPlan.Fit(4.2f, [new(3, -3, 0, .2f)]).Total == 3, "a kit of one length keeps to it");
    var corner = new Vector3(100, 50, 7);
    foreach (float yaw in new[] { 0f, 30, 135 })
        foreach (var (a, b) in new[] { (5f, 4f), (-7f, 3f), (-4f, -8f) })
            foreach (bool outside in new[] { false, true })
            {
                var plan = RoomPlan.Room(kit, corner, yaw, a, b, outside, default);
                var middle = plan.Corner + plan.U * plan.Width / 2 + plan.V * plan.Depth / 2;
                // Each side in the room's frame: every piece's two ends on the outline, their lengths adding up to it.
                float run = 0; bool on = true, looks = true;
                foreach (var set in plan.Walls)
                {
                    var w = kit[set.Index]; float plane = outside ? w.Outer : w.Inner;
                    foreach (float x in new[] { w.Start, w.Start + w.Length })
                    {
                        var end = set.At.Position + Vector3.Transform(new(x, plane, 0), set.At.Rotation) - plan.Corner;
                        float p = Vector3.Dot(end, plan.U), q = Vector3.Dot(end, plan.V);
                        on &= p > -.001f && p < plan.Width + .001f && q > -.001f && q < plan.Depth + .001f
                            && MathF.Min(MathF.Min(MathF.Abs(p), MathF.Abs(p - plan.Width)), MathF.Min(MathF.Abs(q), MathF.Abs(q - plan.Depth))) < .001f;
                    }
                    run += w.Length;
                    looks &= Vector3.Dot(Vector3.Transform(Vector3.UnitY, set.At.Rotation), middle - set.At.Position) > 0 != outside;
                }
                Check(on && looks && MathF.Abs(run - 2 * (plan.Width + plan.Depth)) < .001f && MathF.Abs(plan.Width - MathF.Abs(a)) < .001f && MathF.Abs(plan.Depth - MathF.Abs(b)) < .001f,
                    $"a closed room ({a} x {b}, turned {yaw}, {(outside ? "outside" : "inside")})");
            }
    var line = RoomPlan.Room(kit, corner, 0, 5, .2f, false, corner + new Vector3(0, 9, 0));
    Check(line.Depth == 0 && line.Walls.Count == 2 && Vector3.Transform(Vector3.UnitY, line.Walls[0].At.Rotation).Y > .99f, "a drag along one side is a wall facing the viewer");
    var tiles = new[] { new RoomPlan.Tile(6, 3, -6, -3), new(3, 3, -3, -3), new(3, 2, -3, -2), new(3, 1, -3, -1), new(1, 1, -1, -1) };
    foreach (float yaw in new[] { 0f, 135 })
    {
        var room = RoomPlan.Room(kit, corner, yaw, 8, 5, false, default); var seen = new int[8, 5]; bool level = true;
        foreach (var set in RoomPlan.Fill(room, tiles, 7.5f))
        {
            var t = tiles[set.Index]; level &= set.At.Position.Z == 7.5f;
            for (int i = 0; i < t.Length; i++) for (int j = 0; j < t.Width; j++)
            {
                var c = set.At.Position + Vector3.Transform(new(t.StartX + i + .5f, t.StartY + j + .5f, 0), set.At.Rotation) - room.Corner;
                seen[(int)MathF.Floor(Vector3.Dot(c, room.U)), (int)MathF.Floor(Vector3.Dot(c, room.V))]++;
            }
        }
        Check(level && seen.Cast<int>().All(n => n == 1), $"the floor covers the room once (turned {yaw})");
    }
    Check(RoomPlan.Fill(RoomPlan.Room(kit, corner, 0, 3, 3, false, default), [tiles[0]], 0).Count == 0, "no floor when the kit cannot fill it");
    var first = RoomPlan.Room(kit, corner, 30, 3, 3, false, default); var side = first.Walls[0];
    var near = first.Corner + first.U * 3.1f - first.V * .2f;
    Check(RoomPlan.Join(near, side.At, 30, -3, 3) is { } joined && Vector3.Distance(joined, first.Corner + first.U * 3) < .001f && RoomPlan.Join(near + first.U * 3, side.At, 30, -3, 3) is null, "the next room starts at the corner of the last");
}

// A wall pulled along its normal (WallPull): the walls that end at it and the tiles follow.
foreach (float turn in new[] { 0f, 30, 90, 200 })
foreach (bool outside in new[] { false, true })
{
    string of = $"({turn}, {(outside ? "outer" : "inner")})";
    // Pieces of 1, 2 and 3 m, 0.2 thick, that run from -L to 0 with their back at the origin.
    var kit = new[] { 3f, 2, 1 }.Select(l => new RoomPlan.Wall(l, -l, 0, .2f)).ToArray();
    IReadOnlyList<IReadOnlyList<WallPull.Size>> sizes = [[.. kit.Select(k => new WallPull.Size(k.Length, k.Start))]];
    int next = 0; var spin = new EulerAngles(turn, 0, 0).ToQuaternion(); var origin = new Vector3(100, 50, 7);
    Vector3 W(float x, float y) => origin + Vector3.Transform(new Vector3(x, y, 0), spin);
    List<WallPull.Wall> Room(float x, float y, float w, float d) => [.. RoomPlan.Room(kit, W(x, y), turn, w, d, outside, default).Walls.Select(p => new WallPull.Wall($"w{next++}", p.At, kit[p.Index].Length, kit[p.Index].Start, 0, .2f, 0, false))];
    List<WallPull.Wall> After(List<WallPull.Wall> walls, WallPull.Plan plan) => [.. walls.Where(w => !plan.Dropped.Contains(w.Id)).Select(w => plan.Side.Contains(w.Id) ? w with { At = w.At with { Position = w.At.Position + plan.Move } } : w),
        .. plan.Added.Select(p => new WallPull.Wall($"w{next++}", p.At, kit[p.Size].Length, kit[p.Size].Start, 0, .2f, 0, false))];
    // What the walls cover, in tenths of a metre, whatever the pieces are.
    HashSet<(int, int, int)> Cover(IEnumerable<WallPull.Wall> walls)
    {
        var set = new HashSet<(int, int, int)>(); var back = Quaternion.Inverse(spin);
        foreach (var w in walls) for (float x = w.Start + .05f; x < w.Start + w.Length; x += .1f)
            if (Vector3.Transform(w.At.Position + Vector3.Transform(new Vector3(x, .1f, 0), w.At.Rotation) - origin, back) is var p) set.Add(((int)MathF.Floor(p.X * 10 + .001f), (int)MathF.Floor(p.Y * 10 + .001f), 0));
        return set;
    }
    float Length(IEnumerable<WallPull.Wall> walls) => walls.Sum(w => w.Length);
    // The piece of the far side of a room (its line at y) whose middle is at x.
    string Far(List<WallPull.Wall> walls, float x, float y) => walls.OrderBy(w => Vector3.Distance(w.At.Position + Vector3.Transform(new Vector3(w.Start + w.Length / 2, .1f, 0), w.At.Rotation), W(x, y))).First().Id;
    float Out(List<WallPull.Wall> walls, string id) => Vector3.Dot(Vector3.Transform(Vector3.UnitY, walls.First(w => w.Id == id).At.Rotation), Vector3.Transform(Vector3.UnitY, spin));
    foreach (float pull in new[] { 1f, 4, -1, -2 })
    {
        var room = Room(0, 0, 6, 4); string id = Far(room, 1.5f, 4); float face = Out(room, id) > 0 ? 1 : -1;
        var plan = WallPull.Pull(room, id, pull * face + .1f, sizes)!; var made = After(room, plan); var wanted = Room(0, 0, 6, 4 + pull);
        Check(MathF.Abs(plan.Distance - pull * face) < .001f && plan.Side.Count == 2 && Cover(made).SetEquals(Cover(wanted)) && MathF.Abs(Length(made) - Length(wanted)) < .01f, $"a wall pulled {pull} m is the room drawn that size {of}");
        // Back again: the room as it was.
        var again = WallPull.Pull(made, id, -pull * face, sizes)!;
        Check(Cover(After(made, again)).SetEquals(Cover(room)), $"and pushed back it is the first room {of}");
    }
    {
        // Two rooms side by side, a wall each along x = 6: only the first one's far wall goes, and what is between them reaches it.
        var a = Room(0, 0, 6, 4); var b = Room(6, 0, 3, 4); var both = a.Concat(b).ToList(); string id = Far(a, 1.5f, 4); float face = Out(a, id) > 0 ? 1 : -1;
        var plan = WallPull.Pull(both, id, 2 * face, sizes)!; var made = After(both, plan);
        Check(MathF.Abs(plan.Distance - 2 * face) < .001f && plan.Side.All(s => a.Any(w => w.Id == s)) && Cover(made).IsSupersetOf(Cover(Room(0, 0, 6, 6))) && Cover(made).IsSupersetOf(Cover(b)), $"the next room keeps its wall {of}");
        plan = WallPull.Pull(both, id, -2 * face, sizes)!; made = After(both, plan);
        Check(MathF.Abs(plan.Distance + 2 * face) < .001f && Cover(made).IsSupersetOf(Cover(b)), $"nor is it opened by a push {of}");
        // The wall between them, both faces: one room gains what the other loses.
        string mid = Far(a, 6, 2); face = Vector3.Dot(Vector3.Transform(Vector3.UnitY, a.First(w => w.Id == mid).At.Rotation), Vector3.Transform(Vector3.UnitX, spin)) > 0 ? 1 : -1;
        plan = WallPull.Pull(both, mid, face, sizes)!; made = After(both, plan);
        Check(MathF.Abs(plan.Distance - face) < .001f && Cover(made).SetEquals(Cover(Room(0, 0, 7, 4).Concat(Room(7, 0, 2, 4)))), $"the wall between two rooms moves both faces {of}");
    }
    {
        // A door in the wall beside: it can be left behind but not eaten.
        var room = Room(0, 0, 6, 6); string id = Far(room, 1.5f, 6), door = Far(room, 0, 4.5f), low = Far(room, 0, 1.5f); float face = Out(room, id) > 0 ? 1 : -1;
        var held = room.Select(w => w.Id == low ? w with { Fixed = true } : w).ToList();
        var plan = WallPull.Pull(held, id, -5 * face, sizes)!;
        Check(MathF.Abs(plan.Distance + 3 * face) < .001f && !plan.Dropped.Contains(low), $"a door stops the wall {of}");
        plan = WallPull.Pull([.. room.Select(w => w with { Fixed = true })], id, -5 * face, sizes)!;
        Check(plan.Distance == 0 && plan.Dropped.Count == 0 && WallPull.Pull(room, "none", 1, sizes) is null, $"held on all sides it stays {of}");
        plan = WallPull.Pull([.. room, .. RoomPlan.Line(kit, W(0, 9), Vector3.Transform(Vector3.UnitX, spin), 6, false, W(3, 0)).Walls.Select(p => new WallPull.Wall($"w{next++}", p.At, kit[p.Index].Length, kit[p.Index].Start, 0, .2f, 0, false))], id, 8 * face, sizes)!;
        Check(MathF.Abs(plan.Distance) is > 1 and < 3, $"the next wall stops it too {of}");
        _ = door;
    }
    {
        // The floor: tiles of 3, 2 and 1 m laid as the room was drawn.
        var tiles = new RoomPlan.Tile[] { new(3, 3, 0, 0), new(2, 2, 0, 0), new(1, 1, 0, 0) };
        var drawn = RoomPlan.Room(kit, W(0, 0), turn, 6, 4, outside, default);
        WallPull.Tile Of(RoomPlan.Piece p, string name) => new(name, p.At, tiles[p.Index].Length, tiles[p.Index].Width, 0, 0, 0);
        var floor = RoomPlan.Fill(drawn, tiles, 7).Select((p, i) => Of(p, $"t{i}")).ToList(); var room = drawn.Walls.Select(p => new WallPull.Wall($"w{next++}", p.At, kit[p.Index].Length, kit[p.Index].Start, 0, .2f, 0, false)).ToList();
        string id = Far(room, 1.5f, 4); float face = Out(room, id) > 0 ? 1 : -1;
        bool Covers(IReadOnlyList<WallPull.Tile> laid, float depth)
        {
            var count = new Dictionary<(int, int), int>(); var back = Quaternion.Inverse(spin);
            foreach (var t in laid) for (float x = .25f; x < t.Length; x += .5f) for (float y = .25f; y < t.Width; y += .5f)
                if (Vector3.Transform(t.At.Position + Vector3.Transform(new Vector3(x, y, 0) * t.At.Scale, t.At.Rotation) - origin, back) is var p && ((int)MathF.Floor(p.X * 2), (int)MathF.Floor(p.Y * 2)) is var k) count[k] = count.GetValueOrDefault(k) + 1;
            return count.Count == (int)(6 * depth * 4) && count.Values.All(c => c == 1) && count.Keys.All(k => k.Item1 is >= 0 and < 12 && k.Item2 >= 0 && k.Item2 < depth * 2);
        }
        foreach (float pull in new[] { 3f, -1, -3 })
        {
            var plan = WallPull.Pull(room, id, pull * face, sizes)!; var (dropped, laid) = WallPull.Tiles(plan, floor);
            var made = floor.Where(t => !dropped.Contains(t.Id)).Concat(laid.SelectMany(l => RoomPlan.Fill(new([], l.Width, l.Depth, l.Corner, plan.Frame.T, plan.Frame.N), tiles, 7).Select(p => Of(p, "n")))).ToArray();
            Check(Covers(floor, 4) && Covers(made, 4 + pull), $"the floor follows {pull} m {of}");
        }
    }
}

// The construction view (ConstructionCut): one storey, without the walls in front.
{
    // A module 3 m long, 0.2 thick, 4 high, in view axes, turned about the upright.
    var module = new Bounds3(new(-1.5f, 0, -.1f), new(1.5f, 4, .1f));
    Matrix4x4 At(float x, float y, float z, float turn = 0) => Matrix4x4.CreateRotationY(turn * MathF.PI / 180) * Matrix4x4.CreateTranslation(x, y, z);
    ConstructionCut.Wall Wall(string id, Matrix4x4 at) => ConstructionCut.AsWall(id, module, at)!.Value;
    bool Bounded(ConstructionCut cut, Bounds3 b, Matrix4x4 at) => cut.Hides(InstanceBounds.From(b, at));
    Check(ConstructionCut.AsWall("s", new(new(-1, 0, -.4f), new(1, .9f, .4f)), At(0, 0, 0)) is null && ConstructionCut.AsWall("f", new(new(-1.5f, -.2f, -1.5f), new(1.5f, 0, 1.5f)), At(0, 0, 0)) is null, "furniture and floors are no walls");
    Check(ConstructionCut.AsWall("l", new(new(-1.5f, -.1f, 0), new(1.5f, .1f, 4)), Matrix4x4.CreateRotationX(-MathF.PI / 2)) is { } raised && MathF.Abs(raised.High - raised.Low - 4) < .01f, "a wall made lying down is a wall once raised");
    foreach (float turn in new[] { 0f, 45, 100 })
    {
        // A room 3 x 3 on the ground and one on it, all turned about the middle.
        var spin = Matrix4x4.CreateRotationY(turn * MathF.PI / 180);
        (string Id, Matrix4x4 At)[] sides = [("near", At(0, 0, 1.5f)), ("far", At(0, 0, -1.5f)), ("left", At(-1.5f, 0, 0, 90)), ("right", At(1.5f, 0, 0, 90))];
        var walls = sides.Select(s => Wall(s.Id, s.At * spin)).Concat(sides.Select(s => Wall(s.Id + "2", s.At * spin * Matrix4x4.CreateTranslation(0, 4.2f, 0)))).ToArray();
        var storeys = ConstructionCut.Storeys(walls);
        Check(storeys.Count == 2 && MathF.Abs(storeys[1] - 4.2f) < .01f && MathF.Abs(ConstructionCut.TopOf(0, storeys, walls) - 4.2f) < .01f && MathF.Abs(ConstructionCut.TopOf(4.2f, storeys, walls) - 8.2f) < .01f, $"two storeys ({turn})");
        ConstructionCut From(Vector3 eye) => new(default, 40, 0, 4.2f, ConstructionCut.InFront(walls, Vector3.Transform(eye, spin), default, 0, 40));
        string Gone(Vector3 eye) => string.Join(' ', From(eye).Hidden.Select(w => w.Id));
        Check(Gone(new(0, 9, 9)) == "near" && Gone(new(9, 9, 9)) == "near right" && Gone(new(0, 1.7f, 9)) == "", $"the walls in front go ({turn})");
        var cut = From(new(0, 9, 9));
        Check(sides.All(s => Bounded(cut, module, s.At * spin) == (s.Id == "near")) && sides.All(s => Bounded(cut, module, s.At * spin * Matrix4x4.CreateTranslation(0, 4.2f, 0))), $"one storey's walls stay ({turn})");
        // A door and a picture go with their wall; the floor, the sofa against it and another wall's picture stay.
        Check(Bounded(cut, new(new(-.5f, 0, -.12f), new(.5f, 2.6f, .12f)), At(.4f, 0, 1.5f) * spin) && Bounded(cut, new(new(-.4f, -.3f, -.02f), new(.4f, .3f, .02f)), At(0, 1.6f, 1.37f) * spin), $"what is in or on the wall goes with it ({turn})");
        Check(!Bounded(cut, new(new(-.5f, -.2f, -.5f), new(.5f, 0, .5f)), At(0, 0, 1) * spin) && !Bounded(cut, new(new(-1, 0, -.4f), new(1, .9f, .4f)), At(0, 0, .95f) * spin) && !Bounded(cut, new(new(-.4f, -.3f, -.02f), new(.4f, .3f, .02f)), At(0, 1.6f, -1.37f) * spin), $"the floor and the furniture stay ({turn})");
        Check(Bounded(cut, new(new(-1.5f, 0, -1.5f), new(1.5f, .1f, 1.5f)), At(0, 3.9f, 0) * spin) && !Bounded(cut, module, At(60, 4.2f, 0)), $"the ceiling goes, what is far stays ({turn})");
    }
    var over = new ConstructionCut(default, 10, 0, 4, []);
    Check(over.Gone(new(new(0, 9, 0), -Vector3.UnitY)) is { From: 0, To: 5 } && over.Gone(new(new(0, 2, 0), -Vector3.UnitY)) is null && over.Gone(new(new(30, 9, 0), -Vector3.UnitY)) is null, "the part of a ray that is cut away");
    // A roof at 6 m and a floor at 0: the cursor meets the floor; outside the cut, the roof.
    float? Roofed(Ray3 r) => r.Origin.Y > 6 ? r.Origin.Y - 6 : r.Origin.Y > 0 ? r.Origin.Y : null;
    Check(over.Through(new(new(0, 4, 0), -Vector3.UnitY), new(0, 5, 0), r => Roofed(r with { Origin = r.Origin + new Vector3(0, 5, 0) })) is { } low && MathF.Abs(low - 9) < .001f && over.Through(new(new(30, 9, 0), -Vector3.UnitY), default, Roofed) == 3, "the cursor goes through a roof that is cut away");
}

// A wall's collision opens with it (OpeningCollision).
{
    var wall = new AuthoredPlacement(EditorDocument.NewObjectId(), "wall", new(1, "wall.mesh"), new(new(5, 6, 7), new EulerAngles(40, 0, 0).ToQuaternion(), Vector3.One));
    var box = CollisionShape.Box(new(1.5f, .1f, 2), new(-1.5f, .1f, 2));
    var document = new EditorDocument(ProjectData.Create("collision"));
    document.AddBatch([wall], [], [new(AuthoredCollision.NewId(), "wall collision", wall.Transform, [box]) { AttachedTo = wall.Id }], "add");
    AuthoredCollision Now() => document.Project.Changes.Collisions.Values.Single(c => c.AttachedTo == wall.Id);
    bool Solid(Vector3 p) => Now().Shapes.Any(s => { var d = Vector3.Abs(p - s.Position); return d.X < s.Size.X && d.Y < s.Size.Y && d.Z < s.Size.Z; });
    // A door 1 x 2.1 m in the middle of the wall, on the floor.
    CutBoxOp Hole(float x) => new(Coordinates.GameToView(new Vector3(x, .1f, 1.05f)), Quaternion.Identity, new(.5f, 1.05f, .3f));
    var at = wall.Transform with { Position = wall.Transform.Position + Vector3.Transform(new(-1.5f, .1f, 0), wall.Transform.Rotation) };
    var door = document.PlaceInWall(wall.Id, new(EditorDocument.NewObjectId(), "door", new(2, "door.mesh"), at), null, at, Hole(-1.5f), "door").Piece;
    Check(!Solid(new(-1.5f, .1f, 1)) && Solid(new(-.5f, .1f, 1)) && Solid(new(-2.5f, .1f, 1)) && Solid(new(-1.5f, .1f, 3)) && Now().Whole == box, "a door's way through is open in the wall's collision");
    document.Undo(); Check(Now().Shapes.Single() == box && Now().Whole is null, "undo closes it");
    document.Redo(); document.Delete(door);
    Check(Now().Shapes.Single() == box && Now().Whole is null, "deleting the door closes the collision too");
}

// A piece on the cursor (PlaceFit): what it rests on, and that it touches it without entering it.
{
    var sofa = new Bounds3(new(-1, -.4f, 0), new(1, .5f, .9f)); var picture = new Bounds3(new(-.02f, -.5f, -.4f), new(.02f, .5f, .4f)); var lamp = new Bounds3(new(-.2f, -.2f, -.6f), new(.2f, .2f, 0));
    (Vector3 Min, Vector3 Max) Box(Bounds3 b, PlacementTransform t)
    {
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int i = 0; i < 8; i++) { var c = t.Position + Vector3.Transform(new((i & 1) == 0 ? b.Min.X : b.Max.X, (i & 2) == 0 ? b.Min.Y : b.Max.Y, (i & 4) == 0 ? b.Min.Z : b.Max.Z), t.Rotation); min = Vector3.Min(min, c); max = Vector3.Max(max, c); }
        return (min, max);
    }
    bool Near(float a, float b) => MathF.Abs(a - b) < .002f;
    Check(PlaceFit.On(Vector3.UnitZ, sofa.Size) == PlaceSurface.Floor && PlaceFit.On(Vector3.UnitX, sofa.Size) == PlaceSurface.AgainstWall
        && PlaceFit.On(Vector3.UnitX, picture.Size) == PlaceSurface.OnWall && PlaceFit.On(-Vector3.UnitZ, lamp.Size) == PlaceSurface.Ceiling, "what a piece rests on");
    var point = new Vector3(10, 20, 5);
    Check(Near(Box(lamp, PlaceFit.Rest(lamp, point, Vector3.UnitZ, 45, 0)).Min.Z, 5) && Near(Box(lamp, PlaceFit.Rest(lamp, point, -Vector3.UnitZ, 0, 0)).Max.Z, 5), "on the floor by its underside, under the ceiling by its top");
    foreach (float turn in new[] { 0f, 45, 90, 200 })
    {
        var (min, _) = Box(sofa, PlaceFit.Rest(sofa, point, Vector3.UnitX, turn, 0, floor: 4));
        Check(Near(min.X, 10) && Near(min.Z, 4), $"against the wall, on the floor, turned {turn}");
    }
    var (low, high) = Box(picture, PlaceFit.Rest(picture, point, Vector3.UnitY, 0, 0, floor: 3));
    Check(Near(low.Y, 20) && Near(high.Y, 20.04f) && Near((low.X + high.X) / 2, 10) && Near((low.Z + high.Z) / 2, 5), "a picture flat on the wall, its middle at the cursor");
    Check(Near(Box(sofa, PlaceFit.Rest(sofa, point, Vector3.UnitX, 0, .25f, floor: -9)).Min.Z, 5.25f), "a floor storeys below is not its floor; raised by hand");
    Check(PlaceFit.Rest(sofa, new(10.3f, 20.2f, 5), Vector3.UnitZ, 0, 0, step: .5f).Position is { X: 10.5f, Y: 20 }, "by steps of the grid");
    var corner = new Bounds3(new(-2, 0, 0), new(0, 1, 1)); var (a, b) = Box(corner, PlaceFit.Rest(corner, point, Vector3.UnitZ, 30, 0, centred: true));
    Check(Near((a.X + b.X) / 2, 10) && Near((a.Y + b.Y) / 2, 20), "furniture turns about its middle, wherever its origin is");
}

// Windows and doors placed with the cursor (WallFit): what they are, the wall under the ray, where they stand.
{
    Check(WallFit.KindOf(@"base\doors\window_frame_w100_a.mesh") == WallPieceKind.Window && WallFit.KindOf(@"base\x\door_frame_single_a.mesh") == WallPieceKind.Door
        && WallFit.KindOf(@"base\doors\doorbell_a.mesh") is null && WallFit.KindOf(@"base\windows\chair_a.mesh") is null && WallFit.KindOf(@"base\outdoor_lamp.mesh") is null, "windows and doors by their file name");
    // A wall 4 m long, 3 m high and 0.2 m thick in mesh space (Y up), turned and far from the origin.
    var wall = new EditableMesh { Parts = [new EditablePart()] };
    var part = wall.Parts[0]; Vector3 half = new(2, 1.5f, .1f);
    for (int i = 0; i < 8; i++) part.Positions.Add(new((i & 1) == 0 ? -half.X : half.X, (i & 2) == 0 ? -half.Y : half.Y, (i & 4) == 0 ? -half.Z : half.Z));
    foreach (int i in new[] { 0, 1, 3, 0, 3, 2, 4, 7, 5, 4, 6, 7, 0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3 }) part.Indices.Add(i);
    foreach (float turn in new[] { 0f, .7f, 2.4f, -1.9f })
    {
        var at = new PlacementTransform(new(-2210.5f, 1840.25f, 12), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn), Vector3.One);
        var outward = Vector3.Transform(Vector3.UnitY, at.Rotation);
        var eye = at.Position + outward * 5;
        var hit = WallFit.Hit(wall, at.ViewMatrix, new(Coordinates.GameToView(eye), Coordinates.GameToView(-outward)));
        Check(hit is { } h && MathF.Abs(h.Distance - 4.9f) < .01f && Vector3.Dot(h.Normal, outward) > .999f, $"the wall's face under the ray, facing the viewer ({turn})");
        var face = at.Position + outward * .1f;
        Check(MathF.Abs(WallFit.Thickness(wall, at.ViewMatrix, face, outward) - .2f) < .01f, $"the wall's thickness ({turn})");
        var along = Vector3.Cross(Vector3.UnitZ, outward); var (from, to) = WallFit.Extent(wall, at.ViewMatrix, along);
        Check(MathF.Abs(to - from - 4) < .01f && MathF.Abs(WallFit.Within(to, 1, from, to) - (to - .5f)) < .001f && MathF.Abs(WallFit.Within(to, 9, from, to) - (from + to) / 2) < .001f, $"a piece stays whole within the wall ({turn})");
        // Pieces thin along Y and along X, their origin away from their middle.
        foreach (var box in new[] { new Bounds3(new(0, -.05f, 0), new(1, .05f, 1.4f)), new Bounds3(new(-.05f, 0, .2f), new(.05f, 1, 1.6f)) })
        {
            var stands = WallFit.Stand(box, Vector3.One, at.Position, 10.9f, outward);
            var turned = WallFit.Stand(box, Vector3.One, at.Position, 10.9f, outward, flip: true);
            Vector3 Middle(PlacementTransform t) => t.Position + Vector3.Transform(box.Center, t.Rotation);
            var thin = box.Size.Y < box.Size.X ? Vector3.UnitY : Vector3.UnitX;
            var wanted = new Vector3(at.Position.X, at.Position.Y, 10.9f + box.Size.Z / 2);
            Check(Vector3.Distance(Middle(stands), wanted) < .002f && Vector3.Distance(Middle(turned), wanted) < .002f
                && Vector3.Dot(Vector3.Transform(thin, stands.Rotation), outward) > .999f && Vector3.Dot(Vector3.Transform(thin, turned.Rotation), outward) < -.999f, $"a piece stands in the wall, facing out, or in when turned round ({turn}, {(thin.X > 0 ? "X" : "Y")})");
        }
    }

    // A working door drawn open, its keypad on the wall: the frame gives the opening.
    Check(WallFit.OpeningParts([(@"d\door_leaf.mesh", new(1.4f, .1f, 2.5f)), (@"d\door_frame_a.mesh", new(1.6f, .3f, 2.6f)), (@"d\keypad.mesh", new(.2f, .1f, .4f)), (@"d\keypad_frame.mesh", new(.2f, .1f, .4f))]).SequenceEqual([1])
        && WallFit.OpeningParts([(@"d\leaf_l.mesh", new(1, .1f, 2.5f)), (@"d\leaf_r.mesh", new(1, .1f, 2.5f)), (@"d\keypad.mesh", new(.2f, .1f, .4f))]).SequenceEqual([0, 1]), "a working door opens the wall to its frame");
    Check(WallFit.OpeningParts([(@"d\door_frame_single_a.mesh", new(1.66f, .03f, 2.63f)), (@"d\door_sliding_casing_single_a.mesh", new(1.5f, .4f, 2.55f)), (@"d\door_sliding_c.mesh", new(1.41f, .1f, 2.47f))]).SequenceEqual([1]), "to its casing when it has one: the frame covers the edge");

    // A window with its collision, or a working door, and the opening: one undo step.
    var doc2 = new EditorDocument(ProjectData.Create("Building"));
    var stand = PlacementTransform.Identity;
    doc2.AddBatch([new("a:w", "w", new(7, @"base\7.mesh"), stand)], [], [], "Wall");
    var hole = new CutBoxOp(Vector3.Zero, Quaternion.Identity, new(.5f, .5f, .3f));
    var solid = new AuthoredCollision(AuthoredCollision.NewId(), "c", stand, [CollisionShape.Box(new(.5f), Vector3.Zero)]);
    doc2.PlaceInWall("a:w", new("a:p", "p", new(9, @"base\9.mesh"), stand), null, stand, hole, "Place window", collision: solid);
    Check(doc2.WallOf("a:p") == "a:w" && doc2.Project.Changes.Collisions.Values.Single().AttachedTo == "a:p", "a window comes with its collision");
    doc2.Undo();
    Check(doc2.WallOf("a:p") is null && doc2.Project.Changes.Collisions.IsEmpty && doc2.Project.Changes.Added.Count == 1, "one undo takes all of it back");
    var door = new AuthoredElement(AuthoredElement.NewId(), "door", ElementProperties.Preset(ElementKind.Door) with { Resource = @"base\door.ent", Door = new DoorSettings() }, stand);
    var made = doc2.PlaceInWall("a:w", null, null, stand, hole, "Place door", element: door);
    Check(doc2.WallOf(made.Piece) == "a:w" && doc2.Project.Changes.Elements.ContainsKey(made.Piece), "a working door opens the wall");
    doc2.Undo();
    Check(doc2.Project.Changes.Elements.IsEmpty && doc2.WallOf(made.Piece) is null, "and one undo takes it back");
}

sealed class RecordingStudio : IStudio
{
    public string? Operation;
    public JsonObject? Input;
    public Task<JsonObject> CallAsync(string op, JsonObject? args, TimeSpan timeout, CancellationToken cancellation)
    {
        Operation = op;
        Input = args;
        return Task.FromResult(new JsonObject { ["ok"] = true });
    }
}
