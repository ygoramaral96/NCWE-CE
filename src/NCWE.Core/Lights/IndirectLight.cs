// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;
using NCWE.Core.MeshEditing;

namespace NCWE.Core.Lights;

// A volume of baked indirect light (worldGIShapeNode): a closed shape, in the element's own axes, inside which the
// game lights surfaces with the bounced light it has stored for the place. Where one ends in the middle of a room a
// straight line parts light from dark. Half of the game's own are no boxes (up to hundreds of points, hollows
// included), so the shape is kept as it is. The defaults are the values an added one was seen to work with in game.
public sealed record IndirectLightSettings
{
    public ImmutableArray<Vector3> Points { get; init; } = Box.Points;
    // Three to a triangle, as the game stores them.
    public ImmutableArray<int> Triangles { get; init; } = Box.Triangles;
    public string Group { get; init; } = Groups[0];
    // Where volumes overlap.
    public uint Priority { get; init; } = 100;
    public bool Interior { get; init; } = true;
    public bool Runtime { get; init; } = true;

    public const int MaxPoints = 4096, MaxTriangles = 21845;
    public const float MaxSize = 4000;
    public static ImmutableArray<string> Groups => ["GI_Group0", "GI_Group1"];

    // One metre a side on the middle of its base: sized by the element's scale.
    private static readonly (ImmutableArray<Vector3> Points, ImmutableArray<int> Triangles) Box = Shape([new(-.5f, -.5f), new(.5f, -.5f), new(.5f, .5f), new(-.5f, .5f)], 0, 1);

    public IndirectLightSettings Validated()
    {
        if (Points.IsDefault || Triangles.IsDefault || Points.Length is < 4 or > MaxPoints || Triangles.Length < 12 || Triangles.Length % 3 != 0 || Triangles.Length > MaxTriangles * 3)
            throw new InvalidDataException("An indirect light volume is a closed shape of 4 points and 4 triangles at least.");
        foreach (var p in Points) if (!(MathF.Abs(p.X) <= MaxSize && MathF.Abs(p.Y) <= MaxSize && MathF.Abs(p.Z) <= MaxSize)) throw new InvalidDataException("An indirect light volume's points lie within 4,000 m of its origin.");
        foreach (int i in Triangles) if (i < 0 || i >= Points.Length) throw new InvalidDataException("An indirect light volume names a point it does not have.");
        if (!Groups.Contains(Group)) throw new InvalidDataException("The indirect light group is one of " + string.Join(", ", Groups) + ".");
        return this;
    }

    // An upright shape on an outline that bends outwards only, given in either order.
    public static IndirectLightSettings Prism(IReadOnlyList<Vector2> outline, float low, float high)
    {
        var hull = UvPack.ConvexHull([.. outline]);
        if (hull.Count < 3 || !(high > low)) throw new InvalidDataException("An indirect light volume's outline encloses a surface and has a height.");
        if (hull.Count > 256) throw new InvalidDataException("An indirect light volume's outline has 256 points at most.");
        foreach (var p in outline) if (hull.Min(q => Vector2.Distance(p, q)) > .01f && !Edges(hull).Any(e => OnEdge(p, e.A, e.B))) throw new InvalidDataException("An indirect light volume's outline must not bend inwards: use two volumes side by side.");
        var (points, triangles) = Shape(hull, low, high);
        return new() { Points = points, Triangles = triangles };
        static bool OnEdge(Vector2 p, Vector2 a, Vector2 b) => MathF.Abs((b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X)) <= .01f * Vector2.Distance(a, b);
    }

    internal static IEnumerable<(Vector2 A, Vector2 B)> Edges(IReadOnlyList<Vector2> of) { for (int i = 0; i < of.Count; i++) yield return (of[i], of[(i + 1) % of.Count]); }

    // Counter-clockwise from above; the triangles turned as the game's.
    private static (ImmutableArray<Vector3>, ImmutableArray<int>) Shape(IReadOnlyList<Vector2> outline, float low, float high)
    {
        int n = outline.Count; var t = ImmutableArray.CreateBuilder<int>();
        for (int i = 1; i < n - 1; i++) t.AddRange(0, i, i + 1, n, n + i + 1, n + i);
        for (int i = 0; i < n; i++) { int j = (i + 1) % n; t.AddRange(i, n + i, j, j, n + i, n + j); }
        return ([.. outline.Select(p => new Vector3(p, low)), .. outline.Select(p => new Vector3(p, high))], t.ToImmutable());
    }

    [JsonIgnore] public (Vector3 Min, Vector3 Max) Bounds => (Points.Aggregate(Vector3.Min), Points.Aggregate(Vector3.Max));

