// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.MeshEditing;

public enum WallPieceKind { Window, Door }

// How a window or a door stands in a wall: what a mesh is by its name, the wall's face under a ray,
// the wall's thickness there, and the piece's place, facing out of the wall. Pure geometry, shared
// by the Place tool (StudioSession.Building) and place_in_wall.
public static class WallFit
{
    // The space left around a piece, and how high a window stands by default (metres). Under zero: the
    // cut ends inside the frame, so that no light shows between the two.
    public const float Gap = -.002f, WindowSill = .9f;

    private static readonly string[] NotDoors = ["doorbell", "door_bell", "doorknob", "door_knob", "doorhandle", "door_handle", "doormat", "door_mat", "doorstop", "door_stop", "indoor", "outdoor"];
    private static readonly string[] NotWindows = ["windowsill", "window_sill", "window_light", "window_blind", "window_curtain", "window_ac"];

    // What a resource is by its file name (the game's names are English), or null.
    public static WallPieceKind? KindOf(string path)
    {
        string name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..].ToLowerInvariant();
        if (name.Contains("window") && !NotWindows.Any(name.Contains)) return WallPieceKind.Window;
        return name.Contains("door") && !NotDoors.Any(name.Contains) ? WallPieceKind.Door : null;
    }

    // Which meshes of a working door its opening is measured by. Its template draws the leaf where the
    // game keeps it (often open: it slides into the wall) and keypads on the wall. The casing lines the
    // way through, so it is the opening, and the thin frame on each face hides the cut's edge; without a
    // casing the frame counts, without either the tall parts. sizes: width, depth and height in metres.
    public static IReadOnlyList<int> OpeningParts(IReadOnlyList<(string Path, Vector3 Size)> parts)
    {
        var all = Enumerable.Range(0, parts.Count).ToArray();
        foreach (string name in new[] { "casing", "frame" })
        {
            var named = all.Where(i => parts[i].Path[(parts[i].Path.LastIndexOfAny(['\\', '/']) + 1)..].Contains(name, StringComparison.OrdinalIgnoreCase)
                && parts[i].Size.Z >= 1.5f && MathF.Max(parts[i].Size.X, parts[i].Size.Y) >= .5f).ToArray();
            if (named.Length > 0) return named;
        }
        float tallest = all.Length == 0 ? 0 : all.Max(i => parts[i].Size.Z);
        return [.. all.Where(i => parts[i].Size.Z >= tallest * .6f)];
    }

    // Where a wall's box lies as seen from an opening (its width, height and depth axes, metres, from
    // its middle). The opening is in the mesh space of a piece standing at `at`.
    public static (Vector3 Min, Vector3 Max) Span(Bounds3 wall, PlacementTransform wallAt, CutBoxOp opening, PlacementTransform at)
    {
        var frame = (at with { Position = Vector3.Zero }).ViewMatrix;
        Vector3 Axis(Vector3 unit) => Vector3.Normalize(Vector3.TransformNormal(Vector3.Transform(unit, opening.Rotation), frame));
        var u = Axis(Vector3.UnitX); var v = Axis(Vector3.UnitY); var n = Axis(Vector3.UnitZ);
        var model = (wallAt with { Position = wallAt.Position - at.Position }).ViewMatrix; var centre = Vector3.Transform(opening.Center, frame);
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        for (int i = 0; i < 8; i++)
        {
            var corner = Vector3.Transform(new((i & 1) == 0 ? wall.Min.X : wall.Max.X, (i & 2) == 0 ? wall.Min.Y : wall.Max.Y, (i & 4) == 0 ? wall.Min.Z : wall.Max.Z), model) - centre;
            var seen = new Vector3(Vector3.Dot(corner, u), Vector3.Dot(corner, v), Vector3.Dot(corner, n));
            min = Vector3.Min(min, seen); max = Vector3.Max(max, seen);
        }
        return (min, max);
    }

    // Half an opening's width and height in the world (metres).
    public static Vector2 HalfOf(CutBoxOp opening, PlacementTransform at)
    {
        float Length(Vector3 half) => Vector3.TransformNormal(Vector3.Transform(half, opening.Rotation), at.ViewMatrix).Length();
        return new(Length(new(opening.HalfSize.X, 0, 0)), Length(new(0, opening.HalfSize.Y, 0)));
    }

    // Whether an opening takes something off a wall, and how much of its width.
    public static float Taken((Vector3 Min, Vector3 Max) wall, Vector2 half)
    {
        float width = MathF.Min(wall.Max.X, half.X) - MathF.Max(wall.Min.X, -half.X), height = MathF.Min(wall.Max.Y, half.Y) - MathF.Max(wall.Min.Y, -half.Y);
        return width > .01f && height > .01f ? width : 0;
    }

    // Two modules of one wall: they stand in the same plane (not back to back, nor round a corner).
    public static bool SameRow((Vector3 Min, Vector3 Max) a, (Vector3 Min, Vector3 Max) b)
    {
        float deep = a.Max.Z - a.Min.Z, other = b.Max.Z - b.Min.Z;
        if (MathF.Max(deep, other) > MathF.Min(deep, other) * 1.5f + .1f) return false;
        return MathF.Abs(a.Max.Z + a.Min.Z - b.Max.Z - b.Min.Z) < .06f || MathF.Min(a.Max.Z, b.Max.Z) - MathF.Max(a.Min.Z, b.Min.Z) >= .7f * MathF.Min(deep, other);
    }

    // The nearest triangle a ray (view axes, world space) meets, whichever way it faces: the
    // distance and the face's normal in game axes, on the ray's side.
    public static (float Distance, Vector3 Normal)? Hit(EditableMesh mesh, Matrix4x4 model, Ray3 ray, float maximum = float.PositiveInfinity)
    {
        float nearest = maximum; Vector3? across = null;
        Crossings(mesh, model, ray, (distance, normal) => { if (distance <= nearest) { nearest = distance; across = normal; } });
        if (across is not { } n) return null;
        // From the edges in the world: a stretched wall turns its normals otherwise.
        n = Vector3.Normalize(n);
        return (nearest, Coordinates.ViewToGame(Vector3.Dot(n, ray.Direction) > 0 ? -n : n));
    }

    // How deep the wall is behind a point of its face (its last face within reach), 0 for a single sheet.
    public static float Thickness(EditableMesh mesh, Matrix4x4 model, Vector3 point, Vector3 normal, float reach = .8f)
    {
        const float before = .01f;
        var into = Coordinates.GameToView(-normal);
        float deepest = 0;
        Crossings(mesh, model, new(Coordinates.GameToView(point) - into * before, into), (distance, _) => { if (distance - before <= reach) deepest = MathF.Max(deepest, distance - before); });
        return deepest;
    }

    // How far the wall runs each way along a horizontal direction (game axes), measured from the origin of the axes.
    public static (float From, float To) Extent(EditableMesh mesh, Matrix4x4 model, Vector3 along)
    {
        var axis = Coordinates.GameToView(along);
        float from = float.PositiveInfinity, to = float.NegativeInfinity;
        foreach (var part in mesh.Parts)
            foreach (int v in part.Indices)
            {
                float d = Vector3.Dot(Vector3.Transform(part.Positions[v], model), axis);
                from = MathF.Min(from, d); to = MathF.Max(to, d);
            }
        return (from, to);
    }

    // The place that keeps a width inside a run; its middle when the run is too short for it.
    public static float Within(float place, float width, float from, float to) =>
        to - from <= width ? (from + to) / 2 : Math.Clamp(place, from + width / 2, to - width / 2);

    // Where a piece stands: its box (its own game axes, unscaled) centred on a point of the plan, its
    // underside at a height, its thin horizontal side along the wall's normal. The other side faces
    // out when flipped. yawOffset: degrees added.
    public static PlacementTransform Stand(Bounds3 box, Vector3 scale, Vector3 at, float bottom, Vector3 normal, bool flip = false, float yawOffset = 0)
    {
        var size = box.Size * Vector3.Abs(scale);
        bool thinIsY = size.Y <= size.X;
        float heading = MathF.Atan2(normal.Y, normal.X) * 180 / MathF.PI, yaw = thinIsY ? heading - 90 : heading;
        var rotation = new EulerAngles(yaw + (flip ? 180 : 0) + yawOffset, 0, 0).ToQuaternion();
        var centre = new Vector3(at.X, at.Y, bottom + size.Z / 2);
        return new(centre - Vector3.Transform(box.Center * scale, rotation), rotation, scale);
    }

    // Every triangle a ray crosses: the distance and the unnormalised normal, in the ray's axes.
    private static void Crossings(EditableMesh mesh, Matrix4x4 model, Ray3 ray, Action<float, Vector3> found)
    {
        if (!Matrix4x4.Invert(model, out var inverse)) return;
        var origin = Vector3.Transform(ray.Origin, inverse); var direction = Vector3.TransformNormal(ray.Direction, inverse);
        foreach (var part in mesh.Parts)
            for (int f = 0; f < part.TriangleCount; f++)
            {
                var (ia, ib, ic) = part.Triangle(f);
                var a = part.Positions[ia]; var e1 = part.Positions[ib] - a; var e2 = part.Positions[ic] - a;
                var p = Vector3.Cross(direction, e2); float determinant = Vector3.Dot(e1, p);
                if (MathF.Abs(determinant) < 1e-9f) continue;
                var t = origin - a; float u = Vector3.Dot(t, p) / determinant;
                if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(t, e1); float v = Vector3.Dot(direction, q) / determinant;
                if (v < 0 || u + v > 1) continue;
                float distance = Vector3.Dot(e2, q) / determinant;
                if (distance < 0) continue;
                var normal = Vector3.Cross(Vector3.TransformNormal(e1, model), Vector3.TransformNormal(e2, model));
                if (normal.LengthSquared() > 1e-14f) found(distance, normal);
            }
    }
}
