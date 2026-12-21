// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using System.Text.Json;
using NCWE.Core;
using NCWE.Studio.Session;

namespace NCWE.Studio;

// api.place_in_wall: puts a window or a door in a wall and opens the wall to its size, in one call.
// It measures the piece's box, finds the wall's horizontal normal at the point, reads the ground in
// front of the wall, cuts the opening with api.meshedit.cut_opening and then places (or moves) the
// piece, facing out of the wall. No link is kept between the piece and the opening.
internal sealed partial class Automation
{
    private async Task<object> PlaceInWall(StudioSession s, Viewport.ViewportController v, JsonElement c)
    {
        var index = s.Index ?? throw new InvalidOperationException("Open the game first.");
        string wallId = Str(c, "wall") ?? throw new ArgumentException("wall: the id of the wall mesh to open");
        var point = OptV3(c, "point") ?? throw new ArgumentException("point: [x, y, z], a point of the wall (game space; z only picks the face)");
        string kind = (Str(c, "kind") ?? "window").ToLowerInvariant();
        if (kind is not ("window" or "door")) throw new ArgumentException("kind: window or door");
        bool door = kind == "door";
        if (s.Document.TryGetObject(wallId) is not { Mesh: not null }) throw new ArgumentException($"wall: no mesh object {wallId}.");

        // The piece: an object already placed (it is moved) or an asset (it is placed).
        string? existingId = Str(c, "id");
        ScenePlacement? existing = existingId is null ? null : s.Document.TryGetObject(existingId) ?? throw new ArgumentException($"id: no object {existingId}.");
        string assetPath; string appearance; Vector3 scale = Vector3.One; string name;
        if (existing is not null)
        {
            if (existing.Mesh is null) throw new ArgumentException("id: the piece must be a mesh object.");
            assetPath = existing.Mesh.Path; appearance = existing.Mesh.Appearance; scale = existing.Transform.Scale; name = existing.Name;
        }
        else
        {
            string asset = (Str(c, "asset") ?? throw new ArgumentException("asset (a .mesh path) or id (a placed object)")).Replace('/', '\\');
            var resource = index.Find(WolvenKit.Common.FNV1A.FNV1A64HashAlgorithm.HashString(asset)) ?? throw new FileNotFoundException("Not in the game archives: " + asset + " (search_assets gives valid paths).");
            assetPath = resource.Path; appearance = Str(c, "appearance") ?? "default"; name = Str(c, "name") ?? Path.GetFileNameWithoutExtension(resource.Path);
            if (Scale(c) is { } given) scale = given;
        }
        var facts = await s.AssetFactsAsync(assetPath, appearance == "default" ? "" : appearance);
        var size = (facts.Max - facts.Min) * Vector3.Abs(scale);
        var localCenter = (facts.Min + facts.Max) / 2 * scale;
        if (size.Z <= 0 || Math.Max(size.X, size.Y) <= 0) throw new InvalidOperationException("The piece has no measurable box.");
        // A window or a door is a thin slab: the thin horizontal axis crosses the wall, the other is its width.
        bool thinIsY = size.Y <= size.X;
        float width = thinIsY ? size.X : size.Y, thickness = thinIsY ? size.Y : size.X, height = size.Z;
        float gap = OptFloat(c, "gap") ?? .03f;
        float sill = door ? 0 : OptFloat(c, "sill") ?? .9f;
        float depth = OptFloat(c, "depth") ?? s.CutDepth;

        // The wall's outward normal at the point: given, or the nearest near-vertical face's, towards the camera.
        Vector3 normal;
        if (OptV3(c, "normal") is { } givenNormal) normal = givenNormal;
        else
        {
            var faces = await MeshEdit(s, v, "api.meshedit.faces", JsonSerializer.SerializeToElement(new { id = wallId, select = new { by = "box", center = new[] { point.X, point.Y, point.Z }, size = .5f }, limit = 40 }));
            normal = default; float nearest = float.PositiveInfinity;
            foreach (var f in JsonSerializer.SerializeToElement(faces).GetProperty("faces").EnumerateArray())
            {
                var n = V3(f.GetProperty("normal")); var at = V3(f.GetProperty("center"));
                if (MathF.Abs(n.Z) > .35f) continue;
                float d = Vector3.DistanceSquared(at, point);
                if (d < nearest) { nearest = d; normal = n; }
            }
            if (nearest == float.PositiveInfinity) throw new InvalidOperationException("No upright wall face near the point: move the camera there, check the point, or pass normal.");
            if (Vector3.Dot(normal, Coordinates.ViewToGame(s.Camera.Eye) - point) < 0) normal = -normal;
        }
        normal = new Vector3(normal.X, normal.Y, 0);
        if (normal.LengthSquared() < 1e-6f) throw new ArgumentException("normal: the wall must be upright (a horizontal normal).");
        normal = Vector3.Normalize(normal);

        // The ground in front of the wall (never the lowest point of the facade).
        float ground; string groundFrom;
        if (OptFloat(c, "ground_z") is { } fixedGround) { ground = fixedGround; groundFrom = "given"; }
        else
        {
            var hit = s.GroundBelow(point + normal * (thickness / 2 + .6f), 1.5f, 40, new HashSet<string>(StringComparer.Ordinal) { wallId })
                ?? throw new InvalidOperationException("No loaded ground in front of the wall: move the camera there, or pass ground_z.");
            ground = hit.Z; groundFrom = "ground_height";
        }

        // The opening: the piece's width and height plus the gap; a door's opening starts on the ground.
        float cutWidth = width + 2 * gap, cutHeight = height + (door ? gap : 2 * gap);
        float bottom = ground + sill;
        var cutCenter = new Vector3(point.X, point.Y, door ? ground + cutHeight / 2 : bottom + height / 2);
        if (s.MeshEditId is not null && s.MeshEditId != wallId) s.EndMeshEditing();
        var cut = await MeshEdit(s, v, "api.meshedit.cut_opening", JsonSerializer.SerializeToElement(new
        {
            id = wallId, center = new[] { cutCenter.X, cutCenter.Y, cutCenter.Z }, width = cutWidth, height = cutHeight, depth,
            normal = new[] { normal.X, normal.Y, 0f }
        }));
        var cutJson = JsonSerializer.SerializeToElement(cut);
        if (cutJson.TryGetProperty("ok", out var ok) && !ok.GetBoolean()) return cut;
        s.EndMeshEditing();

        // The piece faces out of the wall: its thin axis along the normal (yaw checked against the engine's convention).
        float heading = MathF.Atan2(normal.Y, normal.X) * 180 / MathF.PI;
        Vector3 thin = thinIsY ? Vector3.UnitY : Vector3.UnitX;
        float yaw = (thinIsY ? heading - 90 : heading) + (OptFloat(c, "yaw_offset") ?? 0);
        if (c.TryGetProperty("flip", out var flip) && flip.ValueKind == JsonValueKind.True) yaw += 180;
        var rotation = new EulerAngles(yaw, 0, 0).ToQuaternion();
        if (MathF.Abs(Vector3.Dot(Vector3.Transform(thin, rotation), normal)) < .9f && OptFloat(c, "yaw_offset") is null)
        {
            // The engine's yaw runs the other way round: mirror it.
            yaw = -yaw; rotation = new EulerAngles(yaw, 0, 0).ToQuaternion();
        }
        // The box's centre goes to the wall point (plane), the door's base on the ground or the window's sill.
        var turnedCenter = Vector3.Transform(localCenter, rotation);
        var boxCentre = new Vector3(point.X, point.Y, bottom + height / 2);
        var position = boxCentre - turnedCenter;
        var transform = new PlacementTransform(position, rotation, scale);
        string id;
        if (existing is not null)
        {
            if (!s.TransformBatch(new Dictionary<string, PlacementTransform> { [existing.Id] = transform })) throw new InvalidOperationException(s.Error);
            id = existing.Id;
        }
        else
        {
            var placement = new AuthoredPlacement(EditorDocument.NewObjectId(), name, new MeshReference(index.Find(WolvenKit.Common.FNV1A.FNV1A64HashAlgorithm.HashString(assetPath))!.Hash, assetPath, appearance), transform);
            var created = s.AddBatch([placement], [], [], door ? "Place door" : "Place window", true) ?? throw new InvalidOperationException(s.Error);
            id = placement.Id;
        }
        return new
        {
            ok = true, kind, id, wall = wallId, normal = A(normal), ground = R(ground), ground_from = groundFrom, sill = R(sill),
            piece = new { size = A(size), width = R(width), thickness = R(thickness), height = R(height), position = A(position), yaw = R(yaw) },
            opening = new { center = A(cutCenter), width = R(cutWidth), height = R(cutHeight), depth = R(depth), bottom = R(cutCenter.Z - cutHeight / 2) },
            faces = cutJson.TryGetProperty("faces", out var f2) ? f2 : (JsonElement?)null,
            note = "Two undo steps (opening, then piece); no link is kept: moving the piece does not move the opening."
        };
    }
}
