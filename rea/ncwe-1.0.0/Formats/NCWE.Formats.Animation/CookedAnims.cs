namespace NCWE.Formats.Animation;

public sealed record CookedAnims(byte[] Bytes, string Rig, int Joints, float PositionError, float RotationError, float Duration);
