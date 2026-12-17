// SPDX-License-Identifier: GPL-3.0-only
using System.Linq;
using System.Numerics;
using WolvenKit.RED4.Archive;
using WolvenKit.RED4.Archive.Buffer;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

public sealed record FoliagePopulation(FoliageStance[] Stances, (int Sub, int Count)[] Buckets)
{
	public static FoliagePopulation? Of(RedBaseClass? resource)
	{
		if (resource is worldFoliageCompiledResource { DataBuffer: { } dataBuffer })
		{
			RedBuffer buffer = dataBuffer.Buffer;
			if (buffer != null && buffer.Data is FoliageBuffer { Populations: var populations } foliageBuffer)
			{
				return new FoliagePopulation(populations.Select((Foliage_Class1 p) => new FoliageStance(new System.Numerics.Vector3(p.Position.X, p.Position.Y, p.Position.Z), p.Scale, System.Numerics.Quaternion.Normalize(new System.Numerics.Quaternion(p.Rotation.X, p.Rotation.Y, p.Rotation.Z, p.Rotation.W)))).ToArray(), foliageBuffer.Buckets.Select((Foliage_BucketClass b) => ((int)(uint)b.PopulationSubIndex, (int)(uint)b.PopulationCount)).ToArray());
			}
		}
		return null;
	}

	public static FoliagePopulation? Carried(CR2WFile holder, ulong hash)
	{
		foreach (ICR2WEmbeddedFile embeddedFile in holder.EmbeddedFiles)
		{
			if (embeddedFile.FileName.GetRedHash() == hash)
			{
				return Of(embeddedFile.Content);
			}
		}
		return null;
	}
}
