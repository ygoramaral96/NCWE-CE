// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

// The construction view: one storey seen from above, without its ceiling, what is over it and the
// walls between the eye and the place looked at. A way of looking only: nothing of it is saved or
// exported. View axes (Y up, metres). StudioSession.Construction makes it; the renderer leaves out
// what it hides and cuts the rest at Top; rays from the cursor go through what is gone.
public sealed class ConstructionCut(Vector3 focus, float radius, float level, float top, IReadOnlyList<ConstructionCut.Wall> hidden)
{
    // An upright panel as tall as a storey: a wall, whichever way it is turned.
    public readonly record struct Wall(string Id, Vector3 Center, Vector3 Normal, Vector3 Along, float HalfLength, float HalfThickness, float Low, float High);

    public Vector3 Focus { get; } = focus;
    public float Radius { get; } = radius;
    public float Level { get; } = level;
    public float Top { get; } = top;
    public IReadOnlyList<Wall> Hidden { get; } = hidden;

    // Under this a panel is furniture; over this it is thicker than a wall.
    private const float LeastHeight = 2.3f, MostThickness = .8f, LeastLength = .5f;

    public static Wall? AsWall(string id, Bounds3 local, Matrix4x4 model)
    {
        var half = local.Size / 2;
        var x = Vector3.TransformNormal(Vector3.UnitX, model) * half.X; var y = Vector3.TransformNormal(Vector3.UnitY, model) * half.Y; var z = Vector3.TransformNormal(Vector3.UnitZ, model) * half.Z;
        // Which of its axes stands: a mesh laid on its side is still a wall once raised.
        static bool Stands(Vector3 v) => v.Length() is > 1e-4f and var l && MathF.Abs(v.Y) / l > .985f;
        var (up, a, b) = Stands(y) ? (y, x, z) : Stands(x) ? (x, y, z) : Stands(z) ? (z, x, y) : default;
        if (up == default) return null;
        if (a.Length() < b.Length()) (a, b) = (b, a);
        float length = a.Length(), thickness = b.Length(), height = MathF.Abs(up.Y);
        if (height * 2 < LeastHeight || thickness * 2 > MostThickness || length * 2 < LeastLength || length < thickness * 1.2f) return null;
        var along = Vector3.Normalize(new Vector3(a.X, 0, a.Z)); var center = Vector3.Transform(local.Center, model);
        return new(id, center, new(-along.Z, 0, along.X), along, length, thickness, center.Y - height, center.Y + height);
    }

    // The floor heights walls stand on, from the lowest: walls within a step of each other are one
    // storey, at the height most of them (by length) stand on.
    public static IReadOnlyList<float> Storeys(IEnumerable<Wall> walls, float step = 1.8f)
    {
        var levels = new List<float>(); var group = new List<Wall>();
        void Close()
        {
            if (group.Count == 0) return;
            levels.Add(group.GroupBy(w => MathF.Round(w.Low * 10)).OrderByDescending(g => g.Sum(w => w.HalfLength)).First().Average(w => w.Low));
            group.Clear();
        }
        foreach (var wall in walls.OrderBy(w => w.Low))
        {
            if (group.Count > 0 && wall.Low - group[0].Low > step) Close();
            group.Add(wall);
        }
        Close();
        return levels;
    }

    // Where a storey ends: at the next one, or at the height its own walls reach.
    public static float TopOf(float level, IReadOnlyList<float> storeys, IEnumerable<Wall> walls)
    {
        float next = storeys.Where(s => s > level + 1.8f).DefaultIfEmpty(float.PositiveInfinity).Min();
        if (next - level <= 8) return next;
        var tops = walls.Where(w => MathF.Abs(w.Low - level) < .5f).Select(w => w.High - level).Order().ToArray();
        return level + (tops.Length == 0 ? 4 : Math.Clamp(tops[tops.Length / 2], 2.2f, 8));
    }

    // The walls of the storey between the eye and the focus: each one whose plane parts the two.
    // Seen from under the height of a person standing on the storey, none: the eye is among them.
    public static IReadOnlyList<Wall> InFront(IEnumerable<Wall> walls, Vector3 eye, Vector3 focus, float level, float radius)
    {
        if (eye.Y < level + 2.2f) return [];
        var front = new List<Wall>();
        foreach (var wall in walls)
        {
            if (wall.Low > level + 1 || wall.High < level + 1.5f || Flat(wall.Center - focus) > radius) continue;
            float ours = Vector3.Dot(focus - wall.Center, wall.Normal), its = Vector3.Dot(eye - wall.Center, wall.Normal);
            if (MathF.Abs(ours) > .3f && ours * its < 0) front.Add(wall);
        }
        return front;
    }

