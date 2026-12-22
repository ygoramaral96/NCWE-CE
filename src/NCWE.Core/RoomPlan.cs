// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

// Walls and rooms drawn on the floor, made of a building kit's whole pieces: which lengths make up
// each side, where each piece stands, and the floor and ceiling tiles that fill the room. Pure
// geometry in game axes (StudioSession.Rooms draws it and adds it to the project).
public static class RoomPlan
{
    // A wall piece in its own axes: it runs along X from Start over Length, its seen face looks to +Y.
    // Inner: the Y of the plane that lies on the drawn line when the face looks into the room (the
    // kit's own origin plane: its corners and floors meet there). Outer: when it looks out of it.
    public readonly record struct Wall(float Length, float Start, float Inner, float Outer);
    // A tile in its own axes: whole metres along X and Y, from StartX and StartY.
    public readonly record struct Tile(int Length, int Width, float StartX, float StartY);
    public readonly record struct Piece(int Index, PlacementTransform At);
    // Width and depth in metres (depth 0: a single wall); Corner, U and V: the floor's frame.
    public sealed record Plan(IReadOnlyList<Piece> Walls, float Width, float Depth, Vector3 Corner, Vector3 U, Vector3 V)
    {
        // The line the walls stand on, side by side, on the floor.
        public IReadOnlyList<(Vector3 From, Vector3 To)> Sides { get; init; } =
            Depth > 0 ? [(Corner, Corner + U * Width), (Corner + U * Width, Corner + U * Width + V * Depth), (Corner + U * Width + V * Depth, Corner + V * Depth), (Corner + V * Depth, Corner)] : [(Corner, Corner + U * Width)];
        // The same walls at another height: their length and depth stay.
        public Plan Raised(float scale) => scale == 1 ? this : this with { Walls = [.. Walls.Select(p => p with { At = p.At with { Scale = p.At.Scale with { Z = scale } } })] };
    }
    // A piece of floor from above, along the axes of the frame it is given in.
    public readonly record struct Rect(float X0, float Y0, float X1, float Y1);
    // One side of a floor, the floor on its left. Inner corners: where the outline turns away from the floor.
    public readonly record struct Edge(Vector2 From, Vector2 To, bool InnerFrom, bool InnerTo);

    // The longest side: 40 m, as the gap fill's longest span.
    public const float Longest = 40;

    // The pieces whose lengths add up nearest to a span, the fewest of them, the longest first; at least one.
    public static (float Total, IReadOnlyList<int> Pieces) Fit(float span, IReadOnlyList<Wall> walls)
    {
        var mm = walls.Select(w => Math.Max(1, (int)MathF.Round(w.Length * 1000))).ToArray();
        int want = (int)MathF.Round(Math.Clamp(span, 0, Longest) * 1000), top = want + mm.Min();
        var count = new int[top + 1]; var last = new int[top + 1];
        int best = -1;
        for (int t = 1; t <= top; t++)
        {
            for (int i = 0; i < mm.Length; i++)
                if (t >= mm[i] && (t == mm[i] || count[t - mm[i]] > 0) && (count[t] == 0 || count[t - mm[i]] + 1 < count[t])) { count[t] = count[t - mm[i]] + 1; last[t] = i; }
            if (count[t] > 0 && (best < 0 || Math.Abs(t - want) < Math.Abs(best - want))) best = t;
        }
        var pieces = new List<int>();
        for (int t = best; t > 0; t -= mm[last[t]]) pieces.Add(last[t]);
        return (best / 1000f, [.. pieces.OrderByDescending(i => mm[i])]);
    }

