// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats.Puppets;

public sealed record PuppetModelSource(string Name, string[] Rigs, PuppetMeshSource[] Meshes);
