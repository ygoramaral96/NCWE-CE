// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;

namespace NCWE.Core;

public sealed record WorkspotSettings
{
	public WorkspotBody Body { get; init; }

	public bool Infinite { get; init; } = true;

	public bool Static { get; init; } = true;

	public bool Enabled { get; init; } = true;

	public bool SnapToGround { get; init; } = true;

	public bool DisableBumps { get; init; }

	public ImmutableArray<string> Markings { get; init; } = ImmutableArray<string>.Empty;

	public string MasterSpotId { get; init; } = "";

	public string MasterNodeRef { get; init; } = "";

	public bool EnabledWhenMasterOccupied { get; init; }

	public string LookAtNodeRef { get; init; } = "";

	public bool UseClippingSpace { get; init; }

	public float ClippingSpaceOrientation { get; init; }

	public float ClippingSpaceRange { get; init; }

	public bool UseCrowdWhitelist { get; init; }

	public bool UseCrowdBlacklist { get; init; }

	public ImmutableArray<string> CrowdWhitelist { get; init; } = ImmutableArray<string>.Empty;

	public ImmutableArray<string> CrowdBlacklist { get; init; } = ImmutableArray<string>.Empty;

	public WorkspotSettings Validated()
	{
		if (!Enum.IsDefined(Body))
		{
			throw new InvalidDataException("Unknown workspot body type.");
		}
		PopulationRules.Reference(MasterNodeRef);
		PopulationRules.Reference(LookAtNodeRef);
		if (MasterSpotId.Length > 0 && MasterNodeRef.Length > 0)
		{
			throw new InvalidDataException("Choose either a master workspot or an external master NodeRef.");
		}
		if (!float.IsFinite(ClippingSpaceOrientation) || !float.IsFinite(ClippingSpaceRange) || ClippingSpaceRange < 0f || ClippingSpaceRange > 1000f)
		{
			throw new InvalidDataException("Workspot clipping range must be between 0 and 1,000 m and its angle finite.");
		}
		return this with
		{
			Markings = PopulationRules.Names(Markings),
			CrowdWhitelist = PopulationRules.Names(CrowdWhitelist),
			CrowdBlacklist = PopulationRules.Names(CrowdBlacklist)
		};
	}
}
