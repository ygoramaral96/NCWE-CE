// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core;

public sealed record LightGradient(Vector3 Bottom, Vector3 Top, float AdditiveAlphaBlend, float LerpGradient, float Multiplier, float MinProximityAlpha, float MaxProximityAlpha, float GroundPosition, float TopPosition, float GradientDirection, float RoundGradientPosition, float RoundGradientScale, float DistanceToSurface)
{
	public const string MeshPath = "base\\fx\\environment\\lights_env\\fx_light_gradient.mesh";

	public const string CyberspaceMeshPath = "base\\fx\\environment\\lights_env\\fx_light_gradient_cyberspace.mesh";

	public static readonly ulong MeshHash = CustomMeshInfo.Fnv1a64("base\\fx\\environment\\lights_env\\fx_light_gradient.mesh");

	public static readonly ulong CyberspaceMeshHash = CustomMeshInfo.Fnv1a64("base\\fx\\environment\\lights_env\\fx_light_gradient_cyberspace.mesh");

	public static bool IsMesh(ulong hash)
	{
		if (hash != MeshHash)
		{
			return hash == CyberspaceMeshHash;
		}
		return true;
	}

	public static bool IsMesh(string? path)
	{
		if (path != null)
		{
			if (!path.Equals("base\\fx\\environment\\lights_env\\fx_light_gradient.mesh", StringComparison.OrdinalIgnoreCase))
			{
				return path.Equals("base\\fx\\environment\\lights_env\\fx_light_gradient_cyberspace.mesh", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		return false;
	}
}
