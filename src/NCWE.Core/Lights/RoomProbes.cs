// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.Lights;

// The ENV probe boxes of a room that was read (RoomSurvey): they cover its walls in full and end in the middle of
// them, short of the room next door. A plain room takes one; an L, two that overlap; a curved wall, small ones
// turned to follow it. Only the boxes: what a probe holds (its capture, its sky) is chosen elsewhere.
public static class RoomProbes
{
    // Half: half the box's size, as an element's scale is. Edge: the share of it lit in full.
    public sealed record Box(Vector3 Center, Vector3 Half, float Yaw, Vector3 Edge)
    {
        public PlacementTransform Transform => new(Center, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Yaw), Half);
    }

    // Edge: the game's most common one where the walls allow it. Slab: into the floor and the ceiling.
    public const float Edge = .98f, Slab = .15f;
    public const int Most = 16;
    private const float Step = .1f, Least = .3f, PostHalf = .45f, Sheet = .05f, Deep = .5f, Porch = 1;

    public static ImmutableArray<Box> Fit(RoomSurvey room)
    {
        var points = Points(room); var next = Neighbours(room); var left = Enumerable.Range(0, points.Length).ToHashSet(); var boxes = new List<Flat>();
        var frames = Directions(room).Select(yaw => new Frame(room, yaw)).ToArray();
        while (left.Count > 0 && boxes.Count < Most)
        {
            // A box that stops short of a wall by little grows to it, before another is made for that.
            for (int k = 0; k < boxes.Count; k++)
                foreach (int i in left.OrderBy(i => boxes[k].Outside(points[i])).ToArray())
                {
                    float far = boxes[k].Outside(points[i]); if (far > .4f) break;
                    if (far > RoomLightChecks.Tolerance && boxes[k].Holding(points[i]) is var grown && !next.Any(p => grown.Outside(p) < 0)) boxes[k] = grown;
                }
            if (left.RemoveWhere(i => boxes.Any(b => b.Outside(points[i]) <= RoomLightChecks.Tolerance)) > 0 && left.Count == 0) break;
            Flat? best = null; int most = 0;
            foreach (var frame in frames)
                foreach (var rough in frame.Largest([.. left.Select(i => points[i])], 40))
                {
                    if (Trimmed(rough, points) is not { } tight) continue;
                    var box = Clear(Fitted(room, tight), next); int gain = left.Count(i => box.Outside(points[i]) <= RoomLightChecks.Tolerance);
                    // Of two that cover as much, the larger; the first direction is the room's own.
                    if (gain > most || gain == most && gain > 0 && best is { } b && box.Area > b.Area * 1.05f) (best, most) = (box, gain);
                }
            if (best is null) break;
            left.RemoveWhere(i => best.Outside(points[i]) <= RoomLightChecks.Tolerance); boxes.Add(best);
        }
        // One that the later ones made needless, the smallest first.
        foreach (var box in boxes.OrderBy(b => b.Area).ToArray())
            if (boxes.Count > 1 && points.All(p => box.Outside(p) > RoomLightChecks.Tolerance || boxes.Any(o => o != box && o.Outside(p) <= RoomLightChecks.Tolerance))) boxes.Remove(box);
        float middle = (room.Floor + room.Ceiling) / 2, tall = (room.Ceiling - room.Floor) / 2 + Slab;
        return [.. boxes.OrderByDescending(b => b.Area).Select(b =>
        {
            // The fade starts past the wall's face, or there is none: along each side on its own.
            float Along(bool x)
            {
                var soft = b with { Half = b.Half * (x ? new Vector2(Edge, 1) : new Vector2(1, Edge)) };
                return points.All(p => b.Outside(p) > RoomLightChecks.Tolerance || soft.Outside(p) <= 0 || boxes.Any(o => o != b && o.Outside(p) <= -.1f)) ? Edge : 1;
            }
            return new Box(new(b.Center, middle), new(b.Half, tall), b.Yaw, new(Along(true), Along(false), 1));
        })];
    }

    // One box around these where that takes in nothing of the next rooms and little that is not the room; else as they are.
    // For what has no edge to fade and needs no exact wall (an interior zone): a pillar is no reason for a second one.
    public static ImmutableArray<Box> Joined(RoomSurvey room, ImmutableArray<Box> boxes)
    {
        if (boxes.Length < 2) return boxes;
        var next = Neighbours(room); var flats = boxes.Select(b => new Flat(new(b.Center.X, b.Center.Y), new(b.Half.X, b.Half.Y), b.Yaw)).ToArray();
        var corners = flats.SelectMany(b => new[] { b.Center + b.X * b.Half.X + b.Y * b.Half.Y, b.Center + b.X * b.Half.X - b.Y * b.Half.Y, b.Center - b.X * b.Half.X + b.Y * b.Half.Y, b.Center - b.X * b.Half.X - b.Y * b.Half.Y }).ToArray();
        var whole = Directions(room).Select(yaw =>
        {
            Vector2 x = new(MathF.Cos(yaw), MathF.Sin(yaw)), y = new(-x.Y, x.X); var at = corners.Select(c => new Vector2(Vector2.Dot(c, x), Vector2.Dot(c, y))).ToArray();
            Vector2 low = at.Aggregate(Vector2.Min), high = at.Aggregate(Vector2.Max), middle = (low + high) / 2; return new Flat(x * middle.X + y * middle.Y, (high - low) / 2, yaw);
        }).MinBy(b => b.Area)!;
        int held = 0; const int n = 40;
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            if (whole.Center + whole.X * whole.Half.X * ((i + .5f) * 2 / n - 1) + whole.Y * whole.Half.Y * ((j + .5f) * 2 / n - 1) is var p && flats.Any(b => b.Outside(p) <= 0)) held++;
        if (held < n * n * .75f || next.Any(p => whole.Outside(p) < -.1f)) return boxes;
        return [new(new(whole.Center, boxes[0].Center.Z), new(whole.Half, boxes[0].Half.Z), whole.Yaw, Vector3.One)];
    }

    // What has to be lit: along every wall's face, and the floor between them.
    private static Vector2[] Points(RoomSurvey room)
    {
        var points = new List<Vector2>();
        foreach (var side in room.Sides)
        {
            float clear = MathF.Min(.05f, side.Length / 4), span = side.Length - 2 * clear; int steps = Math.Max(1, (int)MathF.Ceiling(span / .25f));
            for (int i = 0; i <= steps; i++) points.Add(side.A + side.Along * (clear + span * i / steps) - side.Outward * .01f);
        }
        Vector2 low = new(room.Sides.Min(s => s.A.X), room.Sides.Min(s => s.A.Y)), high = new(room.Sides.Max(s => s.A.X), room.Sides.Max(s => s.A.Y));
        for (float x = low.X + .2f; x < high.X; x += .4f)
            for (float y = low.Y + .2f; y < high.Y; y += .4f) if (room.Contains(new Vector2(x, y))) points.Add(new(x, y));
        return [.. points];
    }

    // The neighbours' faces of the walls: a box that holds one lights the room next door.
    private static Vector2[] Neighbours(RoomSurvey room)
    {
        var points = new List<Vector2>();
        foreach (var side in room.Sides)
        {
            if (side.Beyond != RoomBeyond.Indoors || side.Length < 2 * PostHalf || side.Thickness is not { } thick) continue;
            int steps = Math.Max(1, (int)MathF.Ceiling((side.Length - .1f) / .25f));
            for (int i = 0; i <= steps; i++) if (side.A + side.Along * (.05f + (side.Length - .1f) * i / steps) + side.Outward * (thick + .01f) is var p && !room.Contains(p)) points.Add(p);
        }
        return [.. points];
    }

    // Pulled back from the neighbours' faces, by the edge that has the least to give.
    private static Flat Clear(Flat box, Vector2[] next)
    {
        for (int turn = 0; turn < 8; turn++)
        {
            Vector2? worst = null; float deep = 0; foreach (var p in next) if (-box.Outside(p) is var d && d > deep + .001f) (worst, deep) = (p, d);
            if (worst is not { } at) return box;
            var local = new Vector2(Vector2.Dot(at - box.Center, box.X), Vector2.Dot(at - box.Center, box.Y)); bool x = box.Half.X - MathF.Abs(local.X) < box.Half.Y - MathF.Abs(local.Y);
            float cut = deep + .005f; var axis = x ? box.X : box.Y; float sign = MathF.Sign(x ? local.X : local.Y);
            box = box with { Center = box.Center - axis * sign * cut / 2, Half = box.Half - (x ? new Vector2(cut / 2, 0) : new Vector2(0, cut / 2)) };
        }
        return box;
    }

    // The ways its walls run, a quarter turn apart being one: the one with the most wall first.
    private static List<float> Directions(RoomSurvey room)
    {
        const float quarter = MathF.PI / 2; var ways = new List<(float Yaw, float Length)>();
        foreach (var side in room.Sides.OrderByDescending(s => s.Length))
        {
            float yaw = MathF.Atan2(side.Along.Y, side.Along.X); yaw -= quarter * MathF.Floor(yaw / quarter);
            int near = ways.FindIndex(w => MathF.Abs(MathF.IEEERemainder(w.Yaw - yaw, quarter)) < 3 * MathF.PI / 180);
            if (near < 0) ways.Add((yaw, side.Length)); else ways[near] = (ways[near].Yaw, ways[near].Length + side.Length);
        }
        return [.. ways.OrderByDescending(w => w.Length).Take(12).Select(w => w.Yaw)];
    }

    // Where a box ends past a wall's face: in the middle of the wall, past a sheet, at the pane of a window to the street
    // (the reveal before it is the room's).
    private static float Into(RoomSurvey room, int index)
    {
        var side = room.Sides[index]; float wall = side.Thickness is { } thick ? Math.Clamp(thick / 2, MathF.Min(Sheet, thick), Deep) : Sheet;
        return room.Openings.Where(o => o.Side == index && o is { Kind: RoomOpeningKind.Window, Outdoors: true, Depth: not null }).Select(o => o.Depth!.Value + Sheet).Append(wall).Max();
    }

    // How far it may go for the walls beside it: short of the neighbour's face; over the street, not far.
    private static float May(RoomSurvey.Side side) => side.Beyond == RoomBeyond.Outdoors ? Porch
        : side.Thickness is { } thick ? MathF.Max(thick - .03f, MathF.Min(Sheet, thick)) : side.Length < 2 * PostHalf ? .6f : Sheet;

    // No larger than what it is there for.
    private static Flat? Trimmed(Flat box, Vector2[] points)
    {
        Vector2 low = new(float.MaxValue), high = new(float.MinValue);
        foreach (var p in points)
        {
            if (box.Outside(p) > Step) continue;
            var at = new Vector2(Vector2.Dot(p - box.Center, box.X), Vector2.Dot(p - box.Center, box.Y)); low = Vector2.Min(low, at); high = Vector2.Max(high, at);
        }
        if (low.X > high.X) return null;
        var center = (low + high) / 2; return box with { Center = box.Center + box.X * center.X + box.Y * center.Y, Half = Vector2.Max((high - low) / 2, new Vector2(Least / 2)) };
    }

    // Each edge that runs along a wall goes to the wall's middle, whatever the grid made of it.
    private static Flat Fitted(RoomSurvey room, Flat box)
    {
        Vector2 low = -box.Half, high = box.Half;
        foreach (bool x in new[] { true, false })
            foreach (int sign in new[] { -1, 1 })
            {
                var normal = (x ? box.X : box.Y) * sign; var across = x ? box.Y : box.X;
                float at = sign * (sign < 0 ? x ? low.X : low.Y : x ? high.X : high.Y), from = x ? -box.Half.Y : -box.Half.X, to = -from;
                float? reach = null, stop = null;
                for (int i = 0; i < room.Sides.Count; i++)
                {
                    var side = room.Sides[i]; if (Vector2.Dot(side.Outward, normal) < .9976f) continue;
                    float face = Vector2.Dot(side.A - box.Center, normal), a = Vector2.Dot(side.A - box.Center, across), b = Vector2.Dot(side.B - box.Center, across);
                    if (face < at - Porch || face > at + .15f || MathF.Min(MathF.Max(a, b), to) - MathF.Max(MathF.Min(a, b), from) < MathF.Min(.15f, side.Length / 2)) continue;
                    float middle = face + Into(room, i); if (reach is null || middle > reach) reach = middle;
                    // A post in front of the wall has the same wall behind it.
                    if (side.Beyond != RoomBeyond.Outdoors && side.Thickness is { } thick && side.Length >= 2 * PostHalf && (stop is null || face + thick < stop)) stop = face + thick;
                }
                if (reach is not { } edge) continue;
                if (stop is { } far && edge > far) edge = far;
                if (x) { if (sign < 0) low.X = -edge; else high.X = edge; } else if (sign < 0) low.Y = -edge; else high.Y = edge;
            }
        var center = (low + high) / 2;
        return box with { Center = box.Center + box.X * center.X + box.Y * center.Y, Half = (high - low) / 2 };
    }

    private sealed record Flat(Vector2 Center, Vector2 Half, float Yaw)
    {
        public Vector2 X { get; } = new(MathF.Cos(Yaw), MathF.Sin(Yaw));
        public Vector2 Y { get; } = new(-MathF.Sin(Yaw), MathF.Cos(Yaw));
        public float Area => 4 * Half.X * Half.Y;
        public Flat Holding(Vector2 p)
        {
            var at = new Vector2(Vector2.Dot(p - Center, X), Vector2.Dot(p - Center, Y)); Vector2 low = Vector2.Min(-Half, at - new Vector2(.02f)), high = Vector2.Max(Half, at + new Vector2(.02f)), c = (low + high) / 2;
            return this with { Center = Center + X * c.X + Y * c.Y, Half = (high - low) / 2 };
        }
        public float Outside(Vector2 p) => MathF.Max(MathF.Abs(Vector2.Dot(p - Center, X)) - Half.X, MathF.Abs(Vector2.Dot(p - Center, Y)) - Half.Y);
    }

    // The room on a grid turned along one of its walls: where a box may stand.
    private sealed class Frame
    {
        private readonly float _yaw; private readonly Vector2 _x, _y, _low; private readonly int _w, _h; private readonly bool[] _free;

        public Frame(RoomSurvey room, float yaw)
        {
            _yaw = yaw; _x = new(MathF.Cos(yaw), MathF.Sin(yaw)); _y = new(-_x.Y, _x.X);
            var corners = room.Sides.Select(s => new Vector2(Vector2.Dot(s.A, _x), Vector2.Dot(s.A, _y))).ToArray();
            _low = new(corners.Min(c => c.X) - Porch, corners.Min(c => c.Y) - Porch);
            _w = (int)((corners.Max(c => c.X) + Porch - _low.X) / Step) + 1; _h = (int)((corners.Max(c => c.Y) + Porch - _low.Y) / Step) + 1;
            var inside = new bool[_w * _h]; _free = new bool[_w * _h];
            for (int y = 0; y < _h; y++) for (int x = 0; x < _w; x++) inside[y * _w + x] = room.Contains(World(x + .5f, y + .5f));
            // A post is no reason for another probe: filled in, as what is narrower than one is.
            int post = (int)(PostHalf / Step); var closed = Spread(Spread(inside, post, true), post, false);
            for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    int i = y * _w + x; if (inside[i] || closed[i]) { _free[i] = true; continue; }
                    var p = World(x + .5f, y + .5f); (float far, RoomSurvey.Side? wall) = (float.MaxValue, null);
                    foreach (var side in room.Sides)
                    {
                        float d = Vector2.Distance(p, side.A + side.Along * Math.Clamp(Vector2.Dot(p - side.A, side.Along), 0, side.Length)); if (d < far) (far, wall) = (d, side);
                    }
                    _free[i] = wall is not null && far <= May(wall);
                }
        }

        private Vector2 World(float x, float y) => _x * (_low.X + x * Step) + _y * (_low.Y + y * Step);

        // Grown (or shrunk) by a square of 2n + 1 cells, one way and then the other.
        private bool[] Spread(bool[] cells, int n, bool grow)
        {
            bool[] Way(bool[] from, bool flat)
            {
                var to = new bool[from.Length];
                for (int y = 0; y < _h; y++)
                    for (int x = 0; x < _w; x++)
                    {
                        bool any = false;
                        for (int k = -n; k <= n && !any; k++)
                        {
                            int u = flat ? x + k : x, v = flat ? y : y + k;
                            any = u >= 0 && v >= 0 && u < _w && v < _h && from[v * _w + u] == grow;
                        }
                        to[y * _w + x] = any == grow;
                    }
                return to;
            }
            return Way(Way(cells, true), false);
        }

        // The boxes that cannot grow any more and hold the most of the points, the best first.
        public IEnumerable<Flat> Largest(IReadOnlyList<Vector2> points, int count)
        {
            var sum = new int[(_w + 1) * (_h + 1)];
            foreach (var p in points)
            {
                int x = (int)((Vector2.Dot(p, _x) - _low.X) / Step), y = (int)((Vector2.Dot(p, _y) - _low.Y) / Step);
                if (x >= 0 && y >= 0 && x < _w && y < _h) sum[(y + 1) * (_w + 1) + x + 1]++;
            }
            for (int y = 1; y <= _h; y++) for (int x = 1; x <= _w; x++) sum[y * (_w + 1) + x] += sum[(y - 1) * (_w + 1) + x] + sum[y * (_w + 1) + x - 1] - sum[(y - 1) * (_w + 1) + x - 1];
            int Held(int x0, int y0, int x1, int y1)
            {
                (x0, y0, x1, y1) = (Math.Max(x0 - 1, 0), Math.Max(y0 - 1, 0), Math.Min(x1 + 1, _w), Math.Min(y1 + 1, _h));
                return sum[y1 * (_w + 1) + x1] - sum[y0 * (_w + 1) + x1] - sum[y1 * (_w + 1) + x0] + sum[y0 * (_w + 1) + x0];
            }
            var best = new PriorityQueue<(int X0, int Y0, int X1, int Y1), (int, int)>(); var up = new int[_w + 1]; var open = new Stack<(int X, int Tall)>(); int least = (int)(Least / Step);
            for (int y = 0; y < _h; y++)
            {
                for (int x = 0; x < _w; x++) up[x] = _free[y * _w + x] ? up[x] + 1 : 0;
                for (int x = 0; x <= _w; x++)
                {
                    int start = x;
                    while (open.Count > 0 && open.Peek().Tall >= (x == _w ? 0 : up[x]))
                    {
                        var (from, tall) = open.Pop(); start = from; if (tall < least || x - from < least) continue;
                        int held = Held(from, y + 1 - tall, x, y + 1); if (held == 0) continue;
                        best.Enqueue((from, y + 1 - tall, x, y + 1), (held, tall * (x - from))); if (best.Count > count) best.Dequeue();
                    }
                    if (x < _w && up[x] > 0) open.Push((start, up[x]));
                }
                open.Clear();
            }
            var found = new List<Flat>();
            while (best.TryDequeue(out var r, out _)) found.Add(new(World((r.X0 + r.X1) / 2f, (r.Y0 + r.Y1) / 2f), new Vector2(r.X1 - r.X0, r.Y1 - r.Y0) * Step / 2, _yaw));
            found.Reverse(); return found;
        }
    }
}
