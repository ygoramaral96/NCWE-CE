// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;

namespace NCWE.Core.Lights
{
    // A probe or a zone as it was made for a room. One that stands otherwise since was changed by hand, and is left alone.
    public sealed record RoomPart(string Id, PlacementTransform At, Vector3 Edge)
    {
        public bool Holds(AuthoredElement e) => RoomFollow.Same(e.Transform, At, .002f) && (e.Properties.Probe is not { } probe || Vector3.Distance(probe.EdgeScale, Edge) < .001f);
    }

    // What the room was read as when its probes and zone were made.
    public sealed record RoomSeen(RoomLightKind Kind, float Area);

    // AsItWas: nothing to change. ByHand: some of what was made was changed or deleted since, so that none of it moves by itself.
    public enum RoomFollowed { AsItWas, Followed, ByHand }

    public static class RoomFollow
    {
        // How far from a room's boxes a piece may stand and still be of its walls: a kit's piece is placed by its corner.
        public const float Reach = 8;
        // Fewer pieces moved together than a room has walls are not the room.
        private const int Shell = 4;

        // The same box, its sides named as in another one near it: a room that grew longer the other way does not turn its probe.
        public static (PlacementTransform At, bool Swapped) Like(PlacementTransform at, Quaternion turn)
        {
            var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2); int best = 0; float near = -1;
            for (int i = 0; i < 4; i++) { var now = at.Rotation; for (int k = 0; k < i; k++) now *= quarter; if (MathF.Abs(Quaternion.Dot(now, turn)) is var d && d > near + 1e-4f) (best, near) = (i, d); }
            var to = at.Rotation; for (int k = 0; k < best; k++) to *= quarter; bool swapped = best % 2 == 1;
            return (at with { Rotation = Quaternion.Normalize(to), Scale = swapped ? new(at.Scale.Y, at.Scale.X, at.Scale.Z) : at.Scale }, swapped);
        }

        public static bool Same(PlacementTransform a, PlacementTransform b, float metres) => Vector3.Distance(a.Position, b.Position) <= metres && Vector3.Distance(a.Scale, b.Scale) <= metres && MathF.Abs(Quaternion.Dot(a.Rotation, b.Rotation)) > .99999f;