    // The hidden walls by the cells of the floor plan they reach: asked for every instance of a frame.
    private const float Cell = 4;
    private readonly Dictionary<(int X, int Z), List<Wall>> _near = Cells(hidden);

    private static Dictionary<(int X, int Z), List<Wall>> Cells(IReadOnlyList<Wall> walls)
    {
        var cells = new Dictionary<(int X, int Z), List<Wall>>();
        foreach (var wall in walls)
        {
            float x = MathF.Abs(wall.Along.X) * wall.HalfLength + MathF.Abs(wall.Normal.X) * wall.HalfThickness + .5f, z = MathF.Abs(wall.Along.Z) * wall.HalfLength + MathF.Abs(wall.Normal.Z) * wall.HalfThickness + .5f;
            for (int i = CellOf(wall.Center.X - x); i <= CellOf(wall.Center.X + x); i++)
            for (int j = CellOf(wall.Center.Z - z); j <= CellOf(wall.Center.Z + z); j++)
                if (cells.TryGetValue((i, j), out var list)) list.Add(wall); else cells[(i, j)] = [wall];
        }
        return cells;
    }
    private static int CellOf(float at) => (int)MathF.Floor(at / Cell);

    private static float Flat(Vector3 v) => MathF.Sqrt(v.X * v.X + v.Z * v.Z);

    // Whether a thing is left out whole: over the storey, its ceiling, a hidden wall or what hangs in or on one.
    public bool Hides(in InstanceBounds box)
    {
        float dx = box.Center.X - Focus.X, dz = box.Center.Z - Focus.Z;
        if (dx * dx + dz * dz > Radius * Radius) return false;
        float low = box.Center.Y - box.Extents.Y;
        if (low >= Top - .6f) return true;
        if (low >= Level + 2 && box.Extents.Y < .35f && MathF.Max(box.Extents.X, box.Extents.Z) > .4f) return true;
        if (!_near.TryGetValue((CellOf(box.Center.X), CellOf(box.Center.Z)), out var near)) return false;
        foreach (var wall in near)
        {
            var from = box.Center - wall.Center;
            if (from.Y > wall.High - wall.Center.Y || from.Y < wall.Low - wall.Center.Y) continue;
            if (MathF.Abs(Vector3.Dot(from, wall.Normal)) > wall.HalfThickness + .3f || MathF.Abs(Vector3.Dot(from, wall.Along)) > wall.HalfLength + .05f) continue;
            // Its reach across the wall: a floor or a table that only touches it stays. The box of a
            // turned thing is larger than the thing: measured against a wall's own box turned the same.
            float across = MathF.Abs(wall.Normal.X) * box.Extents.X + MathF.Abs(wall.Normal.Z) * box.Extents.Z;
            float along = MathF.Abs(wall.Along.X) * box.Extents.X + MathF.Abs(wall.Along.Z) * box.Extents.Z;
            float skew = 2 * MathF.Abs(wall.Normal.X * wall.Normal.Z);
            if (across - skew * along <= MathF.Max(.3f, wall.HalfThickness + .1f) && box.Extents.Y > .1f) return true;
        }
        return false;
    }

    // The part of a ray that runs where everything is cut away, if any: over Top, around the focus.
    public (float From, float To)? Gone(Ray3 ray)
    {
        float from = 0, to = float.PositiveInfinity;
        if (MathF.Abs(ray.Direction.Y) < 1e-6f) { if (ray.Origin.Y <= Top) return null; }
        else
        {
            float at = (Top - ray.Origin.Y) / ray.Direction.Y;
            if (ray.Direction.Y < 0) to = at; else from = MathF.Max(0, at);
        }
        var o = new Vector2(ray.Origin.X - Focus.X, ray.Origin.Z - Focus.Z); var d = new Vector2(ray.Direction.X, ray.Direction.Z);
        float a = d.LengthSquared(), b = Vector2.Dot(o, d), c = o.LengthSquared() - Radius * Radius;
        if (a < 1e-12f) { if (c > 0) return null; }
        else
        {
            float root = b * b - a * c;
            if (root <= 0) return null;
            root = MathF.Sqrt(root); from = MathF.Max(from, (-b - root) / a); to = MathF.Min(to, (-b + root) / a);
        }
        return to > from ? (from, to) : null;
    }

    // The first hit that is not cut away; `hit` answers the nearest along a ray. offset: the ray's
    // origin is relative to it.
    public float? Through(Ray3 ray, Vector3 offset, Func<Ray3, float?> hit)
    {
        var first = hit(ray);
        if (first is not { } distance || Gone(new(ray.Origin + offset, ray.Direction)) is not { } gone || distance <= gone.From || distance >= gone.To) return first;
        if (float.IsPositiveInfinity(gone.To)) return null;
        return hit(new(ray.Origin + ray.Direction * gone.To, ray.Direction)) is { } later ? gone.To + later : null;
    }
}
