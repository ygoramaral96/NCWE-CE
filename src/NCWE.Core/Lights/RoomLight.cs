// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core.Lights
{
    // What a room's probes hold. ClearSky: the open sky and nothing else, let in by how much of it the room sees.
    // Game: the capture of the game's nearest probe, as strong as the game has it. Own: chosen value by value.
    public enum RoomProbePreset { ClearSky, Game, Own }

    // Capture (a .envprobe), SkyScale and Emissive: with Own; null, as ClearSky has it.
    public sealed record RoomProbeLook(RoomProbePreset Preset = RoomProbePreset.ClearSky, string? Capture = null, float? SkyScale = null, float? Emissive = null)
    {
        // Of the game's captures, one of a clear sky with nothing near it.
        public const string ClearSkyCapture = @"base\worlds\03_night_city\sectors\c_city_center\corpo_plaza\loc_arasaka_tower\loc_arasaka_towe_f3fae19e.envprobe";

        // Seen in the game to leave a room as bright as its windows make it; without one it stays dark until it has a lamp.
        public static float SkyFor(RoomLightKind kind) => kind switch { RoomLightKind.Windowed => .4f, RoomLightKind.Corridor => .3f, _ => 0 };

        // nearest: the capture of the game's nearest probe, for Game.
        public ElementProperties Dress(RoomLightKind kind, Vector3 edge, string? nearest) => new(ElementKind.ReflectionProbe)
        {
            Resource = Preset switch { RoomProbePreset.Game => nearest ?? throw new InvalidOperationException("The game has no probe near this room."), RoomProbePreset.Own => Capture ?? ClearSkyCapture, _ => ClearSkyCapture },
            Probe = new ReflectionProbeSettings
            {
                EdgeScale = edge, Priority = 50, StreamingDistance = 80, EmissiveScale = Preset == RoomProbePreset.Own ? Emissive ?? 1 : 1,
                SkyScale = Preset switch { RoomProbePreset.Game => 1, RoomProbePreset.Own => SkyScale ?? SkyFor(kind), _ => SkyFor(kind) }
            }.Validated()
        };

        public RoomProbeLook Validated()
        {
            if (!Enum.IsDefined(Preset)) throw new InvalidDataException("A room's probes hold ClearSky, Game or Own.");
            if (Preset != RoomProbePreset.Own && (Capture is not null || SkyScale is not null || Emissive is not null)) throw new InvalidDataException("Only Own takes a capture, a sky scale and an emissive scale.");
            if (Capture is { } path && !path.EndsWith(".envprobe", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A probe's capture is a .envprobe file.");
            _ = new ReflectionProbeSettings { SkyScale = SkyScale ?? 1, EmissiveScale = Emissive ?? 1 }.Validated();
            return this;
        }
    }

    // What is kept of a room's light. The room itself is not stored: it is the one around At, read again from
    // what stands there (RoomSurvey). Kind: chosen by hand; null, what the openings say.
    public sealed record RoomLight(string Id, Vector3 At, RoomLightKind? Kind = null)
    {
        // The probes made for it, and what they were given.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public ImmutableArray<string> Probes { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RoomProbeLook? Look { get; init; }
        // The interior zones made for it.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public ImmutableArray<string> Zones { get; init; }
        // Those probes and zones as they were made, and the room they were made for: they follow its walls while they stand so (RoomFollow).
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public ImmutableArray<RoomPart> Made { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RoomSeen? Seen { get; init; }
        [JsonIgnore] public bool Plain => Kind is null && Probes.IsDefaultOrEmpty && Zones.IsDefaultOrEmpty;

        public RoomLight Validated()
        {
            if (string.IsNullOrWhiteSpace(Id) || Id.Length > 64) throw new InvalidDataException("A room's light needs an identity.");
            if (!float.IsFinite(At.X) || !float.IsFinite(At.Y) || !float.IsFinite(At.Z)) throw new InvalidDataException("A room's light needs a finite position.");
            if (Kind is { } kind && !Enum.IsDefined(kind)) throw new InvalidDataException("A room is Windowed, Windowless or Corridor.");
            if (!Probes.IsDefault && Probes.Any(string.IsNullOrEmpty) || !Zones.IsDefault && Zones.Any(string.IsNullOrEmpty)) throw new InvalidDataException("A room's probe or zone needs an identity.");
            if (!Made.IsDefault) foreach (var part in Made) if (string.IsNullOrEmpty(part?.Id)) throw new InvalidDataException("What was made for a room needs an identity."); else _ = part.At.Validated();
            _ = Look?.Validated();
            return this;
        }
    }
}

namespace NCWE.Core.Lights
{
    // What to make for a room, and what of it stands there now and goes (none goes unasked).
    public sealed record RoomProbeOrder(IReadOnlyList<RoomProbes.Box> Boxes, RoomProbeLook Look, string? Nearest, IReadOnlyCollection<string> Instead, Func<int, string> Name);
    public sealed record RoomZoneOrder(IReadOnlyList<RoomProbes.Box> Boxes, InteriorSettings Settings, IReadOnlyCollection<string> Instead, Func<int, string> Name);

    public static class RoomZones
    {
        // How a room sounds before anything is chosen: by what it is and how large.
        public static InteriorSettings Heard(RoomLightKind kind, float area) => new() { Preset = kind == RoomLightKind.Corridor ? "amb_area_int_default_corridors" : area < 12 ? "amb_area_int_default_room_small" : InteriorSettings.DefaultPreset };

        // A zone where a probe's box is: into the walls to their middle, so that no strip along them is left outside.
        public static PlacementTransform Around(RoomProbes.Box box) => new(box.Center - new Vector3(0, 0, box.Half.Z), box.Transform.Rotation, box.Half * 2);
    }
}

namespace NCWE.Core
{
    public sealed partial class EditorDocument
    {
        public ImmutableDictionary<string, Lights.RoomLight> RoomLights => Project.Changes.RoomLights ?? ImmutableDictionary<string, Lights.RoomLight>.Empty;

        // The one kept for a room (of two, the first by name: everyone in a session sees the same).
        public Lights.RoomLight? RoomLightOf(Lights.RoomSurvey room) => RoomLightsOf(room).MinBy(l => l.Id, StringComparer.Ordinal);
        // Those whose point is in it; else, a wall having come over the point, those made for a good part of it.
        private Lights.RoomLight[] RoomLightsOf(Lights.RoomSurvey room) => RoomLights.Values.Where(l => room.Contains(l.At)).ToArray() is { Length: > 0 } there ? there
            : [.. RoomLights.Values.Where(l => !l.Made.IsDefaultOrEmpty && Lights.RoomFollow.Places(l) is var places && Lights.RoomFollow.Held(room, places) * 4 >= places.Length)];

        // The project's probes that stand in a room, whoever made them, and those made for it (of an L, one's middle may be outside).
        public AuthoredElement[] ProbesIn(Lights.RoomSurvey room) => Standing(room, ElementKind.ReflectionProbe, e => room.Contains(e.Transform.Position), l => l.Probes);

        // The interior zones of a room. One around the whole building has its middle in some room, and is not that room's.
        public AuthoredElement[] ZonesIn(Lights.RoomSurvey room)
        {
            Vector2 low = new(room.Sides.Min(s => s.A.X), room.Sides.Min(s => s.A.Y)), high = new(room.Sides.Max(s => s.A.X), room.Sides.Max(s => s.A.Y)); float most = (high - low).Length() + 2;
            return Standing(room, ElementKind.Interior, e => e.Transform.Scale is var size && new Vector2(size.X, size.Y).Length() <= most && size.Z <= (room.Ceiling - room.Floor) * 1.8f
                && room.Contains(e.Transform.Position + Vector3.Transform(new(0, 0, size.Z / 2), e.Transform.Rotation)), l => l.Zones);
        }

        private AuthoredElement[] Standing(Lights.RoomSurvey room, ElementKind kind, Func<AuthoredElement, bool> inside, Func<Lights.RoomLight, ImmutableArray<string>> made)
        {
            var own = RoomLightOf(room) is { } light && !made(light).IsDefault ? made(light) : [];
            return [.. Project.Changes.Elements.Values.Where(e => e.Properties.Kind == kind && (own.Contains(e.Id) || inside(e))).OrderBy(e => e.Name, StringComparer.Ordinal).ThenBy(e => e.Id, StringComparer.Ordinal)];
        }

        // Chosen by hand, or null for what the openings say. The sky in the probes made for the room follows, where it was
        // not changed since. One undo step; false when it was so already.
        public bool SetRoomLightKind(Lights.RoomSurvey room, Vector3 at, Lights.RoomLightKind? kind)
        {
            var kept = RoomLightsOf(room);
            if (kept.Length == 0 ? kind is null : kept.All(l => l.Kind == kind)) return false;
            var before = RoomLightOf(room) ?? NewRoomLight(at); var light = before with { Kind = kind }; var elements = Project.Changes.Elements;
            float was = Lights.RoomProbeLook.SkyFor(before.Kind ?? room.Kind), now = Lights.RoomProbeLook.SkyFor(kind ?? room.Kind);
            if (light.Look is null or { Preset: Lights.RoomProbePreset.ClearSky } or { Preset: Lights.RoomProbePreset.Own, SkyScale: null })
                foreach (var probe in MadeFor(light))
                    if (probe.Properties.Probe is { } held && held.SkyScale == was) elements = elements.SetItem(probe.Id, probe with { Properties = probe.Properties with { Probe = held with { SkyScale = now } } });
            Execute("Kind of room", Project.Changes with { Elements = elements, RoomLights = Keep(kept, light) }, placeNew: false);
            return true;
        }

        // The room's probes, its interior zones or both, made anew in place of the ones given. One undo step.
        public IReadOnlyList<string> SetRoomSet(Lights.RoomSurvey room, Vector3 at, Lights.RoomProbeOrder? probes, Lights.RoomZoneOrder? zones)
        {
            if ((probes?.Boxes ?? zones?.Boxes ?? []).Count == 0) throw new InvalidOperationException("No box fits this room.");
            var kept = RoomLightsOf(room); var light = RoomLightOf(room) ?? NewRoomLight(at); var kind = light.Kind ?? room.Kind;
            var elements = Project.Changes.Elements; var created = new List<string>();
            ImmutableArray<string> Put(IEnumerable<AuthoredElement> made, IReadOnlyCollection<string> instead)
            {
                var valid = made.Select(e => e.Validated()).ToArray(); elements = elements.RemoveRange(instead).AddRange(valid.Select(e => KeyValuePair.Create(e.Id, e)));
                created.AddRange(valid.Select(e => e.Id)); return [.. valid.Select(e => e.Id)];
            }
            if (probes is not null)
            {
                var look = probes.Look.Validated();
                light = light with { Look = look, Probes = Put(probes.Boxes.Select((box, i) => new AuthoredElement(AuthoredElement.NewId(), probes.Name(i), look.Dress(kind, box.Edge, probes.Nearest), box.Transform)), probes.Instead) };
            }
            if (zones is not null)
                light = light with { Zones = Put(zones.Boxes.Select((box, i) => new AuthoredElement(AuthoredElement.NewId(), zones.Name(i), new(ElementKind.Interior) { Interior = zones.Settings }, Lights.RoomZones.Around(box))), zones.Instead) };
            var gone = (probes?.Instead ?? []).Concat(zones?.Instead ?? []).ToHashSet(StringComparer.Ordinal);
            light = light with
            {
                At = Middle(room, probes?.Boxes ?? zones!.Boxes, light.At),
                Made = [.. (light.Made.IsDefault ? [] : light.Made).Where(p => !gone.Contains(p.Id)), .. created.Select(id => new Lights.RoomPart(id, elements[id].Transform, elements[id].Properties.Probe?.EdgeScale ?? Vector3.One))],
                Seen = new(room.Kind, room.Area)
            };
            Execute(zones is null ? "Probes of the room" : probes is null ? "Interior zone of the room" : "Probes and zone of the room", Project.Changes with { Elements = elements, RoomLights = Keep(kept, light) });
            return created;
        }

        // What the probes made for a room hold, their boxes as they are. One undo step; false when it has none.
        public bool SetRoomLook(Lights.RoomSurvey room, Lights.RoomProbeLook look, string? nearest)
        {
            look = look.Validated(); if (RoomLightOf(room) is not { } light || MadeFor(light).ToArray() is not { Length: > 0 } made) return false;
            var kept = RoomLightsOf(room);
            Execute("Light of the room's probes", Project.Changes with
            {
                Elements = Project.Changes.Elements.SetItems(made.Select(e => KeyValuePair.Create(e.Id, e with { Properties = look.Dress(light.Kind ?? room.Kind, (e.Properties.Probe ?? new()).EdgeScale, nearest) }))),
                RoomLights = Keep(kept, light with { Look = look })
            }, placeNew: false);
            return true;
        }

        private static Lights.RoomLight NewRoomLight(Vector3 at) => new("room-" + Guid.NewGuid().ToString("N"), at);

        // The ones deleted since are gone from it.
        private IEnumerable<AuthoredElement> MadeFor(Lights.RoomLight light) =>
            (light.Probes.IsDefault ? [] : light.Probes).Select(id => Project.Changes.Elements.GetValueOrDefault(id)).OfType<AuthoredElement>().Where(e => e.Properties.Kind == ElementKind.ReflectionProbe);

        // One for the room, or none when it says nothing.
        private ImmutableDictionary<string, Lights.RoomLight>? Keep(Lights.RoomLight[] before, Lights.RoomLight light)
        {
            var next = RoomLights.RemoveRange(before.Select(l => l.Id)); if (!light.Plain) next = next.SetItem(light.Id, light.Validated());
            return next.IsEmpty ? null : next;
        }

        private static void ValidateRoomLights(ProjectData project)
        {
            foreach (var (id, light) in project.Changes.RoomLights ?? ImmutableDictionary<string, Lights.RoomLight>.Empty)
            {
                if (light is null || id != light.Id) throw new InvalidDataException("A room's light has an invalid identity.");
                _ = light.Validated();
            }
        }
    }
}
