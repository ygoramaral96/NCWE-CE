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
