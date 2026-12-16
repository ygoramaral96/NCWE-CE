namespace NCWE.Core.Fx;

public sealed record VfxMaterialParam(string Name, string Label, string Kind, float[] Default, string Hint = "", float Min = -10000f, float Max = 10000f);
