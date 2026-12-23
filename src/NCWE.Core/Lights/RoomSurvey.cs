// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.Lights;

// What a room's light asks for: daylight comes in, none does, or it is a way between rooms.
public enum RoomLightKind { Windowed, Windowless, Corridor }

public enum RoomOpeningKind { Window, Door, Passage }

// What stands behind a side of a room, just past its wall.
public enum RoomBeyond { Unknown, Indoors, Outdoors }

// A room measured on the geometry that stands there, whatever it is made of: floor slabs on edge, a curved
// wall, the game's own walls. The meshes are cut by level planes; near the ceiling the walls go on over the
// doors and windows, so the plan filled from a point there is the room's outline. Lower cuts then tell where
// each wall's face is, how thick it is and where it is open. Pure geometry in game axes, metres.
public sealed class RoomSurvey
{
    public enum Surface : byte { Solid, Window, Door }

    // A piece's triangles in the world, three points each.
    public sealed record Piece(string Id, Surface Surface, Vector3[] Triangles);

    // A side from A to B along the room's face, the room on the left. Thickness: to the farthest face of the wall
    // (the neighbour's own face when there is one); null when nothing is seen behind the room's face.
    public sealed record Side(Vector2 A, Vector2 B, float? Thickness, RoomBeyond Beyond, ImmutableArray<string> Pieces)
    {
        public float Length => Vector2.Distance(A, B);
        public Vector2 Along => Vector2.Normalize(B - A);
        public Vector2 Outward => new(Along.Y, -Along.X);
    }

    // From and To: metres along its side. Bottom and Top: heights in the world. Outdoors: the sky is seen through it.
    // Depth: from the room's face to the pane; null when there is none.
    public sealed record Opening(int Side, RoomOpeningKind Kind, float From, float To, float Bottom, float Top, bool Outdoors, float? Depth = null);

    public enum Refusal { None, NoFloor, NoCeiling, InWall, Open }
    public sealed record Failure(Refusal Why, Vector2? Leak = null);

    public float Floor { get; private init; }
    public float Ceiling { get; private init; }
    public IReadOnlyList<Side> Sides { get; private init; } = [];
    public IReadOnlyList<Opening> Openings { get; private init; } = [];
    public float Area { get; private init; }
    // Of the rectangle with its area and outline: an L or a bent corridor is as long as it is walked.
    public float Length { get; private init; }
    public float Width { get; private init; }
    public RoomLightKind Kind { get; private init; }

    // Most rooms are read on what stands close by; a long one on all of it. Margin: kept past the plan, for the walls' far side.
    private const float Close = 12, Reach = 31, Margin = 2, Tallest = 20;
    private const float Step = .1f;
    // Pieces that do not quite meet still close the room (half the gap).
    private const float Seal = .12f;
    // Half of the widest way out that is closed by itself (an archway up to the ceiling).
    private const float WidestSeal = 1.6f;
    // The widest archway that parts two rooms.
    private const float WidestNeck = 1.8f;
    private const float Bend = .05f;
    // Layers of one wall (a lining, the wall, the neighbour's lining) stand no farther apart than this.
    private const float Cavity = .35f, Deepest = 1.2f;
    // Two rooms' linings, each a single sheet, with nothing between them but this much air.
    private const float Hollow = 1f, Pocket = .85f;
    private const float Across = .1f, Up = .2f, Least = .4f, Sill = .3f;
    // A corridor: narrow, this many times longer than wide, with at least two ways through.
    private const float CorridorWidth = 3.5f, CorridorRatio = 2.2f, WideCorridor = 4.5f, WideRatio = 4;
    // An arch as wide as the side it stands in and nearly as high as the room parts nothing: a corridor goes on through it.
    private const float WidestDoor = 3.2f;
    private const float ArchWide = .8f, ArchHigh = .8f;

    // at: a point in the room, over the floor. outdoors: whether the sky is seen from a point looking that way
    // (without it: whether nothing is overhead just past the wall).
    public static RoomSurvey? Read(IReadOnlyList<Piece> pieces, Vector3 at, out Failure failure, Func<Vector3, Vector3, bool>? outdoors = null) => Read(_ => pieces, at, out failure, outdoors);

    // around: the pieces that many metres to each side of the point. Asked once more, farther, for a room that goes on.
    public static RoomSurvey? Read(Func<float, IReadOnlyList<Piece>> around, Vector3 at, out Failure failure, Func<Vector3, Vector3, bool>? outdoors = null)
        => ReadWithin(around(Close), at, Close, out failure, outdoors) is { } room ? room : failure.Why == Refusal.Open ? ReadWithin(around(Reach), at, Reach, out failure, outdoors) : null;

    private static RoomSurvey? ReadWithin(IReadOnlyList<Piece> pieces, Vector3 at, float reach, out Failure failure, Func<Vector3, Vector3, bool>? outdoors)
    {
        var solid = new Solid(pieces, new(at.X, at.Y), reach);
        var around = new List<Vector2>();
        for (int i = -3; i <= 3; i++) for (int j = -3; j <= 3; j++) around.Add(new(at.X + i * .4f, at.Y + j * .4f));
        failure = new(Refusal.None);
        if (Levels(solid, around, at.Z) is not var (floor, ceiling)) { failure = new(solid.Column(new(at.X, at.Y), at.Z).Below is null ? Refusal.NoFloor : Refusal.NoCeiling); return null; }
        Region? region = null;
        for (int pass = 0; pass < 2; pass++)
        {
            region = Fill(solid, new(at.X, at.Y), floor, ceiling, reach, [], out failure);
            if (region is null) return null;
            // The levels of the room itself, not of what happens to be over and under the point.
            if (Levels(solid, region.Samples(120), floor + 1.2f) is not var (low, high) || MathF.Abs(low - floor) < .1f && MathF.Abs(high - ceiling) < .1f) break;
            (floor, ceiling) = (low, high);
        }
        var levels = new List<float>(); for (float z = floor + Across; z < ceiling - .05f; z += Up) levels.Add(z);
        var all = solid.Cuts([.. levels]); List<Cut> cuts = [.. all.Select(c => c.Without(region!.Left))]; var arches = new List<Gate>();
        // The sky is asked for once, when the room is whole: until then nothing hangs on it.
        var room = Shape(region!, cuts, solid, floor, ceiling, (_, _) => false);
        while (arches.Count < 24)
        {
            var more = room.Openings.Where(o => o.Kind == RoomOpeningKind.Passage && room.Sides[o.Side] is { Beyond: RoomBeyond.Indoors } side && o.To - o.From >= side.Length * ArchWide && o.To - o.From > WidestNeck && o.Top - floor >= (ceiling - floor) * ArchHigh)
                .Select(o => new Gate(room.Sides[o.Side].A, room.Sides[o.Side].Along, o.From + .05f, o.To - .05f)).ToArray();
            if (more.Length == 0) break;
            arches.AddRange(more); var wider = Fill(solid, new(at.X, at.Y), floor, ceiling, reach, arches, out var why);
            // What is past the arch has no end here: farther away it may have one.
            if (wider is null) { if (reach < Reach) { failure = why with { Why = Refusal.Open }; return null; } break; }
            region = wider; cuts = [.. all.Select(c => c.Without(wider.Left))]; room = Shape(wider, cuts, solid, floor, ceiling, (_, _) => false);
        }
        return Shape(region!, cuts, solid, floor, ceiling, outdoors, whole: true);
    }

