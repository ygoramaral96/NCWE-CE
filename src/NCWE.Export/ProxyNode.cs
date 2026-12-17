// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Export;

public sealed record ProxyNode(string SectorPath, ulong SectorHash, int ExpectedNodes, int NodeIndex, string NodeType, ulong NodeRef, int UnderProxy);