    public bool Equals(IndirectLightSettings? other) => other is not null && Group == other.Group && Priority == other.Priority && Interior == other.Interior && Runtime == other.Runtime
        && Points.AsSpan().SequenceEqual(other.Points.AsSpan()) && Triangles.AsSpan().SequenceEqual(other.Triangles.AsSpan());
    public override int GetHashCode() => HashCode.Combine(Group, Priority, Interior, Runtime, Points.IsDefault ? 0 : Points.Length, Triangles.IsDefault ? 0 : Triangles.Length);
}

// One where it stands: the game's, or the project's (Own).
public sealed class IndirectVolume
{
    public IndirectVolume(string id, string name, bool own, IndirectLightSettings light, PlacementTransform at)
    {
        Id = id; Name = name; Own = own; Light = light; var model = at.GameMatrix;
        _points = [.. light.Points.Select(p => Vector3.Transform(p, model))]; Min = _points.Aggregate(Vector3.Min); Max = _points.Aggregate(Vector3.Max);
    }

    private readonly Vector3[] _points;
    public string Id { get; }
    public string Name { get; }
    public bool Own { get; }
    public IndirectLightSettings Light { get; }
    public Vector3 Min { get; }
    public Vector3 Max { get; }

    // By how many faces a ray leaves through: true for a shape with hollows as well. Askew, not to run along an edge.
    private static readonly Vector3 Way = Vector3.Normalize(new(.0713f, .1327f, .9f));
    public bool Contains(Vector3 p)
    {
        if (p.X < Min.X || p.Y < Min.Y || p.Z < Min.Z || p.X > Max.X || p.Y > Max.Y || p.Z > Max.Z) return false;
        bool inside = false; var t = Light.Triangles;
        for (int i = 0; i + 2 < t.Length; i += 3)
        {
            Vector3 a = _points[t[i]], e1 = _points[t[i + 1]] - a, e2 = _points[t[i + 2]] - a, h = Vector3.Cross(Way, e2); float det = Vector3.Dot(e1, h);
            if (MathF.Abs(det) < 1e-9f) continue;
            var s = p - a; float u = Vector3.Dot(s, h) / det; if (u < 0 || u > 1) continue;
            var q = Vector3.Cross(s, e1); float v = Vector3.Dot(Way, q) / det; if (v < 0 || u + v > 1) continue;
            if (Vector3.Dot(e2, q) / det > 0) inside = !inside;
        }
        return inside;
    }

    // Where its faces cross a height.
    public IEnumerable<(Vector2 A, Vector2 B)> Section(float z)
    {
        var t = Light.Triangles;
        for (int i = 0; i + 2 < t.Length; i += 3)
        {
            Vector2? first = null;
            for (int k = 0; k < 3; k++)
            {
                Vector3 a = _points[t[i + k]], b = _points[t[i + (k + 1) % 3]]; if (a.Z <= z == b.Z <= z) continue;
                var at = Vector3.Lerp(a, b, (z - a.Z) / (b.Z - a.Z)); var flat = new Vector2(at.X, at.Y);
                if (first is { } from) { if (Vector2.DistanceSquared(from, flat) > 1e-6f) yield return (from, flat); break; }
                first = flat;
            }
        }
    }
}

// The volumes a room lacks: what is left of its boxes once cut along the volumes that end in it, so that the new ones
// meet the old and never overlap them (two at once light twice).
public static class IndirectFill
{
    public const int Most = 8;
    // One new volume, in the world's axes.
    public sealed record Prism(ImmutableArray<Vector2> Outline, float Low, float High);