        // Where a room may be looked for once its walls moved: the point it is found by, then all over what was made for it.
        public static Vector3[] Places(RoomLight light)
        {
            var places = new List<Vector3> { light.At };
            if (light.Made.IsDefaultOrEmpty) return [.. places];
            var boxes = light.Made.Where(p => !light.Probes.IsDefault && light.Probes.Contains(p.Id)).Select(p => (p.At, Half: p.At.Scale)).ToArray();
            if (boxes.Length == 0) boxes = [.. light.Made.Select(p => (p.At, Half: p.At.Scale / 2))];
            foreach (var (at, half) in boxes)
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) places.Add((at.Position + Vector3.Transform(new(half.X * .6f * x, half.Y * .6f * y, 0), at.Rotation)) with { Z = light.At.Z });
            return [.. places];
        }
        public static int Held(RoomSurvey room, IEnumerable<Vector3> places) => places.Count(p => room.Contains(new Vector2(p.X, p.Y)) && p.Z > room.Floor - .3f && p.Z < room.Ceiling + .3f);

        // The move (a turn, then a shift) that took one to the other; null when it was resized.
        private readonly record struct Move(Quaternion Turn, Vector3 Shift)
        {
            public static Move? Between(PlacementTransform from, PlacementTransform to)
            {
                if (Vector3.Distance(from.Scale, to.Scale) > .001f) return null;
                var turn = Quaternion.Normalize(to.Rotation * Quaternion.Inverse(from.Rotation)); return new(turn, to.Position - Vector3.Transform(from.Position, turn));
            }
            public Vector3 Of(Vector3 p) => Vector3.Transform(p, Turn) + Shift;
            public bool Took(PlacementTransform from, PlacementTransform to) => Vector3.Distance(from.Scale, to.Scale) <= .001f && Vector3.Distance(Of(from.Position), to.Position) < .01f && MathF.Abs(Quaternion.Dot(Turn * from.Rotation, to.Rotation)) > .99999f;
        }

        // A room moved whole keeps what is known of its light: the point it is found by goes with it, and what was made
        // for it and went along still counts as made. In the same step as the move.
        public static ChangeSet Moved(ChangeSet before, ChangeSet after)
        {
            if (after.RoomLights is not { IsEmpty: false } lights || ReferenceEquals(before.Added, after.Added)) return after;
            var moved = new List<(PlacementTransform From, PlacementTransform To, bool Wall)>();
            foreach (var (id, piece) in after.Added)
                if (before.Added.TryGetValue(id, out var was) && was.Transform != piece.Transform)
                    moved.Add((was.Transform, piece.Transform, piece.Mesh.Path.Contains("wall", StringComparison.OrdinalIgnoreCase) || piece.Mesh.Path.Contains("floor", StringComparison.OrdinalIgnoreCase) || piece.Mesh.Path.Contains("facade", StringComparison.OrdinalIgnoreCase)));
            if (moved.Count < Shell || moved.FirstOrDefault(m => m.Wall) is not { Wall: true } first || Move.Between(first.From, first.To) is not { } move) return after;
            var together = moved.Where(m => move.Took(m.From, m.To)).ToArray(); if (together.Count(m => m.Wall) < Shell) return after;
            Vector2 low = new(together.Min(m => m.From.Position.X), together.Min(m => m.From.Position.Y)), high = new(together.Max(m => m.From.Position.X), together.Max(m => m.From.Position.Y));
            var next = lights;
            foreach (var (id, light) in lights)
            {
                if (before.RoomLights?.GetValueOrDefault(id) is not { } was || was.At != light.At || light.At.X < low.X || light.At.Y < low.Y || light.At.X > high.X || light.At.Y > high.Y) continue;
                // A row of furniture carried to another room is not the room.
                if (!light.Made.IsDefaultOrEmpty && light.Made.Any(p => p.At.Position is var c && (c.X < low.X || c.Y < low.Y || c.X > high.X || c.Y > high.Y))) continue;
                next = next.SetItem(id, light with
                {
                    At = move.Of(light.At),
                    Made = light.Made.IsDefault ? default : [.. light.Made.Select(p => before.Elements.TryGetValue(p.Id, out var a) && after.Elements.TryGetValue(p.Id, out var b) && p.Holds(a) && move.Took(a.Transform, b.Transform) ? p with { At = b.Transform } : p)]
                });
            }
            return ReferenceEquals(next, lights) ? after : after with { RoomLights = next };
        }

        // The rooms a step may have changed the walls of: those with something made for them by the pieces it put, moved,
        // changed or took. original: where the game has an object.
        public static ImmutableArray<string> Touched(ChangeSet before, ChangeSet after, Func<string, Vector3?> original)
        {
            var lights = (after.RoomLights ?? ImmutableDictionary<string, RoomLight>.Empty).Values.Where(l => !l.Made.IsDefaultOrEmpty).ToArray(); if (lights.Length == 0) return [];
            var at = new List<Vector3>();
            void Pieces<T>(ImmutableDictionary<string, T> was, ImmutableDictionary<string, T> now, Func<string, T, Vector3?> where) where T : class
            {
                if (ReferenceEquals(was, now)) return;
                foreach (var (id, a) in was) if (!now.TryGetValue(id, out var b) || !ReferenceEquals(a, b) && !a.Equals(b)) { if (where(id, a) is { } p) at.Add(p); if (b is not null && where(id, b) is { } q) at.Add(q); }
                foreach (var (id, b) in now) if (!was.ContainsKey(id) && where(id, b) is { } p) at.Add(p);
            }
            Pieces(before.Added, after.Added, (_, a) => a.Transform.Position);
            Pieces(before.Elements, after.Elements, (_, e) => e.Properties.Kind == ElementKind.Door ? e.Transform.Position : null);
            // Moved away or deleted, the place it left counts too.
            Pieces(before.Modified, after.Modified, (id, m) => m.Transform?.Position ?? original(id));
            if (!ReferenceEquals(before.Modified, after.Modified)) foreach (string id in after.Modified.Keys.Where(k => !before.Modified.ContainsKey(k))) if (original(id) is { } home) at.Add(home);
            return [.. lights.Where(l => l.Made.Any(p => at.Any(a => Vector3.Distance(a, p.At.Position) <= p.At.Scale.Length() + Reach))).Select(l => l.Id).Order(StringComparer.Ordinal)];
        }
    }
}

