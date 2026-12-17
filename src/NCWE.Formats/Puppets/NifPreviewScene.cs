// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Puppets;

public sealed record NifPreviewScene(string Scene, NifPreviewBank[] Banks, NifSceneClip[] Clips, NifSceneWorkspot[] Workspots);
