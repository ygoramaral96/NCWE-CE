// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record NifPlacementBundle(AuthoredPlacement[] Objects, AuthoredElement[] Elements, AuthoredCollision[] Collisions, string InteractionId);
