// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

// The room around a point, read from the walls that stand there: the floor plan is filled from the point
// until walls stop it. Any outline will do (an L, a wall askew), however the walls came to stand. Pure
// geometry in game axes.
public sealed class RoomShape
{
    private const float Step = .1f, Margin = .6f;
    // Pieces that do not quite meet still close the room (metres added at a wall's ends and faces).
    private const float Seam = .12f, Face = .06f;
    // Less wall than this beside a room is a corner it touches, not a side of it.
    private const float Contact = .3f;

    private enum Cell : byte { Free, Wall, Room, Outside }

    private readonly Cell[] _plan;
    private readonly int _width, _depth;
    private readonly Vector2 _low;

    // Its walls; Shared: those another room stands against as well, or that go on past this one.
    public IReadOnlyList<string> Walls { get; private init; } = [];
    public IReadOnlySet<string> Shared { get; private init; } = new HashSet<string>();
    public Vector2 Min { get; private init; }
    public Vector2 Max { get; private init; }
    // A place well inside, for finding the room again.
    public Vector2 Inside { get; private init; }
    public float Area { get; private init; }

    private RoomShape(Cell[] plan, int width, int depth, Vector2 low) { _plan = plan; _width = width; _depth = depth; _low = low; }

    public bool Contains(Vector3 at) => At(at.X, at.Y) == Cell.Room;
    // Inside it, or within reach of it: what hangs on its walls.
    public bool Near(Vector3 at, float reach)
    {
        if (Contains(at)) return true;
        for (int i = 0; i < 8; i++) { var (sin, cos) = MathF.SinCos(i * MathF.PI / 4); if (At(at.X + cos * reach, at.Y + sin * reach) == Cell.Room) return true; }
        return false;
    }

    private Cell At(float x, float y)
    {
        int i = (int)MathF.Floor((x - _low.X) / Step), j = (int)MathF.Floor((y - _low.Y) / Step);
        return i < 0 || j < 0 || i >= _width || j >= _depth ? Cell.Outside : _plan[j * _width + i];
    }

    private readonly record struct Flat(string Id, Vector2 Center, Vector2 Along, Vector2 Across, float HalfLength, float HalfDepth);