    private static RoomSurvey Shape(Region region, List<Cut> cuts, Solid solid, float floor, float ceiling, Func<Vector3, Vector3, bool>? outdoors, bool whole = false)
    {
        var sides = Outline(region);
        for (int i = 0; i < sides.Count; i++) sides[i] = Settle(sides[i], cuts);
        // Not while arches are looked for: they are told by how much of their own side they take.
        if (whole) Unite(sides, line => Settle(line, cuts), (a, b, outward) => Faced(a, b, outward, cuts));
        var corners = Corners(sides);
        var made = new List<Side>(); var openings = new List<Opening>();
        for (int i = 0; i < sides.Count; i++)
        {
            Vector2 a = corners[i], b = corners[(i + 1) % corners.Length];
            if (Vector2.Distance(a, b) < .02f) continue;
            var side = Measure(new(a, b, null, RoomBeyond.Unknown, []), cuts, solid, floor);
            int first = openings.Count; openings.AddRange(OpeningsOf(side, made.Count, cuts, solid, floor, outdoors));
            // Under an awning or a floor above it, a street is still a street.
            if (openings.Skip(first).Any(o => o.Outdoors)) side = side with { Beyond = RoomBeyond.Outdoors };
            made.Add(side);
        }
        // Relative to a corner, so that far from the origin nothing is lost.
        float area = 0, outline = 0; var origin = made.Count > 0 ? made[0].A : default;
        foreach (var s in made) { var p = s.A - origin; var q = s.B - origin; area += (p.X * q.Y - q.X * p.Y) / 2; outline += s.Length; }
        float half = outline / 2, width = (half - MathF.Sqrt(MathF.Max(0, half * half - 4 * area))) / 2, length = half - width;
        int ways = openings.Count(o => o.Kind != RoomOpeningKind.Window);
        bool narrow = width <= CorridorWidth && length >= width * CorridorRatio || width <= WideCorridor && length >= width * WideRatio;
        var kind = narrow && ways >= 2 ? RoomLightKind.Corridor
            : openings.Any(o => o.Outdoors && o.Kind != RoomOpeningKind.Door) ? RoomLightKind.Windowed : RoomLightKind.Windowless;
        return new() { Floor = floor, Ceiling = ceiling, Sides = made, Openings = openings, Area = area, Length = length, Width = width, Kind = kind };
    }

    // Whether a way out of a window meets something light does not go through. Panes and blinds let it by.
    public static bool Meets(IReadOnlyList<Piece> pieces, Vector3 from, Vector3 way, float reach) => pieces.AsParallel().Any(piece =>
    {
        if (piece.Surface == Surface.Window) return false;
        var points = piece.Triangles;
        for (int i = 0; i + 2 < points.Length; i += 3)
        {
            Vector3 a = points[i], ab = points[i + 1] - a, ac = points[i + 2] - a, across = Vector3.Cross(way, ac); float facing = Vector3.Dot(ab, across); if (MathF.Abs(facing) < 1e-9f) continue;
            var off = from - a; float u = Vector3.Dot(off, across) / facing; if (u is < 0 or > 1) continue;
            var turned = Vector3.Cross(off, ab); float v = Vector3.Dot(way, turned) / facing; if (v < 0 || u + v > 1) continue;
            if (Vector3.Dot(ac, turned) / facing is var far && far > .001f && far < reach) return true;
        }
        return false;
    });

    public bool Contains(Vector2 p)
    {
        bool inside = false;
        foreach (var s in Sides)
            if (s.A.Y > p.Y != s.B.Y > p.Y && p.X < (s.B.X - s.A.X) * (p.Y - s.A.Y) / (s.B.Y - s.A.Y) + s.A.X) inside = !inside;
        return inside;
    }
    public bool Contains(Vector3 p) => p.Z > Floor - .3f && p.Z < Ceiling + .3f && Contains(new Vector2(p.X, p.Y));

    // --- Levels ---------------------------------------------------------------------------------------------

    // The floor and the ceiling most of the places have (a table or a lamp over one of them changes nothing).
    private static (float Floor, float Ceiling)? Levels(Solid solid, IReadOnlyList<Vector2> places, float z)
    {
        var below = new List<float>(); var above = new List<float>();
        foreach (var p in places)
        {
            var (low, high) = solid.Column(p, z);
            if (low is { } l && z - l < 4) below.Add(l);
            if (high is { } h) above.Add(h);
        }
        if (below.Count * 3 < places.Count || above.Count * 2 < places.Count) return null;
        below.Sort(); above.Sort();
        float floor = below[below.Count / 2], ceiling = above[above.Count / 2];
        return ceiling - floor < 1 ? null : (floor, ceiling);
    }

    // --- The plan -------------------------------------------------------------------------------------------

    // Left: pieces that hang in front of its walls (see Behind).
    private sealed class Region(bool[] room, int size, Vector2 low, Cut[] cuts, List<Segment> closed, HashSet<int> left)
    {
        public readonly HashSet<int> Left = left;
        public readonly Cut[] Cuts = cuts;
        public readonly List<Segment> Closed = closed;
        public readonly Vector2 Low = low;
        public bool Room(int i, int j) => i >= 0 && j >= 0 && i < size && j < size && room[j * size + i];

        public List<Vector2> Samples(int wanted)
        {
            var cells = Enumerable.Range(0, room.Length).Where(k => room[k]).ToArray();
            return [.. Enumerable.Range(0, Math.Min(wanted, cells.Length)).Select(n => cells[(int)((long)n * cells.Length / Math.Min(wanted, cells.Length))]).Select(k => Low + new Vector2(k % size + .5f, k / size + .5f) * Step)];
        }

        // Around its cells, the room on the left, in corners of the grid.
        public List<(int X, int Y)> Trace()
        {
            int first = Array.IndexOf(room, true); int x = first % size, y = first / size;
            // From the lowest cell's lower left corner, along its lower edge.
            var loop = new List<(int, int)>(); int dx = 1, dy = 0; var start = (x, y);
            do
            {
                loop.Add((x, y)); x += dx; y += dy;
                // The cells ahead of the corner, on the left and on the right of the way.
                (int lx, int ly) = dx == 1 ? (x, y) : dx == -1 ? (x - 1, y - 1) : dy == 1 ? (x - 1, y) : (x, y - 1);
                (int rx, int ry) = dx == 1 ? (x, y - 1) : dx == -1 ? (x - 1, y) : dy == 1 ? (x, y) : (x - 1, y - 1);
                if (!Room(lx, ly)) (dx, dy) = (-dy, dx);
                else if (Room(rx, ry)) (dx, dy) = (dy, -dx);
            } while ((x, y) != start || (dx, dy) != (1, 0));
            return loop;
        }
    }

    // Where a corridor goes on through an arch: what is over it is left out of the plan.
    private readonly record struct Gate(Vector2 A, Vector2 Along, float From, float To)
    {
        // The parts of a wall that are not in it.
        public IEnumerable<Segment> Without(Segment s)
        {
            Vector2 a = s.A - A, b = s.B - A, outward = Outward(Along); float t0 = 0, t1 = 1;
            foreach (var (from, to, low, high) in new[] { (Vector2.Dot(a, Along), Vector2.Dot(b, Along), From, To), (Vector2.Dot(a, outward), Vector2.Dot(b, outward), -Cavity, Deepest) })
            {
                float d = to - from;
                if (MathF.Abs(d) < 1e-6f) { if (from < low || from > high) { yield return s; yield break; } continue; }
                float u = (low - from) / d, v = (high - from) / d; if (u > v) (u, v) = (v, u);
                t0 = MathF.Max(t0, u); t1 = MathF.Min(t1, v);
            }
            if (t0 >= t1) { yield return s; yield break; }
            if (t0 > 1e-3f) yield return s with { B = Vector2.Lerp(s.A, s.B, t0) };
            if (t1 < 1 - 1e-3f) yield return s with { A = Vector2.Lerp(s.A, s.B, t1) };
        }
    }

    private static Region? Fill(Solid solid, Vector2 at, float floor, float ceiling, float reach, List<Gate> arches, out Failure failure)
    {
        failure = new(Refusal.Open); var hanging = solid.Hanging(floor + .5f);
        // Over the doors; lower where the ceiling comes down in places; at last at the height of the eyes.
        float[][] sets = [[ceiling - .12f, ceiling - .3f, ceiling - .5f], [ceiling - .5f, ceiling - .7f, ceiling - .9f], [floor + 1.4f, floor + 1.6f, floor + 1.8f]];
        Failure? told = null;
        foreach (var heights in sets)
        {
            Cut[] cuts = [.. solid.Cuts([.. heights.Where(z => z > floor + .5f && z < ceiling)])];
            if (cuts.Length < 2) continue;
            foreach (var arch in arches) cuts = [.. cuts.Select(c => c.Without(arch))];
            if (FillAt(cuts, at, reach, solid, hanging, floor, out var why) is { } region) { failure = new(Refusal.None); return region; }
            // A room that goes on past what was read is not one that is open: that is told on all of it.
            if (reach < Reach) return null;
            if (told is null || told.Leak is null && why.Leak is not null) told = why;
        }
        failure = told ?? failure;
        return null;
    }

