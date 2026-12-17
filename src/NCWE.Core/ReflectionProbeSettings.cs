// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record ReflectionProbeSettings
{
	public Vector3 EdgeScale { get; init; } = new Vector3(0.5f);

	public string AmbientMode { get; init; } = "eOVERRIDE_GI_AMBIENT";

	public string NeighborMode { get; init; } = "eONLY_SELF";

	public float EmissiveScale { get; init; } = 1f;

	public float StreamingDistance { get; init; } = 50f;

	public int Priority { get; init; } = 25;

	public bool AllInShadow { get; init; }

	public uint LightChannels { get; init; } = 511u;

	public uint VolumeChannels { get; init; } = 511u;

	public static readonly ImmutableArray<string> AmbientModes = ImmutableCollectionsMarshal.AsImmutableArray(new string[3] { "eNO_AMBIENT_CONTRIBUTION", "eALLOW_AMBIENT_CONTRIBUTION", "eOVERRIDE_GI_AMBIENT" });

	public static readonly ImmutableArray<string> NeighborModes = ImmutableCollectionsMarshal.AsImmutableArray(new string[4] { "eCLOSEST", "eONLY_GLOBAL", "eONLY_SELF", "eFILL_SURROUNDING" });

	public ReflectionProbeSettings Validated()
	{
		if (!float.IsFinite(EdgeScale.X) || !float.IsFinite(EdgeScale.Y) || !float.IsFinite(EdgeScale.Z) || EdgeScale.X < 0f || EdgeScale.Y < 0f || EdgeScale.Z < 0f || EdgeScale.X > 1f || EdgeScale.Y > 1f || EdgeScale.Z > 1f)
		{
			throw new InvalidDataException("Probe edge scales must be between 0 and 1.");
		}
		if (!AmbientModes.Contains(AmbientMode) || !NeighborModes.Contains(NeighborMode))
		{
			throw new InvalidDataException("Unknown reflection probe mode.");
		}
		if (!float.IsFinite(EmissiveScale) || EmissiveScale < 0f || EmissiveScale > 1000f)
		{
			throw new InvalidDataException("Probe emissive scale must be between 0 and 1,000.");
		}
		if (!float.IsFinite(StreamingDistance) || StreamingDistance <= 0f || StreamingDistance > 10000f)
		{
			throw new InvalidDataException("Probe streaming distance must be between 0 and 10,000 m.");
		}
		if (Priority < 0 || Priority > 255 || LightChannels > 4095 || VolumeChannels > 4095)
		{
			throw new InvalidDataException("Probe priority is 0 to 255; channel masks are 0 to 4095.");
		}
		return this;
	}
}
