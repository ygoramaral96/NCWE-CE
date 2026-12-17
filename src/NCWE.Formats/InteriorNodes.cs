// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public static class InteriorNodes
{
	private static readonly Dictionary<string, (string RoomTone, string Reverb)> PresetValues = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
	{
		["amb_area_int_default_corridors"] = ("amb_int_roomtone_staircase_01_start", "revb_interior_room_medium"),
		["amb_area_int_default_elevator"] = ("amb_int_roomtone_office_small_03_aircon_quiet", "revb_interior_default_small"),
		["amb_area_int_default_office_big"] = ("amb_int_roomtone_office_big_01_aircon", "revb_interior_room_medium"),
		["amb_area_int_default_office_medium"] = ("amb_int_roomtone_office_med_01_aircon", "revb_interior_room_medium"),
		["amb_area_int_default_office_small"] = ("amb_int_roomtone_office_small_02_aircon_low", "revb_interior_default_small"),
		["amb_area_int_default_room_medium"] = ("amb_int_roomtone_appartment_med_warm_02", "revb_interior_room_medium"),
		["amb_area_int_default_room_small"] = ("amb_int_roomtone_appartment_med_warm_03", "revb_interior_room_medium"),
		["amb_area_int_default_staircase"] = ("amb_int_roomtone_staircase_02", "revb_interior_megabuilding_corridors_large"),
		["amb_area_int_default_staircase_busy"] = ("amb_int_roomtone_staircase_04_busy", "revb_interior_megabuilding_corridors_large"),
		["amb_area_int_default_staircase_04_busy"] = ("amb_int_roomtone_staircase_04_busy", "revb_interior_megabuilding_corridors_large"),
		["amb_area_int_default_staircase_with_elevator"] = ("amb_int_roomtone_staircase_05_busy_far_elevator", "revb_interior_megabuilding_corridors_large")
	};

	public const string FallbackReverb = "revb_interior_default";

	public static (string RoomTone, string Reverb) Heard(InteriorSettings s)
	{
		PresetValues.TryGetValue(s.Preset, out (string, string) value);
		return (RoomTone: (s.RoomTone.Length > 0) ? s.RoomTone : (value.Item1 ?? ""), Reverb: (s.Reverb.Length > 0) ? s.Reverb : (value.Item2 ?? "revb_interior_default"));
	}

	public static IEnumerable<PreparedNode> Create(AuthoredElement element)
	{
		InteriorSettings settings = element.Properties.Interior ?? throw new InvalidDataException(element.Name + " is not an interior zone.");
		PlacementTransform placementTransform = element.Transform.Validated();
		System.Numerics.Vector3 vector = System.Numerics.Vector3.Abs(placementTransform.Scale);
		System.Numerics.Vector3 vector2 = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ, placementTransform.Rotation);
		System.Numerics.Vector3 position = placementTransform.Position + vector2 * (vector.Z / 2f);
		PlacementTransform box = new PlacementTransform(position, placementTransform.Rotation, vector);
		Bounds3 bounds = Bounds3.From(from i in Enumerable.Range(0, 8)
			select System.Numerics.Vector3.Transform(new System.Numerics.Vector3(((i & 1) == 0) ? (-0.5f) : 0.5f, ((i & 2) == 0) ? (-0.5f) : 0.5f, ((i & 4) == 0) ? (-0.5f) : 0.5f), box.GameMatrix));
		PlacementTransform area = placementTransform with
		{
			Scale = vector / 2f
		};
		foreach (var item2 in InteriorSettings.Parts(settings))
		{
			string item = item2.Part;
			yield return (item == "sound") ? new PreparedNode(element.Id + ":sound", Ambience(element.Name, settings), area, null, bounds) : ((!(item == "air")) ? new PreparedNode(element.Id + ":interior", InteriorArea(element.Name), area, null, bounds) : new PreparedNode(element.Id + ":air", Fog(element.Name, settings), box, null, bounds));
		}
	}

	public static worldAmbientAreaNode Ambience(string name, InteriorSettings s)
	{
		(string RoomTone, string Reverb) tuple = Heard(s);
		string item = tuple.RoomTone;
		string item2 = tuple.Reverb;
		audioAmbientAreaSettings audioAmbientAreaSettings2 = new audioAmbientAreaSettings
		{
			MetadataParent = ((s.Preset.Length > 0) ? ((CName)s.Preset) : CName.Empty),
			Priority = s.Priority,
			Reverb = item2,
			GroupingSettings = new audioAmbientAreaGroupingSettings
			{
				GroupingVariant = Enums.audioAmbientGroupingVariant.AllEntities,
				MaxDistance = 100f,
				GroupingVerticallimit = 3f
			},
			OuterDistance = 1f
		};
		if (item.Length > 0)
		{
			audioAmbientAreaSettings2.EventsOnActive.Add(new audioAudEventStruct
			{
				Event = item
			});
		}
		audioAmbientAreaSettings2.Parameters.Add(new audioAudParameter
		{
			Name = "amb_interior",
			Value = s.Isolation,
			EnterCurveType = Enums.audioESoundCurveType.Linear,
			EnterCurveTime = 1f,
			ExitCurveType = Enums.audioESoundCurveType.Linear,
			ExitCurveTime = 1f
		});
		audioAmbientAreaNotifier chunk = new audioAmbientAreaNotifier
		{
			Settings = new CHandle<audioAmbientAreaSettings>(audioAmbientAreaSettings2),
			ObstructionChangeTime = 0.2f,
			RolloffOverride = 1f,
			IsEnabled = true,
			IncludeChannels = Enums.TriggerChannel.TC_SoundAmbientArea
		};
		return new worldAmbientAreaNode
		{
			DebugName = name,
			IsVisibleInGame = true,
			Outline = new CHandle<AreaShapeOutline>(SquareOutline()),
			Notifiers = 
			{
				new CHandle<worldITriggerAreaNotifer>(chunk)
			}
		};
	}

	public static worldStaticFogVolumeNode Fog(string name, InteriorSettings s)
	{
		return new worldStaticFogVolumeNode
		{
			DebugName = name,
			IsVisibleInGame = true,
			Priority = (byte)8,
			Absolute = true,
			ApplyHeightFalloff = true,
			DensityFactor = s.FogDensity,
			Absorption = -1f,
			StreamingDistance = 1000f,
			AmbientScale = 1f,
			EnvColorGroup = Enums.EEnvColorGroup.ECG_Default,
			LightChannels = Enums.rendLightChannel.LC_Channel1
		};
	}

	public static worldInteriorAreaNode InteriorArea(string name)
	{
		return new worldInteriorAreaNode
		{
			DebugName = name,
			IsVisibleInGame = true,
			Outline = new CHandle<AreaShapeOutline>(SquareOutline()),
			Notifiers = 
			{
				new CHandle<worldITriggerAreaNotifer>(new worldInteriorAreaNotifier
				{
					TreatAsInterior = true,
					IsEnabled = true,
					IncludeChannels = Enums.TriggerChannel.TC_Player
				})
			}
		};
	}

	public static AreaShapeOutline SquareOutline()
	{
		return Outline(new _003C_003Ez__ReadOnlyArray<System.Numerics.Vector3>(new System.Numerics.Vector3[4]
		{
			new System.Numerics.Vector3(-1f, -1f, 0f),
			new System.Numerics.Vector3(1f, -1f, 0f),
			new System.Numerics.Vector3(1f, 1f, 0f),
			new System.Numerics.Vector3(-1f, 1f, 0f)
		}), 2f);
	}

	public static AreaShapeOutline Outline(IReadOnlyList<System.Numerics.Vector3> points, float height)
	{
		if (points.Count < 3 || !(height > 0f))
		{
			throw new InvalidDataException("An area outline needs three points and a height.");
		}
		byte[] array = new byte[4 + points.Count * 16 + 4];
		BinaryPrimitives.WriteInt32LittleEndian(array, points.Count);
		AreaShapeOutline areaShapeOutline = new AreaShapeOutline
		{
			Height = height
		};
		areaShapeOutline.Points.Clear();
		for (int i = 0; i < points.Count; i++)
		{
			System.Numerics.Vector3 vector = points[i];
			int num = 4 + i * 16;
			BinaryPrimitives.WriteSingleLittleEndian(array.AsSpan(num), vector.X);
			BinaryPrimitives.WriteSingleLittleEndian(array.AsSpan(num + 4), vector.Y);
			BinaryPrimitives.WriteSingleLittleEndian(array.AsSpan(num + 8), vector.Z);
			BinaryPrimitives.WriteSingleLittleEndian(array.AsSpan(num + 12), 1f);
			areaShapeOutline.Points.Add(new WolvenKit.RED4.Types.Vector3
			{
				X = vector.X,
				Y = vector.Y,
				Z = vector.Z
			});
		}
		BinaryPrimitives.WriteSingleLittleEndian(array.AsSpan(4 + points.Count * 16), height);
		areaShapeOutline.Buffer = array;
		return areaShapeOutline;
	}
}