    // A machine's arm or a duct against a wall reaches the heights the plan is read at. What hangs over the floor is
    // left out where the room ends just behind it all the same; where it would go on (a lintel, the wall over a
    // glass front), it is the wall. The room then has the cells it stood in too.
    private static HashSet<int> Behind(ref bool[] room, ref Cut[] cuts, List<Segment> closed, Solid solid, IReadOnlySet<int> hanging, float floor, Vector2 low, int size)
    {
        var first = room; var left = new HashSet<int>(cuts.SelectMany(c => c.Segments).Select(s => s.Piece).Where(hanging.Contains));
        if (left.Count == 0) return left;
        // Cut by cut, the cells a wall is in; what hangs is put back only where it proves to be one.
        var marks = cuts.Select(_ => new bool[first.Length]).ToArray(); var walls = new byte[first.Length];
        void Mark(int cut, Segment s) => Near(s, k => { if (!marks[cut][k]) { marks[cut][k] = true; walls[k]++; } });
        void Near(Segment s, Action<int> found)
        {
            Vector2 a = (Vector2.Min(s.A, s.B) - low) / Step, b = (Vector2.Max(s.A, s.B) - low) / Step; int wide = (int)(Seal / Step) + 1;
            for (int y = Math.Max(0, (int)a.Y - wide); y <= Math.Min(size - 1, (int)b.Y + wide); y++) for (int x = Math.Max(0, (int)a.X - wide); x <= Math.Min(size - 1, (int)b.X + wide); x++)
                if (s.Distance(low + new Vector2(x + .5f, y + .5f) * Step) <= Seal) found(y * size + x);
        }
        for (int c = 0; c < cuts.Length; c++) { foreach (var s in cuts[c].Segments) if (!left.Contains(s.Piece)) Mark(c, s); foreach (var s in closed) Mark(c, s); }
        // The cells each piece may give back: those it is over, and a little more.
        var over = new Dictionary<int, HashSet<int>>(); var any = new int[first.Length];
        foreach (int p in left)
        {
            var (middle, along, half) = solid.Footprint(p); half += new Vector2(.3f); var cells = over[p] = []; float reach = half.Length(); Vector2 a = (middle - new Vector2(reach) - low) / Step, b = (middle + new Vector2(reach) - low) / Step;
            for (int y = Math.Max(1, (int)a.Y); y <= Math.Min(size - 2, (int)b.Y); y++) for (int x = Math.Max(1, (int)a.X); x <= Math.Min(size - 2, (int)b.X); x++)
            {
                var d = low + new Vector2(x + .5f, y + .5f) * Step - middle;
                if (MathF.Abs(Vector2.Dot(d, along)) < half.X && MathF.Abs(Vector2.Dot(d, Outward(along))) < half.Y) { cells.Add(y * size + x); any[y * size + x]++; }
            }
        }
        while (left.Count > 0)
        {
            // From the room's cells through what is free now, no farther than the pieces themselves went.
            var grown = (bool[])first.Clone(); var stack = new Stack<int>(Enumerable.Range(0, first.Length).Where(k => first[k])); var wall = new HashSet<int>();
            while (stack.TryPop(out int k))
                foreach (int n in (ReadOnlySpan<int>)[k - 1, k + 1, k - size, k + size])
                {
                    if (grown[n] || walls[n] >= 2) continue;
                    if (any[n] > 0) { grown[n] = true; stack.Push(n); }
                    else foreach (int p in left) if (over[p].Contains(k)) wall.Add(p);
                }
            if (wall.Count == 0) wall = Flush(grown);
            if (wall.Count == 0) { room = grown; cuts = [.. cuts.Select(c => c.Without(left))]; return left; }
            left.ExceptWith(wall); foreach (int p in wall) foreach (int k in over[p]) any[k]--;
            for (int c = 0; c < cuts.Length; c++) foreach (var s in cuts[c].Segments) if (wall.Contains(s.Piece)) Mark(c, s);
        }
        return left;

        // Those level with the wall beside them: a lintel, with a front some way behind it. What stands out into the
        // room touches it on more sides than the wall; and under a duct along the whole wall there is the room, under a
        // lintel a pane or a door.
        HashSet<int> Flush(bool[] grown)
        {
            var under = new bool[first.Length];
            foreach (var cut in solid.Cuts([floor + 1.5f, floor + 1.7f])) foreach (var s in cut.Segments) if (!left.Contains(s.Piece)) Near(s, k => under[k] = true);
            var seen = (bool[])first.Clone(); var level = new HashSet<int>(); var proud = new HashSet<int>();
            for (int from = 0; from < grown.Length; from++)
            {
                if (!grown[from] || seen[from]) continue;
                var part = new List<int> { from }; seen[from] = true; var touch = new List<Vector2>(); int inner = 0, outer = 0;
                for (int i = 0; i < part.Count; i++)
                    foreach (int n in (ReadOnlySpan<int>)[part[i] - 1, part[i] + 1, part[i] - size, part[i] + size])
                        if (first[n]) { inner++; touch.Add(new(n % size, n / size)); } else if (!grown[n]) outer++; else if (!seen[n]) { seen[n] = true; part.Add(n); }
                bool stands = inner >= outer * .95f && Thin(touch) * Step > .25f || part.Count(k => !under[k]) >= part.Count * .9f;
                foreach (int p in left) if (part.Any(over[p].Contains)) (stands ? proud : level).Add(p);
            }
            level.ExceptWith(proud); return level;
        }
    }

    // The least width of a set of points.
    private static float Thin(List<Vector2> points) => Enumerable.Range(0, 36).Min(turn =>
    {
        var (sin, cos) = MathF.SinCos(turn * MathF.PI / 36); float low = float.MaxValue, high = float.MinValue;
        foreach (var p in points) { float d = p.X * cos + p.Y * sin; low = MathF.Min(low, d); high = MathF.Max(high, d); }
        return high - low;
    });

    private static Region? FillAt(Cut[] cuts, Vector2 at, float reach, Solid solid, IReadOnlySet<int> hanging, float floor, out Failure failure)
    {
        int size = (int)(2 * (reach - Margin) / Step);
        // On the same corners whatever the point: a room reads the same from anywhere in it.
        var low = new Vector2(MathF.Floor((at.X - reach + Margin) / Step), MathF.Floor((at.Y - reach + Margin) / Step)) * Step; var closed = new List<Segment>(); Vector2? leak = null; var clear = Clear(cuts, low, size);
        for (int tries = 0; tries < 9; tries++)
        {
            var walls = Blocked(clear, Seal);
            if (Start(walls, size, null) is not { } start) { failure = new(Refusal.InWall); return null; }
            if (Flood(walls, size, start) is { } room)
            {
                // Through an archway up to the ceiling there is another room.
                if (Neck(clear, walls, room, low, size) is { } neck && Bridge(cuts, closed, neck) is { } arch) { Close(arch); continue; }
                failure = new(Refusal.None); 
                var left = Behind(ref room, ref cuts, closed, solid, hanging, floor, low, size); return new(Filled(room, size), size, low, cuts, closed, left);
            }
            if (reach < Reach) break;
            // A way out: thicker walls close it, and it is where the room and what is outside meet again.
            Vector2? gap = null;
            for (float seal = .2f; seal <= WidestSeal && gap is null; seal += .2f)
            {
                var thick = Blocked(clear, seal);
                if (Start(thick, size, walls) is { } inner && Flood(thick, size, inner) is { } core) gap = Meet(walls, thick, core, size) is { } met ? low + (new Vector2(met % size, met / size) + new Vector2(.5f)) * Step : null;
            }
            if (gap is not { } g) break;
            leak = g;
            if (Bridge(cuts, closed, g) is not { } bridge) break;
            Close(bridge);
        }
        failure = new(Refusal.Open, leak);
        return null;

        void Close(Segment s) { closed.Add(s); Shut(clear, s, low, size); }
    }

