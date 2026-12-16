using System.Collections.Generic;

namespace NCWE.Core.Animation.Locomotion;

public sealed record LocomotionSnapshot(string State, double Phase, string? From, string? Transition, string? LastTransition, double Mix, double Weight, double NativeWeight, LocomotionSample[] Samples, IReadOnlyDictionary<string, double> Parameters, bool Suspended);