namespace NCWE.Core
{
    public sealed partial class EditorDocument
    {
        // The walls of a room changed: what was made for it takes the boxes they ask for now, in the undo step that changed them.
        // (within: false, in one of its own). What is left as made keeps its name and its own settings; the sky and the sound follow the kind of room while they are
        // the ones it brings.
        public Lights.RoomFollowed FollowRoom(string id, Lights.RoomSurvey room, IReadOnlyList<Lights.RoomProbes.Box> boxes, IReadOnlyList<Lights.RoomProbes.Box> around, string? nearest, Func<int, string> probe, Func<int, string> zone, bool within = true)
        {
            if (ReadOnly || !RoomLights.TryGetValue(id, out var light) || light.Made.IsDefaultOrEmpty) return Lights.RoomFollowed.AsItWas;
            var elements = Project.Changes.Elements; var made = light.Made.ToDictionary(p => p.Id, StringComparer.Ordinal); var kind = light.Kind ?? room.Kind;
            var (was, area) = light.Seen is { } seen ? (light.Kind ?? seen.Kind, seen.Area) : (kind, room.Area); bool hand = false; var outliner = Project.Changes.Outliner; var parts = new List<Lights.RoomPart>();
            ImmutableArray<string> Follow(ImmutableArray<string> ids, IReadOnlyList<Lights.RoomProbes.Box> want, Func<Lights.RoomProbes.Box, PlacementTransform> place, Func<AuthoredElement?, Lights.RoomProbes.Box, int, AuthoredElement> dress)
            {
                if (ids.IsDefaultOrEmpty) return ids;
                var stand = ids.Select(i => elements.GetValueOrDefault(i)).ToArray();
                if (want.Count == 0 || stand.Any(e => e is null || !made.TryGetValue(e.Id, out var part) || !part.Holds(e)))
                {
                    // Told only when the walls ask for other boxes than the ones that were made.
                    hand |= want.Count > 0 && (want.Count != ids.Length || want.Any(b => !ids.Any(i => made.TryGetValue(i, out var part) && Lights.RoomFollow.Same(part.At, place(b), .01f)))); parts.AddRange(ids.Select(i => made.GetValueOrDefault(i)).OfType<Lights.RoomPart>()); return ids;
                }
                // Each box goes to the one that stands nearest to it.
                var left = stand.OfType<AuthoredElement>().ToList(); var next = new List<string>(); string first = left[0].Id;
                for (int i = 0; i < want.Count; i++)
                {
                    var at = place(want[i]); var old = left.MinBy(e => Vector3.DistanceSquared(e.Transform.Position, at.Position)); if (old is not null) left.Remove(old);
                    var box = want[i]; if (old is not null && Lights.RoomFollow.Like(at, old.Transform.Rotation) is { } like) { at = like.At; if (like.Swapped) box = box with { Edge = new(box.Edge.Y, box.Edge.X, box.Edge.Z) }; }
                    // A hair's breadth is no change.
                    if (old is not null && Lights.RoomFollow.Same(old.Transform, at, .01f)) at = old.Transform;
                    var item = (dress(old, box, i) with { Transform = at }).Validated(); if (item != old) elements = elements.SetItem(item.Id, item);
                    if (old is null && outliner?.EntryOf(first).Folder is { } folder) outliner = outliner.MoveObjects([item.Id], folder);
                    next.Add(item.Id); parts.Add(new(item.Id, at, item.Properties.Probe?.EdgeScale ?? Vector3.One));
                }
                elements = elements.RemoveRange(left.Select(e => e.Id)); return [.. next];
            }
            var look = light.Look ?? new(); bool sky = look.Preset == Lights.RoomProbePreset.ClearSky || look is { Preset: Lights.RoomProbePreset.Own, SkyScale: null };
            var probes = Follow(light.Probes, boxes, b => b.Transform, (old, box, i) =>
            {
                if (old?.Properties.Probe is not { } held) return new(AuthoredElement.NewId(), probe(i), look.Dress(kind, box.Edge, nearest), box.Transform);
                held = held with { EdgeScale = box.Edge }; if (sky && held.SkyScale == Lights.RoomProbeLook.SkyFor(was)) held = held with { SkyScale = Lights.RoomProbeLook.SkyFor(kind) };
                return old with { Properties = old.Properties with { Probe = held } };
            });
            var sound = Lights.RoomZones.Heard(kind, room.Area); InteriorSettings? heard = null;
            var zones = Follow(light.Zones, around, Lights.RoomZones.Around, (old, box, i) =>
            {
                if (old?.Properties.Interior is not { } inside) return new(AuthoredElement.NewId(), zone(i), new(ElementKind.Interior) { Interior = heard ?? sound }, Lights.RoomZones.Around(box));
                heard = inside.Preset == Lights.RoomZones.Heard(was, area).Preset ? inside with { Preset = sound.Preset } : inside;
                return heard == inside ? old : old with { Properties = old.Properties with { Interior = heard } };
            });
            if (ReferenceEquals(elements, Project.Changes.Elements)) return hand ? Lights.RoomFollowed.ByHand : Lights.RoomFollowed.AsItWas;
            Settle("Light of the room", Project.Changes with
            {
                Elements = elements, Outliner = outliner,
                RoomLights = RoomLights.SetItem(id, (light with { At = Middle(room, boxes, light.At), Probes = probes, Zones = zones, Made = [.. parts], Seen = new(room.Kind, room.Area) }).Validated())
            });
            return hand ? Lights.RoomFollowed.ByHand : Lights.RoomFollowed.Followed;

            void Settle(string name, ChangeSet after) { if (within) AmendLast(name, after); else Execute(name, after, placeNew: false); }
        }

