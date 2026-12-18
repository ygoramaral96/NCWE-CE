namespace NCWE.Studio.Vfx;

public readonly record struct VfxSelection(VfxPart Part, int Emitter = -1, int Index = -1)
{
	public static readonly VfxSelection Effect = new VfxSelection(VfxPart.Effect);
}
