using System.Numerics;

namespace NCWE.Core.Animation;

public sealed record RigBone(string Name, int Index, int Parent, Vector3 Translation, Quaternion Rotation);
