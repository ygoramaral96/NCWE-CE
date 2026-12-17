// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Puppets;

public sealed record PuppetBoneAnimation(string Bone, PuppetTrack<Vector3>? Translation = null, PuppetTrack<Quaternion>? Rotation = null, PuppetTrack<Vector3>? Scale = null);
