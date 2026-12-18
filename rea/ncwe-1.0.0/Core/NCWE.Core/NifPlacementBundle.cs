namespace NCWE.Core;

public sealed record NifPlacementBundle(AuthoredPlacement[] Objects, AuthoredElement[] Elements, AuthoredCollision[] Collisions, string InteractionId);
