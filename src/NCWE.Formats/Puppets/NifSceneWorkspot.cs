// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Puppets;

public sealed record NifSceneWorkspot(string Id, string Resource, NifPreviewOffset Offset, uint[] Entries);