    // One straight wall from a corner along a direction, its face looking along `facing`.
    private static void Run(List<Piece> to, IReadOnlyList<Wall> walls, IReadOnlyList<int> pieces, Vector3 from, Vector3 along, Vector3 facing, bool outer, float stretch = 1)
    {
        var rotation = new EulerAngles(MathF.Atan2(facing.Y, facing.X) * 180 / MathF.PI - 90, 0, 0).ToQuaternion();
        // The piece's own X runs with the wall or against it, as its face demands.
        bool with = Vector3.Dot(Vector3.Transform(Vector3.UnitX, rotation), along) > 0;
        float at = 0;
        foreach (int i in pieces)
        {
            var wall = walls[i];
            float origin = with ? at - wall.Start * stretch : at + (wall.Start + wall.Length) * stretch;
            to.Add(new(i, new(from + along * origin - facing * (outer ? wall.Outer : wall.Inner), rotation, new(stretch, 1, 1))));
            at += wall.Length * stretch;
        }
    }

    // A room dragged from a corner: a and b are the drag along the frame's axes (yaw degrees). A drag
    // along one axis only is a single wall there. outside: the faces look out of the room.
    public static Plan Room(IReadOnlyList<Wall> walls, Vector3 corner, float yaw, float a, float b, bool outside, Vector3 viewer)
    {
        var turn = new EulerAngles(yaw, 0, 0).ToQuaternion();
        var u = Vector3.Transform(Vector3.UnitX, turn); var v = Vector3.Transform(Vector3.UnitY, turn);
        float least = walls.Min(w => w.Length) / 2;
        if (MathF.Abs(a) < least || MathF.Abs(b) < least)
            return Line(walls, corner, MathF.Abs(a) >= MathF.Abs(b) ? u * (a < 0 ? -1 : 1) : v * (b < 0 ? -1 : 1), MathF.Max(MathF.Abs(a), MathF.Abs(b)), outside, viewer);
        var (width, across) = Fit(MathF.Abs(a), walls); var (depth, deep) = Fit(MathF.Abs(b), walls);
        if (a < 0) corner -= u * width;
        if (b < 0) corner -= v * depth;
        var pieces = new List<Piece>(); float look = outside ? -1 : 1;
        Run(pieces, walls, across, corner, u, v * look, outside);
        Run(pieces, walls, across, corner + v * depth, u, -v * look, outside);
        Run(pieces, walls, deep, corner, v, u * look, outside);
        Run(pieces, walls, deep, corner + u * width, v, -u * look, outside);
        return new(pieces, width, depth, corner, u, v);
    }

