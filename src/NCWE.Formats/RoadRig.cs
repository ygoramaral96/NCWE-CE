// SPDX-License-Identifier: GPL-3.0-only
using System;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record RoadRig(int Bones, float Spacing)
{
	public bool Cable { get; init; }

	public float Thickness { get; init; } = 1f;

	public float Length => Spacing * (float)(Bones - 1);

	public static RoadRig? Of(CMesh mesh)
	{
		int count = mesh.BoneNames.Count;
		if (count < 2 || mesh.BoneRigMatrices.Count != count)
		{
			return null;
		}
		return RoadPieceRig(mesh, count) ?? CableRig(mesh, count);
	}

	private static RoadRig? RoadPieceRig(CMesh mesh, int count)
	{
		float num = 0f - (float)mesh.BoneRigMatrices[1].W.Y;
		if (!(num > 0.1f))
		{
			return null;
		}
		for (int i = 0; i < count; i++)
		{
			if (mesh.BoneNames[i].ToString() != "RoadBone" + i)
			{
				return null;
			}
			Vector4 w = mesh.BoneRigMatrices[i].W;
			if (Math.Abs(0f - (float)w.Y - num * (float)i) > 0.02f || Math.Abs(w.X) > 0.02f || Math.Abs(w.Z) > 0.02f)
			{
				return null;
			}
		}
		return new RoadRig(count, num);
	}

	private static RoadRig? CableRig(CMesh mesh, int count)
	{
		float num = mesh.BoneRigMatrices[0].X.X;
		if (!(num < -0.1f))
		{
			return null;
		}
		float num2 = (float)mesh.BoneRigMatrices[1].W.X / num;
		if (!(num2 > 0.1f))
		{
			return null;
		}
		for (int i = 0; i < count; i++)
		{
			if (mesh.BoneNames[i].ToString() != "joint" + (i + 1))
			{
				return null;
			}
			CMatrix cMatrix = mesh.BoneRigMatrices[i];
			if (Math.Abs((float)cMatrix.X.X - num) > 0.001f || Math.Abs((float)cMatrix.W.X / num - num2 * (float)i) > 0.02f * num2 || Math.Abs(cMatrix.W.Y) > 0.02f || Math.Abs(cMatrix.W.Z) > 0.02f)
			{
				return null;
			}
			if (Math.Abs((float)cMatrix.Y.Z + num) > 0.001f || Math.Abs((float)cMatrix.Z.Y + num) > 0.001f || Math.Abs(cMatrix.Y.Y) > 0.001f || Math.Abs(cMatrix.Z.Z) > 0.001f)
			{
				return null;
			}
		}
		return new RoadRig(count, num2)
		{
			Cable = true,
			Thickness = 0f - num
		};
	}
}