    public static ImmutableArray<Prism> Around(RoomSurvey room, IReadOnlyList<RoomProbes.Box> boxes, IReadOnlyList<IndirectVolume> there)
    {
        float middle = (room.Floor + room.Ceiling) / 2; var points = RoomLightChecks.Grid(room).ToArray();
        var indoors = there.Where(v => v.Light.Interior && v.Min.Z < middle && v.Max.Z > middle).ToArray(); var made = new List<Prism>();
        foreach (var box in boxes)
        {
            Vector2 center = new(box.Center.X, box.Center.Y), x = new Vector2(MathF.Cos(box.Yaw), MathF.Sin(box.Yaw)) * box.Half.X, y = new Vector2(-MathF.Sin(box.Yaw), MathF.Cos(box.Yaw)) * box.Half.Y;
            var cells = new List<List<Vector2>> { new() { center - x - y, center + x - y, center + x + y, center - x + y } };
            // The lines the volumes end on, each once; the ones made here for another box count as well.
            var lines = new List<(Vector2 At, Vector2 Way)>();
            foreach (var (a, b) in indoors.SelectMany(v => v.Section(middle)).Concat(made.SelectMany(m => IndirectLightSettings.Edges(m.Outline))))
            {
                var way = Vector2.Normalize(b - a);
                if (!cells[0].Any(c => Side(c, a, way) > .01f) || !cells[0].Any(c => Side(c, a, way) < -.01f) || !Meets(cells[0], a, b)) continue;
                if (!lines.Any(l => MathF.Abs(Side(a, l.At, l.Way)) < .01f && MathF.Abs(Side(b, l.At, l.Way)) < .01f)) lines.Add((a, way));
            }
            foreach (var (at, way) in lines.Take(24)) cells = [.. cells.SelectMany(c => new[] { Cut(c, at, way, 1), Cut(c, at, way, -1) }).Where(c => Area(c) > 1e-3f)];
            bool Lit(Vector2 p) => indoors.Any(v => v.Contains(new(p, middle))) || made.Any(m => Holds(m.Outline, p));
            var dark = cells.Where(c => !Lit(c.Aggregate(Vector2.Zero, (s, p) => s + p) / c.Count)).ToList();
            // Two that make one shape without a hollow are one volume.
            for (bool again = true; again;)
            {
                again = false;
                for (int i = 0; i < dark.Count && !again; i++)
                    for (int j = i + 1; j < dark.Count && !again; j++)
                    {
                        var hull = UvPack.ConvexHull([.. dark[i], .. dark[j]]);
                        if (MathF.Abs(Area(hull) - Area(dark[i]) - Area(dark[j])) > 1e-3f * Area(hull)) continue;
                        dark[i] = hull; dark.RemoveAt(j); again = true;
                    }
            }
            made.AddRange(dark.Where(c => points.Any(p => Holds(c, p))).Select(c => new Prism([.. UvPack.ConvexHull(c)], box.Center.Z - box.Half.Z, box.Center.Z + box.Half.Z)));
        }
        return [.. made.OrderByDescending(m => Area(m.Outline)).Take(Most)];
    }

    // What the new ones take over: the settings of the volume that lights most of the room, the game's first.
    public static IndirectLightSettings Like(RoomSurvey room, IReadOnlyList<IndirectVolume> there)
    {
        float middle = (room.Floor + room.Ceiling) / 2; var points = RoomLightChecks.Grid(room).ToArray();
        return there.Where(v => v.Light.Interior).Select(v => (v, Holds: points.Count(p => v.Contains(new(p, middle))))).Where(x => x.Holds > 0).OrderBy(x => x.v.Own).ThenByDescending(x => x.Holds).Select(x => x.v.Light).FirstOrDefault() ?? new();
    }

    private static float Side(Vector2 p, Vector2 at, Vector2 way) => way.X * (p.Y - at.Y) - way.Y * (p.X - at.X);

    private static bool Meets(List<Vector2> cell, Vector2 a, Vector2 b)
    {
        // What of the segment is left inside the cell.
        float from = 0, to = 1; var way = b - a; bool ccw = Signed(cell) > 0;
        foreach (var (c, d) in IndirectLightSettings.Edges(cell))
        {
            var edge = d - c; if (!ccw) edge = -edge; float at = edge.X * (a.Y - c.Y) - edge.Y * (a.X - c.X), step = edge.X * way.Y - edge.Y * way.X;
            if (MathF.Abs(step) < 1e-9f) { if (at < 0) return false; continue; }
            float cross = -at / step; if (step > 0) from = MathF.Max(from, cross); else to = MathF.Min(to, cross);
        }
        return (to - from) * way.Length() > .01f;
    }

    private static List<Vector2> Cut(List<Vector2> cell, Vector2 at, Vector2 way, int keep)
    {
        var left = new List<Vector2>();
        foreach (var (a, b) in IndirectLightSettings.Edges(cell))
        {
            float da = Side(a, at, way) * keep, db = Side(b, at, way) * keep;
            if (da >= 0) left.Add(a);
            if (da > 0 && db < 0 || da < 0 && db > 0) left.Add(Vector2.Lerp(a, b, da / (da - db)));
        }
        return left;
    }

    private static float Signed(IReadOnlyList<Vector2> p) => IndirectLightSettings.Edges(p).Sum(e => e.A.X * e.B.Y - e.B.X * e.A.Y) / 2;
    internal static float Area(IReadOnlyList<Vector2> p) => p.Count < 3 ? 0 : MathF.Abs(Signed(p));

    private static bool Holds(IReadOnlyList<Vector2> outline, Vector2 p)
    {
        bool inside = false;
        foreach (var (a, b) in IndirectLightSettings.Edges(outline)) if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        return inside;
    }
}
