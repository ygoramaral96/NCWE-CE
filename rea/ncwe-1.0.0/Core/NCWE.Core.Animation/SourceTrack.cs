using System.Numerics;

namespace NCWE.Core.Animation;

public sealed record SourceTrack(int Bone, Vector3[]? Translation, Quaternion[]? Rotation, Vector3[]? Scale);
