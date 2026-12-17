// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Animation;

public sealed record CookedAnims(byte[] Bytes, string Rig, int Joints, float PositionError, float RotationError, float Duration);
