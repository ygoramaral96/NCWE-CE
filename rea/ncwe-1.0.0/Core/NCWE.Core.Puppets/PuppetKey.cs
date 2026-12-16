namespace NCWE.Core.Puppets;

public readonly record struct PuppetKey<T>(float Time, T Value) where T : struct;