    // A way out taken as a wall.
    private static void Shut(float[] clear, Segment s, Vector2 low, int size)
    {
        var (x0, y0) = Cell(Vector2.Min(s.A, s.B)); var (x1, y1) = Cell(Vector2.Max(s.A, s.B)); int wide = (int)(WidestSeal / Step) + 2;
        for (int y = Math.Max(0, y0 - wide); y <= Math.Min(size - 1, y1 + wide); y++) for (int x = Math.Max(0, x0 - wide); x <= Math.Min(size - 1, x1 + wide); x++)
            clear[y * size + x] = MathF.Min(clear[y * size + x], s.Distance(low + new Vector2(x + .5f, y + .5f) * Step));
        (int, int) Cell(Vector2 p) => ((int)MathF.Floor((p.X - low.X) / Step), (int)MathF.Floor((p.Y - low.Y) / Step));
    }

    // How far each cell is from a wall that is there in at least two of the cuts (a duct or a lintel is in fewer).
    private static float[] Clear(Cut[] cuts, Vector2 low, int size)
    {
        var first = new float[size * size]; var second = new float[size * size]; Array.Fill(first, float.MaxValue); Array.Fill(second, float.MaxValue);
        foreach (var cut in cuts)
        {
            var one = ToWalls(cut.Segments, low, size);
            for (int k = 0; k < one.Length; k++) if (one[k] < first[k]) (second[k], first[k]) = (first[k], one[k]); else if (one[k] < second[k]) second[k] = one[k];
        }
        return second;
    }

