// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core.Animation.Locomotion;

public sealed record LocomotionClip(string Id, string Name, double Duration, string Animation = "", int Cycles = 1, double PhaseOffset = 0.0);
