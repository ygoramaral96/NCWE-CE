// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Numerics;

namespace NCWE.Core.Fx;

public sealed class FxEmitter
{
	public string Name { get; init; } = "";

	public FxModule[] Modules { get; init; } = Array.Empty<FxModule>();

	public FxDrawer Drawer { get; init; }

	public float PivotOffset { get; init; }

	public float StretchPerVelocity { get; init; }

	public Vector3 Orientation { get; init; }

	public string[] Meshes { get; init; } = Array.Empty<string>();

	public FxMeshOrientation MeshOrientation { get; init; }

	public FxMaterial Material { get; init; } = new FxMaterial();

	public int MaxParticles { get; init; } = 100;

	public int Loops { get; init; }

	public float Duration { get; init; } = 1f;

	public float DurationLow { get; init; } = -1f;

	public float Delay { get; init; }

	public float DelayLow { get; init; } = -1f;

	public bool DelayOnce { get; init; }

	public FxValue BirthRate { get; init; } = FxValue.Zero;

	public FxBurst[] Bursts { get; init; } = Array.Empty<FxBurst>();

	public int InitialParticles { get; init; }

	public bool Local { get; init; }

	public bool SubFrameEmission { get; init; }

	public bool Sorted { get; init; }

	public float TexturesPerUnit { get; init; } = 1f;

	public bool Drawable
	{
		get
		{
			switch (Drawer)
			{
			case FxDrawer.Mesh:
				return Meshes.Length != 0 && Material.Shader == FxShader.Mesh;
			case FxDrawer.Screen:
			case FxDrawer.Beam:
			case FxDrawer.FacingBeam:
				return false;
			default:
			{
				FxShader shader = Material.Shader;
				return (uint)shader <= 1u;
			}
			}
		}
	}

	public bool Ribbon
	{
		get
		{
			FxDrawer drawer = Drawer;
			if ((uint)(drawer - 6) <= 1u)
			{
				return true;
			}
			return false;
		}
	}
}