        // Where a room is found again when a wall moves: in the middle of its largest box, if that is in the room.
        private static Vector3 Middle(Lights.RoomSurvey room, IReadOnlyList<Lights.RoomProbes.Box> boxes, Vector3 at) =>
            boxes.Count > 0 && new Vector3(boxes[0].Center.X, boxes[0].Center.Y, MathF.Min(room.Floor + 1.2f, boxes[0].Center.Z)) is var middle && room.Contains(middle) ? middle : at;

        // Whether any of what was made for a room was changed or deleted since: it does not follow the walls then.
        public bool ChangedByHand(Lights.RoomLight light) => !light.Made.IsDefaultOrEmpty && light.Made.Any(p => Project.Changes.Elements.GetValueOrDefault(p.Id) is not { } e || !p.Holds(e));

        // Into the last step that changed the project, whatever was selected after it. A step of its own when that one is
        // gone, or others in the session changed the project since.
        private void AmendLast(string name, ChangeSet after)
        {
            var over = new Stack<EditCommand>(); while (_undo.TryPeek(out var top) && top.SelectionOnly) over.Push(_undo.Pop());
            bool own = _undo.TryPeek(out var last) && ReferenceEquals(last.After, Project.Changes);
            if (own) { _undo.Pop(); _undo.Push(last! with { After = after }); }
            foreach (var step in over) _undo.Push(own ? step with { Before = after, After = after } : step);
            if (!own) { Execute(name, after, placeNew: false); return; }
            var previous = Project; Project = Project with { Changes = after }; Revision++; Sent(previous);
            Edited?.Invoke(previous, Project, last!.Name); DocumentChangeEvents.RaiseEdited(this);
        }
    }
}
