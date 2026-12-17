// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Core.Puppets;

public sealed record PuppetClip(string Name, string Resource, string Rig, float Duration, PuppetBoneAnimation[] Channels)
{
	public bool HasRootMotion { get; init; }

	public string[] Diagnostics { get; init; } = Array.Empty<string>();
}
