// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Puppets;

public sealed record NifSceneClip(string Id, string Animation, string Component, NifPreviewOffset Offset, float Duration, float ClipFront, float ClipEnd, float Stretch, bool RootMotion);
