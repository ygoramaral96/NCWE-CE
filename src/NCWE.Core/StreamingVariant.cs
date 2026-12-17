// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed record StreamingVariant(ulong NodeRef, uint Id, uint ParentId, string Name, uint RangeIndex, bool EnabledByDefault);
