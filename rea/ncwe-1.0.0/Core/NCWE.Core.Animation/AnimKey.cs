using System.Numerics;

namespace NCWE.Core.Animation;

public sealed record AnimKey(string Bone, float Time, Vector3 Rotation, Vector3 Move = default(Vector3));