    // Null: the point is in a wall, or the walls around it do not close.
    public static RoomShape? Find(IReadOnlyList<WallPull.Wall> walls, Vector3 at)
    {
        var flat = new List<Flat>();
        foreach (var w in walls)
        {
            var x = Vector3.Transform(Vector3.UnitX, w.At.Rotation); var along = new Vector2(x.X, x.Y);
            if (along.LengthSquared() < .5f) continue;
            along = Vector2.Normalize(along); var across = new Vector2(-along.Y, along.X);
            var scale = Vector3.Abs(w.At.Scale);
            var center = new Vector2(w.At.Position.X, w.At.Position.Y) + along * (w.Start + w.Length / 2) * scale.X + across * (w.Back + w.Front) / 2 * scale.Y;
            flat.Add(new(w.Id, center, along, across, w.Length / 2 * scale.X, MathF.Max(.03f, (w.Front - w.Back) / 2 * scale.Y)));
        }
        if (flat.Count == 0) return null;
        static Vector2 Reach(Flat f, float more) => Vector2.Abs(f.Along) * (f.HalfLength + more) + Vector2.Abs(f.Across) * (f.HalfDepth + more);
        var low = flat.Select(f => f.Center - Reach(f, Margin)).Aggregate(Vector2.Min); var high = flat.Select(f => f.Center + Reach(f, Margin)).Aggregate(Vector2.Max);
        int width = (int)MathF.Ceiling((high.X - low.X) / Step), depth = (int)MathF.Ceiling((high.Y - low.Y) / Step);
        if ((long)width * depth > 6_000_000) return null;
        var plan = new Cell[width * depth];
        Vector2 Middle(int i, int j) => low + new Vector2(i + .5f, j + .5f) * Step;
        void Each(Flat f, float ends, float faces, Action<int, Vector2> seen)
        {
            var reach = Vector2.Abs(f.Along) * (f.HalfLength + MathF.Max(ends, 0)) + Vector2.Abs(f.Across) * (f.HalfDepth + faces);
            for (int j = Math.Max(0, (int)((f.Center.Y - reach.Y - low.Y) / Step)); j <= Math.Min(depth - 1, (int)((f.Center.Y + reach.Y - low.Y) / Step)); j++)
            for (int i = Math.Max(0, (int)((f.Center.X - reach.X - low.X) / Step)); i <= Math.Min(width - 1, (int)((f.Center.X + reach.X - low.X) / Step)); i++)
            {
                var from = Middle(i, j) - f.Center; var own = new Vector2(Vector2.Dot(from, f.Along), Vector2.Dot(from, f.Across));
                if (MathF.Abs(own.X) <= f.HalfLength + ends && MathF.Abs(own.Y) <= f.HalfDepth + faces) seen(j * width + i, own);
            }
        }
        foreach (var f in flat) Each(f, Seam, Face, (cell, _) => plan[cell] = Cell.Wall);
        var open = new Stack<int>();
        void Fill(int from, Cell with)
        {
            if (plan[from] != Cell.Free) return;
            plan[from] = with; open.Push(from);
            while (open.TryPop(out int c))
            {
                int i = c % width, j = c / width;
                void Go(int x, int y) { if (x >= 0 && y >= 0 && x < width && y < depth && plan[y * width + x] == Cell.Free) { plan[y * width + x] = with; open.Push(y * width + x); } }
                Go(i - 1, j); Go(i + 1, j); Go(i, j - 1); Go(i, j + 1);
            }
        }
        for (int i = 0; i < width; i++) { Fill(i, Cell.Outside); Fill((depth - 1) * width + i, Cell.Outside); }
        for (int j = 0; j < depth; j++) { Fill(j * width, Cell.Outside); Fill(j * width + width - 1, Cell.Outside); }
        int a = (int)MathF.Floor((at.X - low.X) / Step), b = (int)MathF.Floor((at.Y - low.Y) / Step);
        if (a < 0 || b < 0 || a >= width || b >= depth || plan[b * width + a] != Cell.Free) return null;
        Fill(b * width + a, Cell.Room);

        // Beside each wall, short of its ends: whether this room is there, and whether another is.
        var sides = new List<string>(); var shared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in flat)
        {
            var own = new HashSet<int>(); var others = new HashSet<int>();
            Each(f, -MathF.Min(.1f, f.HalfLength / 2), Face + .25f, (cell, where) =>
            {
                if (plan[cell] == Cell.Room) own.Add((int)MathF.Floor(where.X / Step)); else if (plan[cell] == Cell.Free) others.Add((int)MathF.Floor(where.X / Step));
            });
            if (own.Count * Step < MathF.Min(Contact, f.HalfLength)) continue;
            sides.Add(f.Id);
            if (others.Count * Step >= Contact) shared.Add(f.Id);
        }
        var cells = Enumerable.Range(0, plan.Length).Where(c => plan[c] == Cell.Room).ToArray();
        var min = new Vector2(cells.Min(c => c % width), cells.Min(c => c / width)); var max = new Vector2(cells.Max(c => c % width) + 1, cells.Max(c => c / width) + 1);
        // The cell nearest the middle that has room around it; of an L, in its arm.
        var middle = Vector2.Zero; foreach (int c in cells) middle += new Vector2(c % width, c / width); middle /= cells.Length;
        bool Clear(int c) { int i = c % width, j = c / width; for (int y = -2; y <= 2; y++) for (int x = -2; x <= 2; x++) if (i + x < 0 || j + y < 0 || i + x >= width || j + y >= depth || plan[(j + y) * width + i + x] != Cell.Room) return false; return true; }
        int inside = cells.OrderBy(c => Vector2.DistanceSquared(new(c % width, c / width), middle)).Take(4000).FirstOrDefault(Clear, cells[0]);
        return new(plan, width, depth, low) { Walls = sides, Shared = shared, Min = low + min * Step - new Vector2(Face), Max = low + max * Step + new Vector2(Face), Inside = Middle(inside % width, inside / width), Area = cells.Length * Step * Step };
    }
}
