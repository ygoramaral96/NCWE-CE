// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.Lights;

// What is wrong with the light of a room that was read (RoomSurvey): a wall its probes do not reach, a probe
// that lights the room next door, probes that leave a gap between them, a game light without shadows that
// shines in through the walls, a volume of indirect light that ends in the middle of the room. Advice only: nothing is changed, and the game's lights are never touched.
public static class RoomLightChecks
{
    public enum Problem { NoProbe, WallOutside, Gap, NextRoom, GameLight, IndirectEnds, IndirectTwice }

    // Scale: half of the probe's box. Edge: the share of it lit in full; the light fades out from there.
    public sealed record Probe(string Id, string Name, PlacementTransform Transform, Vector3 Edge)
    {
        // How far a point is out of what the probe lights in full, metres (0 or less: in it).
        public float Outside(Vector3 point)
        {
            var local = Vector3.Abs(Vector3.Transform(point - Transform.Position, Quaternion.Conjugate(Transform.Rotation))) - Vector3.Abs(Transform.Scale) * Edge;
            return MathF.Max(local.X, MathF.Max(local.Y, local.Z));
        }
    }

    // Cone: the full angle of a spot, degrees; null, all around. OneSided: a panel that shines from its front only.
    public sealed record Light(string Id, string Name, Vector3 Position, Quaternion Rotation, float Radius, float? Cone, bool Shadows, float Candela = 100 / (4 * MathF.PI), bool OneSided = false);

    // Lux: how much of a light falls where it lights the room most, by the preview's formula: good to compare
    // two lights, not the game's own number.
    public sealed record Shine(string Id, string Name, Vector3 At, float Lux);

    // Amount: metres (how far out, how far in, how wide; GameLight: lux; IndirectEnds,
    // IndirectTwice: m² of the room without its light, with it twice). Subject: the probe, the light or the volume; Side: the
    // wall. Lights: every game light that reaches in, the strongest first (Subject).
    public sealed record Finding(Problem Problem, Vector3 At, float Amount, string? Subject = null, string? Name = null, int? Side = null)
    {
        public ImmutableArray<Shine> Lights { get; init; } = [];
        // The ones that count beside the strongest.
        public IEnumerable<Shine> Strong => Lights.Where(l => l.Lux >= Lights[0].Lux * .1f);
    }

    // Less than this is only the first of the fade.
    public const float Tolerance = .02f;
    private const float Step = .5f, Skin = .01f, Baseboard = .15f;
    // Behind the side of a post there is no other room.
    private const float Post = .9f;

    public static ImmutableArray<Finding> Run(RoomSurvey room, IEnumerable<Probe> probes, IEnumerable<Light> gameLights, IEnumerable<IndirectVolume>? indirect = null)
    {
        var found = ImmutableArray.CreateBuilder<Finding>();
        float middle = (room.Floor + room.Ceiling) / 2;
        float[] heights = [room.Floor + Baseboard, middle, room.Ceiling - Baseboard];
        var near = probes.Where(p => Reaches(p, room)).OrderBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        // The room's own: the ones that stand in it. The neighbour's may lend a hand at a door, no more.
        var own = near.Where(p => room.Contains(p.Transform.Position)).ToArray();
        if (own.Length == 0) found.Add(new(Problem.NoProbe, new(Inside(room), middle), 0));
        else { Walls(room, own, heights, found); Gaps(room, own, middle, found); Next(room, own, heights, found); }
        var grid = Grid(room).ToArray();
        var shines = gameLights.Where(l => !l.Shadows && !room.Contains(l.Position)).Select(l => Reached(room, l, grid, heights)).OfType<Shine>()
            .OrderByDescending(s => s.Lux).ThenBy(s => s.Id, StringComparer.Ordinal).ToImmutableArray();
        if (shines.Length > 0) found.Add(new(Problem.GameLight, shines[0].At, shines[0].Lux, shines[0].Id, shines[0].Name) { Lights = shines });
        if (indirect is not null) Indirect(room, [.. indirect.Where(v => v.Light.Interior)], grid, heights, found);
        return found.ToImmutable();
    }

    // Less than this at the foot of a wall is no line anyone sees.
    private const float LeastFloor = .25f;

