// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;
using System.IO;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record MeshOccluder(string Type, int AutohideScale = 255)
{
	public static readonly ImmutableArray<string> Types = ImmutableCollectionsMarshal.AsImmutableArray(new string[6] { "Default", "None", "Detail", "MinorInterior", "MajorInterior", "Exterior" });

	public static readonly ImmutableArray<string> Descriptions = ImmutableCollectionsMarshal.AsImmutableArray(new string[6] { "Default: the mesh occludes what is behind it", "None: never hides anything", "Detail: small occluder", "Minor interior", "Major interior", "Exterior: building shell" });

	public MeshOccluder Validated()
	{
		if (!Types.Contains(Type))
		{
			throw new InvalidDataException("Unknown occluder type " + Type + ".");
		}
		int autohideScale = AutohideScale;
		if ((autohideScale < 0 || autohideScale > 255) ? true : false)
		{
			throw new InvalidDataException("The occluder autohide scale is 0 to 255.");
		}
		return this;
	}
}
