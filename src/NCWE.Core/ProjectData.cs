// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record ProjectData(int SchemaVersion, Guid Id, string Name, string ArchiveProfile, ImmutableDictionary<ulong, ResourceIdentity> Sources, ChangeSet Changes)
{
	public static ProjectData Create(string name)
	{
		return new ProjectData(1, Guid.NewGuid(), name, "vanilla-content-v1", ImmutableDictionary<ulong, ResourceIdentity>.Empty, ChangeSet.Empty);
	}
}