    // A room half in a volume of indirect light shows a straight line where it ends; one the project put over
    // another lights the place twice. Rooms in none are left as they are: that may be meant.
    private static void Indirect(RoomSurvey room, IndirectVolume[] volumes, Vector2[] grid, float[] heights, ImmutableArray<Finding>.Builder found)
    {
        volumes = [.. volumes.Where(v => v.Max.Z > room.Floor && v.Min.Z < room.Ceiling)]; if (volumes.Length == 0 || grid.Length == 0) return;
        float cell = room.Area / grid.Length; (float Z, Vector2[] In, Vector2[] Out)? worst = null; (int Count, Vector3 At, IndirectVolume Own)? twice = null; bool any = false;
        var held = new Dictionary<IndirectVolume, int>();
        foreach (float z in heights)
        {
            var around = grid.Select(p => (At: p, In: volumes.Where(v => v.Contains(new(p, z))).ToArray())).ToArray();
            foreach (var v in around.SelectMany(a => a.In)) held[v] = held.GetValueOrDefault(v) + 1;
            var lit = around.Where(a => a.In.Length > 0).Select(a => a.At).ToArray(); var dark = around.Where(a => a.In.Length == 0).Select(a => a.At).ToArray();
            any |= lit.Length > 0; if (dark.Length > (worst?.Out.Length ?? 0)) worst = (z, lit, dark);
            var over = around.Where(a => a.In.Length > 1 && a.In.Any(v => v.Own)).ToArray();
            if (over.Length > (twice?.Count ?? 0)) twice = (over.Length, new(over[over.Length / 2].At, z), over[0].In.First(v => v.Own));
        }
        if (any && worst is { } w && w.Out.Length * cell >= LeastFloor)
        {
            // Where the light stops; at a height it does not reach at all, the middle of the room.
            var most = held.OrderByDescending(h => h.Value).ThenBy(h => h.Key.Id, StringComparer.Ordinal).First().Key;
            var at = w.In.Length == 0 ? Inside(room) : w.Out.MinBy(p => w.In.Min(q => Vector2.DistanceSquared(p, q)));
            found.Add(new(Problem.IndirectEnds, new(at, w.Z), w.Out.Length * cell, most.Id, most.Name));
        }
        if (twice is { } t && t.Count * cell >= LeastFloor) found.Add(new(Problem.IndirectTwice, t.At, t.Count * cell, t.Own.Id, t.Own.Name));
    }

    // A wall out of a probe's box, or in its fading edge, takes the light of the open sky and shines in a dark room.
    private static void Walls(RoomSurvey room, Probe[] own, float[] heights, ImmutableArray<Finding>.Builder found)
    {
        for (int i = 0; i < room.Sides.Count; i++)
        {
            var side = room.Sides[i]; Finding? worst = null;
            foreach (var along in Along(side))
                foreach (float z in heights)
                {
                    if (Open(room, i, along, z)) continue;
                    var at = new Vector3(side.A + side.Along * along - side.Outward * Skin, z); float outside = own.Min(p => p.Outside(at));
                    if (outside > Tolerance && outside > (worst?.Amount ?? 0)) worst = new(Problem.WallOutside, at, outside, Side: i);
                }
            if (worst is not null) found.Add(worst);
        }
    }

    // Two probes of a room that do not meet: a strip between them that neither lights.
    private static void Gaps(RoomSurvey room, Probe[] own, float z, ImmutableArray<Finding>.Builder found)
    {
        if (own.Length < 2) return;
        var worst = new Dictionary<(string, string), Finding>();
        foreach (var p in Grid(room))
        {
            var at = new Vector3(p, z); var nearest = own.Select(o => (Probe: o, Out: o.Outside(at))).OrderBy(x => x.Out).Take(2).ToArray();
            if (nearest[0].Out <= Tolerance) continue;
            // Between the two, not past the end of one: that is a wall's problem.
            var (a, b) = (nearest[0].Probe, nearest[1].Probe); if (string.CompareOrdinal(a.Id, b.Id) > 0) (a, b) = (b, a);
            Vector2 from = Flat(a.Transform.Position), way = Flat(b.Transform.Position) - from; float length = way.Length();
            if (length < .01f || Vector2.Dot(p - from, way) / (length * length) is <= 0 or >= 1) continue;
            float wide = nearest[0].Out + nearest[1].Out; var pair = (a.Id, b.Id);
            if (!worst.TryGetValue(pair, out var known) || wide < known.Amount) worst[pair] = new(Problem.Gap, at, wide, a.Id, a.Name + " / " + b.Name);
        }
        found.AddRange(worst.OrderBy(w => w.Key.Item1, StringComparer.Ordinal).ThenBy(w => w.Key.Item2, StringComparer.Ordinal).Select(w => w.Value));
    }

