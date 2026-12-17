// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core.Puppets;

namespace NCWE.Render;

public sealed record PuppetRenderInstance(PuppetModel Model, PuppetPose Pose, Matrix4x4 Transform)
{
	public float Opacity { get; init; } = 1f;

	public bool Xray { get; init; }
}
