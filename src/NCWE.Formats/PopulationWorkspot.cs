// SPDX-License-Identifier: GPL-3.0-only
using System.IO;

namespace NCWE.Formats;

public sealed record PopulationWorkspot(string Path)
{
	public string Label => System.IO.Path.GetFileNameWithoutExtension(Path.Replace('\\', '/'));

	public override string ToString()
	{
		return Label;
	}
}
