// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;

namespace NCWE.Formats.Puppets;

public sealed record NifAnimationOption(string Id, string Animation, string Bank, string Workspot, PlacementTransform Offset, string Phase, float Duration = 0f, float ClipFront = 0f, float ClipEnd = 0f, float Stretch = 1f, bool RootMotion = true);
