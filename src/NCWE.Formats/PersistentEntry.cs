// SPDX-License-Identifier: GPL-3.0-only
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record PersistentEntry(ulong Id, IRedType State);
