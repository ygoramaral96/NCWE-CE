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
    public sealed record Plan(IReadOnlyList<Piece> Walls, float Width, float Depth, Vector3 Corner, Vector3 U, Vector3 V);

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
    private static void Run(List<Piece> to, IReadOnlyList<Wall> walls, IReadOnlyList<int> pieces, Vector3 from, Vector3 along, Vector3 facing, bool outer)
    {
        var rotation = new EulerAngles(MathF.Atan2(facing.Y, facing.X) * 180 / MathF.PI - 90, 0, 0).ToQuaternion();
        // The piece's own X runs with the wall or against it, as its face demands.
        bool with = Vector3.Dot(Vector3.Transform(Vector3.UnitX, rotation), along) > 0;
        float at = 0;
        foreach (int i in pieces)
        {
            var wall = walls[i];
            float origin = with ? at - wall.Start : at + wall.Start + wall.Length;
            to.Add(new(i, new(from + along * origin - facing * (outer ? wall.Outer : wall.Inner), rotation, Vector3.One)));
            at += wall.Length;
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

    // The tiles that fill the room at a height, the largest first; none when the kit has no way to fill
    // it. A room that is not whole metres long stretches them a little.
    public static IReadOnlyList<Piece> Fill(Plan plan, IReadOnlyList<Tile> tiles, float height)
    {
        int nx = Math.Max(1, (int)MathF.Round(plan.Width)), ny = Math.Max(1, (int)MathF.Round(plan.Depth));
        if (plan.Depth <= 0 || !tiles.Any(t => t is { Length: 1, Width: 1 })) return [];
        float sx = plan.Width / nx, sy = plan.Depth / ny;
        var order = Enumerable.Range(0, tiles.Count).OrderByDescending(i => tiles[i].Length * tiles[i].Width).ToArray();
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
                foreach (int i in order)
                {
                    var t = tiles[i]; bool straight = Free(x, y, t.Length, t.Width);
                    if (!straight && !Free(x, y, t.Width, t.Length)) continue;
                    var (w, d) = straight ? (t.Length, t.Width) : (t.Width, t.Length);
                    for (int k = x; k < x + w; k++) for (int l = y; l < y + d; l++) full[k, l] = true;
                    // Turned a quarter, the tile's X runs along V and its Y against U.
                    float pu = straight ? x - t.StartX : x + t.StartY + t.Width, pv = straight ? y - t.StartY : y - t.StartX;
                    var at = plan.Corner + plan.U * (pu * sx) + plan.V * (pv * sy);
                    result.Add(new(i, new(at with { Z = height }, straight ? flat : quarter, straight ? new(sx, sy, 1) : new(sy, sx, 1))));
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