    // To the nearest segment, handed on from cell to cell: every width of wall is then a comparison.
    private static float[] ToWalls(List<Segment> segments, Vector2 low, int size)
    {
        var far = new float[size * size]; var near = new int[size * size]; Array.Fill(far, float.MaxValue); Array.Fill(near, -1);
        for (int n = 0; n < segments.Count; n++)
        {
            var s = segments[n]; int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(s.A, s.B) / Step));
            for (int i = 0; i <= steps; i++)
            {
                var p = (Vector2.Lerp(s.A, s.B, (float)i / steps) - low) / Step; int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
                if (x >= 0 && y >= 0 && x < size && y < size) Try(x, y, n);
            }
        }
        for (int turn = 0; turn < 2; turn++)
        {
            for (int y = 0; y < size; y++) { for (int x = 0; x < size; x++) { From(x, y, x - 1, y); From(x, y, x - 1, y - 1); From(x, y, x, y - 1); From(x, y, x + 1, y - 1); } for (int x = size - 2; x >= 0; x--) From(x, y, x + 1, y); }
            for (int y = size - 1; y >= 0; y--) { for (int x = size - 1; x >= 0; x--) { From(x, y, x + 1, y); From(x, y, x + 1, y + 1); From(x, y, x, y + 1); From(x, y, x - 1, y + 1); } for (int x = 1; x < size; x++) From(x, y, x - 1, y); }
        }
        return far;

        void Try(int x, int y, int n)
        {
            float d = segments[n].Distance(low + new Vector2(x + .5f, y + .5f) * Step); int k = y * size + x;
            if (d < far[k]) (far[k], near[k]) = (d, n);
        }
        void From(int x, int y, int fromX, int fromY)
        {
            if (fromX < 0 || fromY < 0 || fromX >= size || fromY >= size) return;
            int n = near[fromY * size + fromX]; if (n >= 0 && n != near[y * size + x]) Try(x, y, n);
        }
    }

    private static bool[] Blocked(float[] clear, float seal)
    {
        var blocked = new bool[clear.Length];
        for (int k = 0; k < blocked.Length; k++) blocked[k] = clear[k] <= seal;
        return blocked;
    }

    // The free cell nearest to the middle, within a step of a wall; or, through the cells of a wider plan, within a few metres.
    private static int? Start(bool[] blocked, int size, bool[]? through)
    {
        int middle = size / 2 * size + size / 2;
        if (through is null)
        {
            for (int r = 0; r <= 4; r++) for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++)
                if (Math.Max(Math.Abs(x), Math.Abs(y)) == r && !blocked[middle + y * size + x]) return middle + y * size + x;
            return null;
        }
        if (Start(through, size, null) is not { } from) return null;
        var seen = new HashSet<int> { from }; var queue = new Queue<int>([from]);
        while (queue.TryDequeue(out int k) && seen.Count < 4000)
        {
            if (!blocked[k]) return k;
            foreach (int n in Beside(k, size)) if (!through[n] && seen.Add(n)) queue.Enqueue(n);
        }
        return null;
    }

    private static IEnumerable<int> Beside(int k, int size)
    {
        int x = k % size, y = k / size;
        if (x > 0) yield return k - 1;
        if (x < size - 1) yield return k + 1;
        if (y > 0) yield return k - size;
        if (y < size - 1) yield return k + size;
    }

    // The cells reached from one, or null when they go on to the edge of the plan.
    private static bool[]? Flood(bool[] blocked, int size, int start)
    {
        var room = new bool[blocked.Length]; var stack = new Stack<int>(); stack.Push(start); room[start] = true;
        while (stack.TryPop(out int k))
        {
            int x = k % size, y = k / size;
            if (x == 0 || y == 0 || x == size - 1 || y == size - 1) return null;
            foreach (int n in (ReadOnlySpan<int>)[k - 1, k + 1, k - size, k + size]) if (!blocked[n] && !room[n]) { room[n] = true; stack.Push(n); }
        }
        return room;
    }

    // With what stands free in it (a column) taken as part of it.
    private static bool[] Filled(bool[] room, int size)
    {
        var outside = new bool[room.Length]; var stack = new Stack<int>([0]); outside[0] = true;
        while (stack.TryPop(out int k)) foreach (int n in Beside(k, size)) if (!room[n] && !outside[n]) { outside[n] = true; stack.Push(n); }
        return [.. outside.Select(o => !o)];
    }

    // Where the room, grown back to its walls, first meets what else is free.
    private static int? Meet(bool[] walls, bool[] thick, bool[] core, int size)
    {
        var from = new byte[walls.Length]; var queue = new Queue<int>();
        for (int k = 0; k < walls.Length; k++) if (core[k]) { from[k] = 1; queue.Enqueue(k); } else if (!thick[k]) { from[k] = 2; queue.Enqueue(k); }
        while (queue.TryDequeue(out int k))
            foreach (int n in Beside(k, size))
            {
                if (walls[n]) continue;
                if (from[n] == 0) { from[n] = from[k]; queue.Enqueue(n); }
                else if (from[n] != from[k]) return k;
            }
        return null;
    }

    // Where a room narrows between two places wider than that; an arm of an L is no narrower than itself.
    private static Vector2? Neck(float[] clear, bool[] walls, bool[] room, Vector2 low, int size)
    {
        for (float seal = .2f; seal <= WidestNeck / 2; seal += .1f)
        {
            var thick = Blocked(clear, seal);
            if (Start(thick, size, walls) is not { } inner || Flood(thick, size, inner) is not { } core) return null;
            var seen = (bool[])core.Clone(); bool other = false;
            for (int k = 0; k < room.Length; k++)
            {
                if (!room[k] || thick[k] || seen[k]) continue;
                var place = new List<int> { k }; seen[k] = true;
                for (int n = 0; n < place.Count; n++) foreach (int b in Beside(place[n], size)) if (room[b] && !thick[b] && !seen[b]) { seen[b] = true; place.Add(b); }
                // A recess is not another room.
                if (place.Count * Step * Step < 1.5f) foreach (int c in place) thick[c] = true; else other = true;
            }
            if (other && Meet(walls, thick, core, size) is { } met) return low + (new Vector2(met % size, met / size) + new Vector2(.5f)) * Step;
        }
        return null;
    }

    // Across a way out, from the nearest wall to the one facing it.
    private static Segment? Bridge(Cut[] cuts, List<Segment> closed, Vector2 gap)
    {
        Vector2? Nearest(Vector2? away)
        {
            Vector2? best = null; float far = WidestSeal * 1.6f;
            foreach (var s in cuts.SelectMany(c => c.Near(gap, far)).Concat(closed))
            {
                // Sampled: the nearest point of a wall that turns the corner may be on the wrong side.
                int steps = Math.Max(1, (int)(Vector2.Distance(s.A, s.B) / .05f));
                for (int n = -1; n <= steps; n++)
                {
                    var p = n < 0 ? s.Nearest(gap) : Vector2.Lerp(s.A, s.B, (float)n / steps); float d = Vector2.Distance(p, gap);
                    if (d >= far || away is { } a && Vector2.Dot(Vector2.Normalize(p - gap), a) > -.7f) continue;
                    (best, far) = (p, d);
                }
            }
            return best;
        }
        if (Nearest(null) is not { } one || Vector2.Distance(one, gap) < .01f || Nearest(Vector2.Normalize(one - gap)) is not { } other) return null;
        return new(one, other, -1);
    }

    // --- The sides -----------------------------------------------------------------------------------------

    // A straight side: a point on it, the way along it and where it starts and ends from that point.
    private readonly record struct Line(Vector2 At, Vector2 Along, float From, float To);

    private static List<Line> Outline(Region region)
    {
        var loop = region.Trace(); var points = new List<Vector2>();
        for (int i = 0; i < loop.Count; i++)
        {
            var a = region.Low + new Vector2(loop[i].X, loop[i].Y) * Step; var next = loop[(i + 1) % loop.Count]; var b = region.Low + new Vector2(next.X, next.Y) * Step;
            var p = (a + b) / 2; Vector2? face = null, alone = null; float near = Seal + 3 * Step, lone = near;
            foreach (var s in region.Closed) if (s.Nearest(p) is var q && Vector2.Distance(p, q) is var d && d < near) (face, near) = (q, d);
            // A wall is there in another cut as well; what is in one alone (a duct) counts when nothing else is near.
            for (int c = 0; c < region.Cuts.Length; c++)
                foreach (var s in region.Cuts[c].Near(p, near))
                {
                    var q = s.Nearest(p); float d = Vector2.Distance(p, q);
                    if (d < lone) (alone, lone) = (q, d);
                    if (d < near && region.Cuts.Where((_, other) => other != c).Any(o => o.Near(q, .08f).Any(t => t.Distance(q) < .08f))) (face, near) = (q, d);
                }
            face ??= alone;
            if (face is { } f && (points.Count == 0 || Vector2.Distance(points[^1], f) > .02f)) points.Add(f);
        }
        if (points.Count < 3) return [];
        // Split where it bends, from the two points farthest apart.
        int first = 0, second = 0; float most = -1;
        for (int i = 0; i < points.Count; i++) if (Vector2.Distance(points[i], points[0]) is var d && d > most) (first, most) = (i, d);
        most = -1;
        for (int i = 0; i < points.Count; i++) if (Vector2.Distance(points[i], points[first]) is var d && d > most) (second, most) = (i, d);
        points = [.. points[first..], .. points[..first]]; second = (second - first + points.Count) % points.Count; points.Add(points[0]);
        var keep = new SortedSet<int> { 0, second, points.Count - 1 };
        void Split(int from, int to)
        {
            int at = -1; float far = Bend; var line = new Segment(points[from], points[to], 0);
            for (int i = from + 1; i < to; i++) if (line.Distance(points[i]) is var d && d > far) (at, far) = (i, d);
            if (at < 0) return;
            keep.Add(at); Split(from, at); Split(at, to);
        }
        Split(0, second); Split(second, points.Count - 1);
        var ends = keep.ToArray(); var lines = new List<Line>();
        for (int i = 0; i + 1 < ends.Length; i++)
        {
            // From one wall to the next across the corner between them, where the filled plan is round: no wall is there.
            if (ends[i + 1] - ends[i] <= 1 && Vector2.Distance(points[ends[i]], points[ends[i + 1]]) < .6f) continue;
            // The corner's own points belong to both sides: left out when there are enough.
            int from = ends[i], to = ends[i + 1]; if (to - from >= 4) { from++; to--; }
            var part = points.GetRange(from, to - from + 1); var middle = part.Aggregate(Vector2.Zero, (sum, p) => sum + (p - part[0])) / part.Count + part[0];
            float xx = 0, xy = 0, yy = 0; foreach (var p in part) { var d = p - middle; xx += d.X * d.X; xy += d.X * d.Y; yy += d.Y * d.Y; }
            float angle = MathF.Atan2(2 * xy, xx - yy) / 2; var along = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            if (Vector2.Dot(along, points[ends[i + 1]] - points[ends[i]]) < 0) along = -along;
            var line = new Line(middle, along, Vector2.Dot(points[ends[i]] - middle, along), Vector2.Dot(points[ends[i + 1]] - middle, along));
            // One wall read as two.
            if (lines.Count > 0 && Same(lines[^1], line)) lines[^1] = Joined(lines[^1], line); else lines.Add(line);
        }
        if (lines.Count > 3 && Same(lines[^1], lines[0])) { lines[0] = Joined(lines[^1], lines[0]); lines.RemoveAt(lines.Count - 1); }
        return lines.Count < 3 ? [] : lines;
    }

    // Posts and hollows of a wall split its side. It is one again: a wall that is hollows and posts all along, then what is
    // next to a long side and keeps to its face. A curve only ever turns one way, and stays as it is.
    private static void Unite(List<Line> lines, Func<Line, Line> settle, Func<Vector2, Vector2, Vector2, bool> faced)
    {
        const float relief = .15f, few = 1.3f, many = 1;
        static Vector2 Start(Line l) => l.At + l.Along * l.From;
        static Vector2 End(Line l) => l.At + l.Along * l.To;
        static float Turn(Line a, Line b) => MathF.Atan2(a.Along.X * b.Along.Y - a.Along.Y * b.Along.X, Vector2.Dot(a.Along, b.Along));
        // The steps from a post to the hollow beside it are no sides of their own, and turn as well.
        static List<float> Turns(List<Vector2> path)
        {
            var turns = new List<float>(); Vector2? last = null;
            for (int k = 0; k + 1 < path.Count; k++)
            {
                var way = path[k + 1] - path[k]; if (way.Length() < .04f) continue;
                way = Vector2.Normalize(way); if (last is { } l) turns.Add(MathF.Atan2(l.X * way.Y - l.Y * way.X, Vector2.Dot(l, way))); last = way;
            }
            return turns;
        }
        int Next(int i, int by) => ((i + by) % lines.Count + lines.Count) % lines.Count;

        for (int i = 0; i < lines.Count; i++)
        {
            int best = 0;
            for (int count = 3; count <= lines.Count - 3; count++)
            {
                var run = Enumerable.Range(0, count).Select(k => lines[Next(i, k)]).ToArray(); if (run[^1].To - run[^1].From >= many || run[0].To - run[0].From >= many) break;
                var chord = new Segment(Start(run[0]), End(run[^1]), 0); if (Vector2.Distance(chord.A, chord.B) < many) continue;
                if (run.Any(l => chord.Distance(Start(l)) > relief || chord.Distance(End(l)) > relief)) continue;
                var turns = Turns([.. run.SelectMany(l => new[] { Start(l), End(l) })]); if (turns.Count > 1 && turns.Max() > .1f && turns.Min() < -.1f && MathF.Abs(turns.Sum()) < .12f) best = count;
            }
            if (best == 0) continue;
            Vector2 a = Start(lines[i]), b = End(lines[Next(i, best - 1)]); var along = Vector2.Normalize(b - a);
            // Its way is the one most of its pieces go.
            var most = Enumerable.Range(0, best).Select(k => lines[Next(i, k)]).Where(l => Vector2.Dot(l.Along, along) > .97f).GroupBy(l => (int)MathF.Round(MathF.Atan2(l.Along.Y, l.Along.X) / .02f)).MaxBy(g => g.Sum(l => l.To - l.From));
            if (most is not null) along = Vector2.Normalize(most.Aggregate(Vector2.Zero, (sum, l) => sum + l.Along * (l.To - l.From)));
            var middle = (a + b) / 2; var one = settle(new(middle, along, Vector2.Dot(a - middle, along), Vector2.Dot(b - middle, along)));
            var gone = Enumerable.Range(1, best - 1).Select(k => Next(i, k)).OrderDescending().ToArray(); lines[i] = one; foreach (int g in gone) { lines.RemoveAt(g); if (g < i) i--; }
        }

        for (bool more = true; more;)
        {
            more = false;
            foreach (var wall in lines.Where(l => l.To - l.From >= many).OrderByDescending(l => l.To - l.From).ToArray())
            {
                float Off(Vector2 p) => MathF.Abs(Vector2.Dot(p - wall.At, Outward(wall.Along)));
                int at = lines.IndexOf(wall), taken = 0; if (at < 0) continue;
                foreach (int way in (ReadOnlySpan<int>)[1, -1])
                    while (lines.Count > 4)
                    {
                        int near = Next(at, way); var s = lines[near]; var past = lines[Next(at, 2 * way)];
                        if (Off(Start(s)) > relief || Off(End(s)) > relief) break;
                        if (!(Vector2.Dot(s.Along, wall.Along) > .9995f && Off(s.At) <= relief * .8f))
                        {
                            float first = Turn(wall, s), then = Turn(s, past);
                            // Back to the way the wall goes, or the wall ends there: with posts in it, a curve is a curve still.
                            bool back = first * then < 0 && MathF.Abs(first + then) < .12f, corner = s.To - s.From < (first * then < 0 ? .5f : .3f) && MathF.Abs(first + then) > 1;
                            // The frame of a door by the corner draws the end of the wall a little out of line.
                            corner |= MathF.Abs(first) < .08f && MathF.Abs(then) > 1;
                            if (s.To - s.From > MathF.Min(few, (wall.To - wall.From) / 3) || !back && !corner) break;
                        }
                        lines[at] = way > 0 ? lines[at] with { To = Vector2.Dot(End(s) - wall.At, wall.Along) } : lines[at] with { From = Vector2.Dot(Start(s) - wall.At, wall.Along) };
                        lines.RemoveAt(near); if (near < at) at--; taken++;
                    }
                if (taken > 0) { more = true; break; }
            }
        }

        // Up there a kit wall may end in a hollow beside its post, and the corner reads as a few short sides. When none of
        // them stands in the room (a pillar would) and the walls go on to a square corner lower down, it is where they meet.
        const float hollow = .5f, reach = 1.2f, doorway = 2;
        for (int i = 0; i < lines.Count; i++)
        {
            var wall = lines[i]; int count = 1; if (wall.To - wall.From < many) continue;
            while (count < lines.Count && lines[Next(i, count)] is var l && l.To - l.From < many) count++;
            if (count < 2 || lines.Count - count < 2) continue;
            var then = lines[Next(i, count)]; float turn = wall.Along.X * then.Along.Y - wall.Along.Y * then.Along.X; if (MathF.Abs(turn) < .97f) continue;
            var gap = then.At - wall.At; var met = wall.At + wall.Along * ((gap.X * then.Along.Y - gap.Y * then.Along.X) / turn);
            // How far out of the room a point is, by the wall it is farther out of.
            float Out(Vector2 p) => MathF.Max(Vector2.Dot(p - wall.At, Outward(wall.Along)), Vector2.Dot(p - then.At, Outward(then.Along)));
            Vector2[] between = [End(wall), .. Enumerable.Range(1, count - 1).Select(k => lines[Next(i, k)]).SelectMany(l => new[] { Start(l), End(l) }), Start(then)];
            // The frame of a door by the corner wavers on the wall's own line, as far as the door is wide.
            bool Along(Vector2 p) => MathF.Abs(Vector2.Dot(p - wall.At, Outward(wall.Along))) <= relief || MathF.Abs(Vector2.Dot(p - then.At, Outward(then.Along))) <= relief;
            if (between.Any(p => Vector2.Distance(p, met) > (Along(p) ? doorway : reach) || Out(p) is < -relief or > hollow)) continue;
            if (!faced(End(wall), met, Outward(wall.Along)) || !faced(met, Start(then), Outward(then.Along))) continue;
            lines[i] = wall with { To = Vector2.Dot(met - wall.At, wall.Along) }; lines[Next(i, count)] = then with { From = Vector2.Dot(met - then.At, then.Along) };
            foreach (int g in Enumerable.Range(1, count - 1).Select(k => Next(i, k)).OrderDescending().ToArray()) { lines.RemoveAt(g); if (g < i) i--; }
        }
    }

    private static Vector2 Outward(Vector2 along) => new(along.Y, -along.X);
    private static bool Same(Line a, Line b) => Vector2.Dot(a.Along, b.Along) > .9995f && MathF.Abs(Vector2.Dot(b.At - a.At, Outward(a.Along))) < .03f;
    private static Line Joined(Line a, Line b)
    {
        var longer = a.To - a.From >= b.To - b.From ? a : b; Vector2 start = a.At + a.Along * a.From, end = b.At + b.Along * b.To;
        return longer with { From = Vector2.Dot(start - longer.At, longer.Along), To = Vector2.Dot(end - longer.At, longer.Along) };
    }

    // Where the wall's face is at most heights (the outline is read under the ceiling, where a moulding may stand out).
    private static Line Settle(Line line, List<Cut> cuts)
    {
        var off = new List<float>(); var outward = Outward(line.Along);
        for (float u = line.From + .15f; u < line.To - .1f; u += .3f)
            foreach (var cut in cuts)
            {
                var from = line.At + line.Along * u - outward * .3f; float? near = null;
                foreach (var (d, piece) in cut.Across(from, outward, .6f)) if (cut.Surface(piece) == Surface.Solid && !(near < d)) near = d;
                if (near is { } hit) off.Add(hit - .3f);
            }
        if (off.Count < 4) return line;
        off.Sort();
        return line with { At = line.At + outward * off[off.Count / 2] };
    }

    // Whether a wall goes on along its own line from a to b: at more heights its face is there than something before it (a
    // cut corner) or the back of a recess behind it. In a doorway there is neither.
    private static bool Faced(Vector2 a, Vector2 b, Vector2 outward, List<Cut> cuts)
    {
        float length = Vector2.Distance(a, b); if (length < .1f || Vector2.Dot(b - a, new(-outward.Y, outward.X)) < 0) return true;
        int face = 0, other = 0;
        for (float u = .05f; u < length - .02f; u += .1f)
            foreach (var cut in cuts)
            {
                float near = cut.Across(Vector2.Lerp(a, b, u / length) - outward * .4f, outward, 1).Select(h => h.Distance).DefaultIfEmpty(float.MaxValue).Min() - .4f;
                if (MathF.Abs(near) <= .1f) face++; else if (near <= .6f) other++;
            }
        return face > 0 && face >= other;
    }

    // Where each side starts: where its line meets the one before, or halfway to it when the two are one curve.
    private static Vector2[] Corners(List<Line> lines)
    {
        var corners = new Vector2[lines.Count];
        for (int i = 0; i < lines.Count; i++)
        {
            var before = lines[(i - 1 + lines.Count) % lines.Count]; var now = lines[i];
            Vector2 end = before.At + before.Along * before.To, start = now.At + now.Along * now.From, between = (end + start) / 2;
            float turn = before.Along.X * now.Along.Y - before.Along.Y * now.Along.X;
            corners[i] = between;
            if (MathF.Abs(turn) < .05f) continue;
            var gap = now.At - before.At; var met = before.At + before.Along * ((gap.X * now.Along.Y - gap.Y * now.Along.X) / turn);
            if (Vector2.Distance(met, between) < .8f) corners[i] = met;
        }
        return corners;
    }

    private static Side Measure(Side side, List<Cut> cuts, Solid solid, float floor)
    {
        var outward = side.Outward; var depths = new List<float>(); var seen = new Dictionary<string, int>(StringComparer.Ordinal); int looked = 0;
        for (float u = MathF.Min(.15f, side.Length / 2); u <= side.Length - MathF.Min(.1f, side.Length / 2); u += .2f)
            foreach (var cut in cuts)
            {
                var hits = cut.Across(side.A + side.Along * u - outward * .1f, outward, Deepest + .1f); hits.Sort();
                float far = -1; bool hollow = false; looked++;
                foreach (var (d, piece) in hits)
                {
                    float depth = d - .1f;
                    if (cut.Surface(piece) != Surface.Solid) continue;
                    // A single sheet, and the next one a hollow wall away.
                    if (far < 0 ? depth > .1f : depth - far > (far < .05f && !hollow ? Hollow : Cavity)) break;
                    hollow |= far >= 0 && depth - far > Cavity;
                    far = MathF.Max(depth, 0);
                    string id = solid.Id(piece); seen[id] = seen.GetValueOrDefault(id) + 1;
                }
                if (far > .02f) depths.Add(far);
            }
        // Not its thickest: past a thinner neighbour's face there is another room.
        depths.Sort(); float? thick = depths.Count > 0 && depths.Count * 4 >= looked ? depths[depths.Count / 4] : null;
        int inside = 0, open = 0; var eye = cuts.MinBy(c => MathF.Abs(c.Z - floor - 1.6f))!;
        for (int n = 1; n <= 3; n++)
        {
            var face = side.A + side.Along * side.Length * n / 4 + outward * (thick ?? .1f); var (low, high) = solid.Column(face + outward * .6f, floor + 1.4f);
            if (high is null) open++;
            // Room enough to stand in: what a sliding door goes into is no room.
            else if (low is { } l && MathF.Abs(l - floor) < 1 && !eye.Across(face + outward * .05f, outward, Pocket).Any(h => eye.Surface(h.Piece) == Surface.Solid)) inside++;
        }
        return side with { Thickness = thick, Beyond = open >= 2 ? RoomBeyond.Outdoors : inside >= 2 ? RoomBeyond.Indoors : RoomBeyond.Unknown,
            Pieces = [.. seen.Where(s => s.Value * 50 >= looked).OrderByDescending(s => s.Value).Select(s => s.Key)] };
    }

    // --- Its openings --------------------------------------------------------------------------------------

    private static IEnumerable<Opening> OpeningsOf(Side side, int index, List<Cut> cuts, Solid solid, float floor, Func<Vector3, Vector3, bool>? outdoors)
    {
        int wide = (int)(side.Length / Across), high = cuts.Count; var found = new List<Opening>();
        if (wide * Across < Least || high == 0) return found;
        // 0: wall. 1: nothing. 2: a window's piece. 3: a door's.
        var face = new byte[wide * high]; var panes = new float[wide * high]; var outward = side.Outward; float depth = (side.Thickness ?? .2f) + .15f;
        for (int i = 0; i < wide; i++)
            for (int j = 0; j < high; j++)
            {
                // A window may stand well behind the room's face; what is a good way behind the pane is the street's.
                float wall = float.MaxValue, pane = float.MaxValue, leaf = float.MaxValue;
                foreach (var (d, piece) in cuts[j].Across(side.A + side.Along * ((i + .5f) * Across) - outward * .15f, outward, Deepest + .15f))
                    switch (cuts[j].Surface(piece)) { case Surface.Solid: wall = MathF.Min(wall, d); break; case Surface.Window: pane = MathF.Min(pane, d); break; default: leaf = MathF.Min(leaf, d); break; }
                bool walled = wall <= depth + .15f && wall - MathF.Min(pane, leaf) <= Cavity;
                panes[j * wide + i] = pane - .15f;
                face[j * wide + i] = (byte)(walled ? 0 : leaf <= pane && leaf < float.MaxValue ? 3 : pane < float.MaxValue ? 2 : 1);
            }
        var taken = new bool[face.Length];
        for (int k = 0; k < face.Length; k++)
        {
            if (taken[k] || face[k] == 0) continue;
            var stack = new Stack<int>([k]); taken[k] = true; int left = wide, right = 0, low = high, top = 0, windows = 0, doors = 0, cells = 0; var depths = new List<float>();
            while (stack.TryPop(out int c))
            {
                int i = c % wide, j = c / wide; left = Math.Min(left, i); right = Math.Max(right, i); low = Math.Min(low, j); top = Math.Max(top, j); cells++;
                if (face[c] == 2) { windows++; depths.Add(panes[c]); } else if (face[c] == 3) doors++;
                foreach (int n in Beside(c, wide, high)) if (!taken[n] && face[n] != 0) { taken[n] = true; stack.Push(n); }
            }
            float width = (right - left + 1) * Across, tall = (top - low + 1) * Up;
            // A crack between pieces, however long, is no opening.
            if (width < Least || tall < Least || cells < (right - left + 1) * (top - low + 1) * .3f) continue;
            float bottom = cuts[low].Z - Up / 2;
            // A leaf seen past a wide open way (under a duct or a beam across the room) does not make a door of it.
            var kind = doors > 0 && doors >= windows && (width <= WidestDoor || doors * 4 >= cells) ? RoomOpeningKind.Door : windows > 0 ? RoomOpeningKind.Window
                : bottom < floor + Sill && tall >= 1.7f ? RoomOpeningKind.Passage : RoomOpeningKind.Window;
            // Looked at from past everything that stands in it.
            var middle = side.A + side.Along * ((left + right + 1) * Across / 2); float eye = MathF.Max((cuts[low].Z + cuts[top].Z) / 2, floor + 1);
            float past = cuts[Math.Clamp((int)MathF.Round((eye - cuts[0].Z) / Up), 0, high - 1)].Across(middle, outward, Deepest + Cavity).Select(h => h.Distance).DefaultIfEmpty(0).Max();
            middle += outward * (MathF.Max(side.Thickness ?? .1f, past) + .4f);
            bool sky = outdoors is not null ? outdoors(new(middle, eye), new(outward, 0)) : solid.Column(middle, eye).Above is null;
            found.Add(new(index, kind, left * Across, (right + 1) * Across, MathF.Max(bottom, floor), cuts[top].Z + Up / 2, sky,
                depths.Count == 0 ? null : MathF.Max(depths.Order().ElementAt(depths.Count / 2), 0)));
        }
        return found;
    }

    private static IEnumerable<int> Beside(int k, int wide, int high)
    {
        int x = k % wide, y = k / wide;
        if (x > 0) yield return k - 1;
        if (x < wide - 1) yield return k + 1;
        if (y > 0) yield return k - wide;
        if (y < high - 1) yield return k + wide;
    }

    // --- The geometry --------------------------------------------------------------------------------------

    private readonly record struct Segment(Vector2 A, Vector2 B, int Piece)
    {
        public Vector2 Nearest(Vector2 p) { var way = B - A; float l = way.LengthSquared(); return l < 1e-12f ? A : A + way * Math.Clamp(Vector2.Dot(p - A, way) / l, 0, 1); }
        public float Distance(Vector2 p) => Vector2.Distance(p, Nearest(p));
    }

    // The pieces around a point: their triangles left where they are, found by the place they are over.
    private sealed class Solid
    {
        private const float Tile = 1;
        private readonly IReadOnlyList<Piece> _pieces;
        private readonly Vector2 _low;
        private readonly int _size;
        // What is over tile t: _over[_start[t] .. _start[t + 1]], each a piece and its triangle's first point.
        private readonly int[] _start;
        private readonly (int Piece, int Point)[] _over;

        public Solid(IReadOnlyList<Piece> pieces, Vector2 at, float reach)
        {
            _pieces = pieces; _low = at - new Vector2(reach); _size = (int)MathF.Ceiling(2 * reach / Tile); _start = new int[_size * _size + 1]; _over = [];
            for (int turn = 0; turn < 2; turn++)
            {
                for (int n = 0; n < pieces.Count; n++)
                {
                    var points = pieces[n].Triangles;
                    for (int i = 0; i + 2 < points.Length; i += 3)
                    {
                        var (a, b, c) = (points[i], points[i + 1], points[i + 2]);
                        // What stands upright is over nothing.
                        if (MathF.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) < 1e-6f) continue;
                        int x0 = Math.Max(0, Key(MathF.Min(a.X, MathF.Min(b.X, c.X)) - _low.X)), x1 = Math.Min(_size - 1, Key(MathF.Max(a.X, MathF.Max(b.X, c.X)) - _low.X));
                        int y0 = Math.Max(0, Key(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) - _low.Y)), y1 = Math.Min(_size - 1, Key(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) - _low.Y));
                        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) if (turn == 0) _start[y * _size + x]++; else _over[--_start[y * _size + x]] = (n, i);
                    }
                }
                if (turn == 1) break;
                // Counted, then filled from the end of each tile's share.
                int sum = 0; for (int t = 0; t < _start.Length; t++) _start[t] = sum += _start[t];
                _over = new (int, int)[sum];
            }
        }

        private static int Key(float v) => (int)MathF.Floor(v / Tile);
        public string Id(int piece) => _pieces[piece].Id;

        // The pieces that start over a height, windows and doors aside.
        public HashSet<int> Hanging(float over)
        {
            // One object may be here in parts.
            var bottom = new Dictionary<string, float>(); var kept = new HashSet<string>();
            foreach (var p in _pieces)
            {
                if (p.Surface != RoomSurvey.Surface.Solid) kept.Add(p.Id);
                float z = bottom.GetValueOrDefault(p.Id, float.MaxValue); if (z > over) foreach (var v in p.Triangles) z = MathF.Min(z, v.Z); bottom[p.Id] = z;
            }
            return [.. Enumerable.Range(0, _pieces.Count).Where(n => _pieces[n].Triangles.Length > 0 && bottom[_pieces[n].Id] > over && !kept.Contains(_pieces[n].Id))];
        }

        // The smallest upright box around a piece, seen from above.
        public (Vector2 Middle, Vector2 Along, Vector2 Half) Footprint(int piece)
        {
            var points = _pieces[piece].Triangles.Select(v => new Vector2(v.X, v.Y)).Distinct().ToArray(); (Vector2, Vector2, Vector2) best = default; float least = float.MaxValue;
            for (int turn = 0; turn < 36; turn++)
            {
                var (sin, cos) = MathF.SinCos(turn * MathF.PI / 72); Vector2 along = new(cos, sin), across = Outward(along), low = new(float.MaxValue), high = new(float.MinValue);
                foreach (var p in points) { var d = p - points[0]; Vector2 q = new(Vector2.Dot(d, along), Vector2.Dot(d, across)); low = Vector2.Min(low, q); high = Vector2.Max(high, q); }
                var size = high - low; float area = (size.X + .1f) * (size.Y + .1f); if (area >= least) continue;
                least = area; var middle = (low + high) / 2; best = (points[0] + along * middle.X + across * middle.Y, along, size / 2);
            }
            return best;
        }

        // The first surface under and over a point.
        public (float? Below, float? Above) Column(Vector2 p, float z)
        {
            float? below = null, above = null;
            int tx = Key(p.X - _low.X), ty = Key(p.Y - _low.Y); if (tx < 0 || ty < 0 || tx >= _size || ty >= _size) return (null, null);
            for (int k = _start[ty * _size + tx]; k < _start[ty * _size + tx + 1]; k++)
            {
                var (piece, i) = _over[k]; var points = _pieces[piece].Triangles; var (a, b, c) = (points[i], points[i + 1], points[i + 2]); Vector2 u = new(b.X - a.X, b.Y - a.Y), v = new(c.X - a.X, c.Y - a.Y), w = new(p.X - a.X, p.Y - a.Y);
                float area = u.X * v.Y - u.Y * v.X; if (MathF.Abs(area) < 1e-8f) continue;
                float s = (w.X * v.Y - w.Y * v.X) / area, t = (u.X * w.Y - u.Y * w.X) / area; if (s < 0 || t < 0 || s + t > 1) continue;
                float at = a.Z + (b.Z - a.Z) * s + (c.Z - a.Z) * t;
                if (at <= z) { if (!(below > at)) below = at; } else if (at - z < Tallest && !(above < at)) above = at;
            }
            return (below, above);
        }

        // By level planes, from the lowest up, all in one go over the triangles.
        public List<Cut> Cuts(float[] heights)
        {
            Array.Sort(heights); var found = heights.Select(_ => new List<Segment>()).ToArray(); float reach = _size * Tile;
            for (int piece = 0; piece < _pieces.Count && heights.Length > 0; piece++)
            {
                var points = _pieces[piece].Triangles;
                for (int i = 0; i + 2 < points.Length; i += 3)
                {
                    var (a, b, c) = (points[i], points[i + 1], points[i + 2]); float low = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)), high = MathF.Max(a.Z, MathF.Max(b.Z, c.Z));
                    if (high <= heights[0] || low > heights[^1]) continue;
                    if (MathF.Max(a.X, MathF.Max(b.X, c.X)) < _low.X || MathF.Min(a.X, MathF.Min(b.X, c.X)) > _low.X + reach || MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) < _low.Y || MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) > _low.Y + reach) continue;
                    int first = Array.BinarySearch(heights, low); if (first < 0) first = ~first;
                    for (int h = first; h < heights.Length && heights[h] < high; h++)
                    {
                        float z = heights[h]; bool over = a.Z > z; if (over == b.Z > z && over == c.Z > z) continue;
                        // The corner that is alone on its side of the plane, and the two edges from it.
                        var (p, q, r) = over != b.Z > z && over != c.Z > z ? (a, b, c) : over != b.Z > z ? (b, a, c) : (c, a, b);
                        float t = (z - p.Z) / (q.Z - p.Z), u = (z - p.Z) / (r.Z - p.Z);
                        found[h].Add(new(new(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t), new(p.X + (r.X - p.X) * u, p.Y + (r.Y - p.Y) * u), piece));
                    }
                }
            }
            return [.. heights.Select((z, h) => new Cut(z, found[h], _pieces))];
        }
    }

    private sealed class Cut
    {
        private const float Tile = .5f;
        private readonly Dictionary<(int, int), List<int>> _tiles = [];
        private readonly IReadOnlyList<Piece> _pieces;
        private readonly int[] _seen;
        private int _turn;
        public readonly float Z;
        public readonly List<Segment> Segments;

        public Cut(float z, List<Segment> segments, IReadOnlyList<Piece> pieces)
        {
            Z = z; Segments = segments; _pieces = pieces; _seen = new int[segments.Count];
            for (int n = 0; n < segments.Count; n++)
            {
                var s = segments[n]; int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(s.A, s.B) / (Tile / 2))); var last = (int.MinValue, 0);
                for (int i = 0; i <= steps; i++)
                {
                    var key = Key(Vector2.Lerp(s.A, s.B, (float)i / steps)); if (key == last) continue;
                    last = key; if (!_tiles.TryGetValue(key, out var tile)) _tiles[key] = tile = [];
                    if (tile.Count == 0 || tile[^1] != n) tile.Add(n);
                }
            }
        }

        public Cut Without(HashSet<int> pieces) => pieces.Count == 0 ? this : new(Z, [.. Segments.Where(s => !pieces.Contains(s.Piece))], _pieces);
        public Cut Without(Gate arch) => new(Z, [.. Segments.SelectMany(arch.Without)], _pieces);

        private static (int, int) Key(Vector2 p) => ((int)MathF.Floor(p.X / Tile), (int)MathF.Floor(p.Y / Tile));
        public Surface Surface(int piece) => _pieces[piece].Surface;

        // Those that may be within a distance of a point; a tile more, for the corners a segment's samples step over.
        public IEnumerable<Segment> Near(Vector2 p, float reach) => Within(p - new Vector2(reach), p + new Vector2(reach)).Select(n => Segments[n]);

        private List<int> Within(Vector2 low, Vector2 high)
        {
            var (x0, y0) = Key(low - new Vector2(Tile / 4)); var (x1, y1) = Key(high + new Vector2(Tile / 4)); var found = new List<int>(); _turn++;
            for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) if (_tiles.TryGetValue((x, y), out var tile)) foreach (int n in tile) if (_seen[n] != _turn) { _seen[n] = _turn; found.Add(n); }
            return found;
        }

        // What a line from a point meets, and how far along it.
        public List<(float Distance, int Piece)> Across(Vector2 from, Vector2 way, float reach)
        {
            var hits = new List<(float, int)>(); var to = from + way * reach;
            foreach (int n in Within(Vector2.Min(from, to), Vector2.Max(from, to)))
            {
                var s = Segments[n]; var e = s.B - s.A; float d = way.X * e.Y - way.Y * e.X; if (MathF.Abs(d) < 1e-7f) continue;
                var w = s.A - from; float t = (w.X * e.Y - w.Y * e.X) / d, u = (w.X * way.Y - w.Y * way.X) / d;
                if (t >= 0 && t <= reach && u >= -1e-4f && u <= 1 + 1e-4f) hits.Add((t, s.Piece));
            }
            return hits;
        }
    }
}