    // Past the wall's far face there is another room: what the probe lights there is not its own.
    private static void Next(RoomSurvey room, Probe[] own, float[] heights, ImmutableArray<Finding>.Builder found)
    {
        foreach (var probe in own)
        {
            Finding? worst = null;
            for (int i = 0; i < room.Sides.Count; i++)
            {
                var side = room.Sides[i]; if (side.Beyond != RoomBeyond.Indoors || side.Length < Post || side.Thickness is not { } thick) continue;
                foreach (var along in Along(side))
                {
                    Vector2 face = side.A + side.Along * along + side.Outward * (thick + Skin);
                    // An L: past this wall may be the same room again.
                    if (room.Contains(face)) continue;
                    foreach (float z in heights)
                    {
                        if (Open(room, i, along, z)) continue;
                        float into = -probe.Outside(new(face, z));
                        if (into > Tolerance && into > (worst?.Amount ?? 0)) worst = new(Problem.NextRoom, new(face, z), into, probe.Id, probe.Name, i);
                    }
                }
            }
            if (worst is not null) found.Add(worst);
        }
    }

    // Without shadows a light goes through walls, floors and ceilings. Where it lights the room most, on the
    // surface it falls on: one under the floor does not light the floor.
    private static Shine? Reached(RoomSurvey room, Light light, Vector2[] grid, float[] heights)
    {
        if (light.Radius <= 0) return null;
        // The game's lights shine along their +Y.
        var forward = Vector3.Transform(Vector3.UnitY, light.Rotation); float cos = light.Cone is { } cone && cone < 360 ? MathF.Cos(cone / 2 * MathF.PI / 180) : -1;
        Shine? best = null;
        void Look(Vector3 at, Vector3 normal)
        {
            var way = light.Position - at; float far = MathF.Max(way.Length(), .05f); if (far >= light.Radius) return;
            way /= far; float facing = Vector3.Dot(way, normal), front = -Vector3.Dot(way, forward);
            if (facing <= 0 || front < cos || light.OneSided && front <= 0) return;
            float window = 1 - MathF.Pow(far / light.Radius, 4), lux = light.Candela * window * window / (far * far) * facing * (light.OneSided ? front : 1);
            if (lux > (best?.Lux ?? 0)) best = new(light.Id, light.Name, at, lux);
        }
        foreach (var p in grid) { Look(new(p, room.Floor), Vector3.UnitZ); Look(new(p, room.Ceiling), -Vector3.UnitZ); }
        for (int i = 0; i < room.Sides.Count; i++)
            foreach (var along in Along(room.Sides[i]))
                foreach (float z in heights)
                    if (!Open(room, i, along, z)) Look(new(room.Sides[i].A + room.Sides[i].Along * along - room.Sides[i].Outward * Skin, z), new(-room.Sides[i].Outward, 0));
        return best;
    }

    // --- Points ---------------------------------------------------------------------------------------------

    private static Vector2 Flat(Vector3 p) => new(p.X, p.Y);

    private static bool Reaches(Probe probe, RoomSurvey room)
    {
        float reach = probe.Transform.Scale.Length(); var at = probe.Transform.Position;
        return at.Z + reach > room.Floor && at.Z - reach < room.Ceiling && (room.Contains(Flat(at)) || room.Sides.Any(s => Vector2.Distance(Nearest(s, Flat(at)), Flat(at)) < reach));
    }

    private static Vector2 Nearest(RoomSurvey.Side side, Vector2 p) => side.A + side.Along * Math.Clamp(Vector2.Dot(p - side.A, side.Along), 0, side.Length);

    private static bool Open(RoomSurvey room, int side, float along, float z) =>
        room.Openings.Any(o => o.Side == side && along > o.From - .05f && along < o.To + .05f && z > o.Bottom - .05f && z < o.Top + .05f);

    // Clear of the corners: there the next wall stands.
    private static IEnumerable<float> Along(RoomSurvey.Side side)
    {
        float clear = MathF.Min(.05f, side.Length / 4), span = side.Length - 2 * clear; int steps = Math.Max(1, (int)MathF.Ceiling(span / Step));
        for (int i = 0; i <= steps; i++) yield return clear + span * i / steps;
    }

    internal static IEnumerable<Vector2> Grid(RoomSurvey room)
    {
        Vector2 low = new(room.Sides.Min(s => s.A.X), room.Sides.Min(s => s.A.Y)), high = new(room.Sides.Max(s => s.A.X), room.Sides.Max(s => s.A.Y));
        // A long room does not cost more than a small one.
        float step = MathF.Max(.25f, MathF.Sqrt((high.X - low.X) * (high.Y - low.Y) / 4000));
        for (float x = low.X + step / 2; x < high.X; x += step)
            for (float y = low.Y + step / 2; y < high.Y; y += step)
                if (room.Contains(new Vector2(x, y))) yield return new(x, y);
    }

    // A point in the room, whatever its shape: the nearest to the middle that is in it.
    private static Vector2 Inside(RoomSurvey room)
    {
        var middle = room.Sides.Aggregate(Vector2.Zero, (s, side) => s + side.A) / room.Sides.Count;
        return room.Contains(middle) ? middle : Grid(room).DefaultIfEmpty(middle).MinBy(p => Vector2.DistanceSquared(p, middle));
    }
}
