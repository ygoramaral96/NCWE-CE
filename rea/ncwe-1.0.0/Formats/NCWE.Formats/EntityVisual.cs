using System.Collections.Immutable;
using NCWE.Core;

namespace NCWE.Formats;

public sealed record EntityVisual(ImmutableArray<EntityPart> Parts, string Appearance, ImmutableArray<string> Appearances, string EntityClass, DoorSettings? Door);
