using System.Numerics;

namespace NCWE.Core.Animation;

public sealed record SourceBone(string Name, int Parent, Matrix4x4 Rest);