    // The outline of a floor made of pieces that touch or overlap (within a few centimetres), holes included.
    public static IReadOnlyList<Edge> Outline(IReadOnlyList<Rect> floor, float touch = .03f)
    {
        float[] Lines(IEnumerable<float> values)
        {
            var lines = new List<float>();
            foreach (float v in values.Order()) if (lines.Count == 0 || v - lines[^1] > touch) lines.Add(v);
            return [.. lines];
        }
        float[] xs = Lines(floor.SelectMany(r => new[] { r.X0, r.X1 })), ys = Lines(floor.SelectMany(r => new[] { r.Y0, r.Y1 }));
        int nx = xs.Length - 1, ny = ys.Length - 1; var full = new bool[Math.Max(nx, 0) + 2, Math.Max(ny, 0) + 2];
        // Cells are counted from 1: a ring of nothing goes round them.
        for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++)
        {
            float x = (xs[i] + xs[i + 1]) / 2, y = (ys[j] + ys[j + 1]) / 2;
            full[i + 1, j + 1] = floor.Any(r => x > r.X0 && x < r.X1 && y > r.Y0 && y < r.Y1);
        }
        var edges = new List<Edge>();
        // Along X at each line, then along Y: a run goes on while the floor stays on the same side of it.
        void Trace(int lines, int cells, Func<int, int, bool> left, Func<int, int, bool> right, Func<int, int, Vector2> at)
        {
            for (int l = 0; l <= lines; l++)
                for (int c = 1, start; c <= cells; c++)
                {
                    bool on = left(l, c), under = right(l, c); if (on == under) continue;
                    start = c; while (c < cells && left(l, c + 1) == on && right(l, c + 1) == under) c++;
                    // Past an inner corner there is floor on both sides.
                    bool before = left(l, start - 1) && right(l, start - 1), after = left(l, c + 1) && right(l, c + 1);
                    edges.Add(on ? new(at(l, start - 1), at(l, c), before, after) : new(at(l, c), at(l, start - 1), after, before));
                }
        }
        Trace(ny, nx, (l, c) => full[c, l + 1], (l, c) => full[c, l], (l, c) => new(xs[c], ys[l]));
        Trace(nx, ny, (l, c) => full[l, c], (l, c) => full[l + 1, c], (l, c) => new(xs[l], ys[c]));
        return edges;
    }

    // Walls on the edge of a floor (rectangles in the frame of origin and yaw). The kit's pieces are
    // stretched to end where the floor does; at inner corners they go on by their own depth and close them.
    public static Plan Around(IReadOnlyList<Wall> walls, IReadOnlyList<Rect> floor, Vector3 origin, float yaw, bool outside)
    {
        var turn = new EulerAngles(yaw, 0, 0).ToQuaternion(); var u = Vector3.Transform(Vector3.UnitX, turn); var v = Vector3.Transform(Vector3.UnitY, turn);
        var pieces = new List<Piece>(); var sides = new List<(Vector3, Vector3)>(); float thick = walls.Max(w => MathF.Abs(w.Outer - w.Inner));
        foreach (var edge in Outline(floor))
        {
            var way = Vector2.Normalize(edge.To - edge.From); Vector3 along = u * way.X + v * way.Y, inward = Vector3.Cross(Vector3.UnitZ, along);
            Vector3 from = origin + u * edge.From.X + v * edge.From.Y, to = origin + u * edge.To.X + v * edge.To.Y; sides.Add((from, to));
            if (edge.InnerFrom) from -= along * thick;
            if (edge.InnerTo) to += along * thick;
            float length = Vector3.Distance(from, to); int parts = Math.Max(1, (int)MathF.Ceiling(length / Longest)); length /= parts;
            var (total, fit) = Fit(length, walls);
            for (int i = 0; i < parts; i++) Run(pieces, walls, fit, from + along * (length * i), along, outside ? -inward : inward, outside, MathF.Abs(length - total) < .002f ? 1 : length / total);
        }
        float x0 = floor.Min(r => r.X0), y0 = floor.Min(r => r.Y0);
        return new(pieces, floor.Max(r => r.X1) - x0, floor.Max(r => r.Y1) - y0, origin + u * x0 + v * y0, u, v) { Sides = sides };
    }

    // A single wall: its face looks to the viewer's side, or away from it.
    public static Plan Line(IReadOnlyList<Wall> walls, Vector3 from, Vector3 along, float length, bool away, Vector3 viewer)
    {
        along = Vector3.Normalize(new Vector3(along.X, along.Y, 0));
        var side = Vector3.Cross(Vector3.UnitZ, along);
        if (Vector3.Dot(viewer - from, side) < 0 != away) side = -side;
        var (total, pieces) = Fit(length, walls); var made = new List<Piece>();
        Run(made, walls, pieces, from, along, side, false);
        return new(made, total, 0, from, along, side);
    }

    // The nearest eighth of a turn from the frame's first axis.
    public static Vector3 Eighth(Vector3 drag, float yaw)
    {
        float angle = MathF.Atan2(drag.Y, drag.X) * 180 / MathF.PI - yaw;
        return Vector3.Transform(Vector3.UnitX, new EulerAngles(yaw + MathF.Round(angle / 45) * 45, 0, 0).ToQuaternion());
    }

    // A tile up to this size (square metres) can be squeezed into the last metre of a room.
    public const float LargestCut = 4;

    // The tiles that fill the room at a height, the largest first; none when the kit has no way to fill
    // it. A room that is not whole metres long stretches them a little, and a kit without a tile of one
    // metre has its smallest one squeezed where nothing else fits.
    public static IReadOnlyList<Piece> Fill(Plan plan, IReadOnlyList<Tile> tiles, float height, float largestCut = LargestCut)
    {
        int nx = Math.Max(1, (int)MathF.Round(plan.Width)), ny = Math.Max(1, (int)MathF.Round(plan.Depth));
        if (plan.Depth <= 0 || tiles.Count == 0) return [];
        var sizes = tiles.Select((t, i) => (Index: i, Tile: t, X: 1f, Y: 1f)).ToList();
        if (!tiles.Any(t => t is { Length: 1, Width: 1 }))
        {
            var least = sizes.MinBy(s => s.Tile.Length * s.Tile.Width); var (l, w) = (least.Tile.Length, least.Tile.Width);
            if (l * w > largestCut) return [];
            sizes.Add((least.Index, new(1, 1, least.Tile.StartX / l, least.Tile.StartY / w), 1f / l, 1f / w));
        }
        float sx = plan.Width / nx, sy = plan.Depth / ny;
        var order = sizes.OrderByDescending(s => s.Tile.Length * s.Tile.Width).ToArray();
        var full = new bool[nx, ny]; var result = new List<Piece>();
        var flat = new Quaternion(0, 0, MathF.Sin(MathF.Atan2(plan.U.Y, plan.U.X) / 2), MathF.Cos(MathF.Atan2(plan.U.Y, plan.U.X) / 2));
        var quarter = Quaternion.Normalize(Quaternion.Concatenate(flat, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2)));
        bool Free(int x, int y, int w, int d)
        {
            if (x + w > nx || y + d > ny) return false;
            for (int i = x; i < x + w; i++) for (int j = y; j < y + d; j++) if (full[i, j]) return false;
            return true;
        }
        for (int y = 0; y < ny; y++)
            for (int x = 0; x < nx; x++)
            {
                if (full[x, y]) continue;
                foreach (var (i, t, cutX, cutY) in order)
                {
                    bool straight = Free(x, y, t.Length, t.Width);
                    if (!straight && !Free(x, y, t.Width, t.Length)) continue;
                    var (w, d) = straight ? (t.Length, t.Width) : (t.Width, t.Length);
                    for (int k = x; k < x + w; k++) for (int l = y; l < y + d; l++) full[k, l] = true;
                    // Turned a quarter, the tile's X runs along V and its Y against U.
                    float pu = straight ? x - t.StartX : x + t.StartY + t.Width, pv = straight ? y - t.StartY : y - t.StartX;
                    var at = plan.Corner + plan.U * (pu * sx) + plan.V * (pv * sy);
                    result.Add(new(i, new(at with { Z = height }, straight ? flat : quarter, straight ? new(sx * cutX, sy * cutY, 1) : new(sy * cutX, sx * cutY, 1))));
                    break;
                }
            }
        return result;
    }

    // Where a drag beside a wall starts: on the metre grid of that wall (its position and yaw), so that
    // rooms join. Null when the point is farther than `reach` from it.
    public static Vector3? Join(Vector3 point, PlacementTransform wall, float yaw, float start, float length, float reach = .75f)
    {
        var u = Vector3.Transform(Vector3.UnitX, new EulerAngles(yaw, 0, 0).ToQuaternion()); var v = Vector3.Cross(Vector3.UnitZ, u);
        var from = point - wall.Position; float x = Vector3.Dot(from, u), y = Vector3.Dot(from, v);
        float beyond = MathF.Max(0, MathF.Max(start - x, x - start - length));
        if (new Vector2(beyond, y).Length() > reach) return null;
        return (wall.Position + u * (start + MathF.Round(x - start)) + v * MathF.Round(y)) with { Z = wall.Position.Z };
    }
}
