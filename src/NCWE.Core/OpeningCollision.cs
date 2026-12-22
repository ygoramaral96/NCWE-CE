// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using NCWE.Core.MeshEditing;

namespace NCWE.Core;

// A wall's collision box with its openings left out: without this a door cut in a wall of the project
// shows a way through that the player cannot take.
public static class OpeningCollision
{
    private const float Least = .01f;

    // A box that lies square in the wall's own axes; anything else is left as it is.
    public static bool IsPlain(CollisionShape shape) => shape.Kind == CollisionShapeKind.Box && MathF.Abs(shape.Rotation.W) > .99999f;

    // The boxes left of `whole` around the cuts (in the wall's mesh space); [whole] when none crosses it.
    public static ImmutableArray<CollisionShape> Around(CollisionShape whole, IEnumerable<CutBoxOp> cuts)
    {
        bool alongX = whole.Size.X >= whole.Size.Y;
        float Along(Vector3 v) => alongX ? v.X : v.Y; float Deep(Vector3 v) => alongX ? v.Y : v.X;
        Vector3 low = whole.Position - whole.Size, high = whole.Position + whole.Size;
        var holes = new List<(float Left, float Right, float Bottom, float Top)>();
        foreach (var cut in cuts)
        {
            Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
            for (int i = 0; i < 8; i++)
            {
                var corner = Coordinates.ViewToGame(cut.Center + Vector3.Transform(cut.HalfSize * new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1), cut.Rotation));
                min = Vector3.Min(min, corner); max = Vector3.Max(max, corner);
            }
            if (Deep(max) <= Deep(low) || Deep(min) >= Deep(high)) continue;
            var hole = (Left: MathF.Max(Along(min), Along(low)), Right: MathF.Min(Along(max), Along(high)), Bottom: MathF.Max(min.Z, low.Z), Top: MathF.Min(max.Z, high.Z));
            if (hole.Right - hole.Left > Least && hole.Top - hole.Bottom > Least) holes.Add(hole);
        }
        if (holes.Count == 0) return [whole];
        // Upright strips between the holes' sides; in each, what is under, between and over the holes.
        var edges = holes.SelectMany(h => new[] { h.Left, h.Right }).Append(Along(low)).Append(Along(high)).Distinct().Order().ToArray();
        var left = new List<(float Left, float Right, float Bottom, float Top)>();
        for (int i = 0; i + 1 < edges.Length; i++)
        {
            float a = edges[i], b = edges[i + 1], middle = (a + b) / 2, from = low.Z;
            if (b - a < Least) continue;
            foreach (var h in holes.Where(h => h.Left < middle && h.Right > middle).OrderBy(h => h.Bottom).Append((0, 0, high.Z, high.Z)))
            {
                if (h.Bottom - from > Least) left.Add((a, b, from, h.Bottom));
                from = MathF.Max(from, h.Top);
            }
        }
        // A wall that is all hole, or cut into more than a collision holds, keeps its box.
        if (left.Count is 0 or > 64) return [whole];
        return [.. left.Select(r =>
        {
            float along = (r.Left + r.Right) / 2, half = (r.Right - r.Left) / 2;
            return whole with
            {
                Position = alongX ? new(along, whole.Position.Y, (r.Bottom + r.Top) / 2) : new(whole.Position.X, along, (r.Bottom + r.Top) / 2),
                Size = alongX ? new(half, whole.Size.Y, (r.Top - r.Bottom) / 2) : new(whole.Size.X, half, (r.Top - r.Bottom) / 2)
            };
        })];
    }
}
