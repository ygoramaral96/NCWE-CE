// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

public sealed record ScenePlacement(string Id, string Name, MeshReference? Mesh, PlacementTransform Transform, SourcePlacement? Original, bool Deleted, bool SourceMismatch, string? Diagnostic)
{
	public bool CanEdit
	{
		get
		{
			if (!SourceMismatch)
			{
				if ((object)Original != null)
				{
					return Original.CanEdit;
				}
				return true;
			}
			return false;
		}
	}

	public AuthoredElement? Element { get; init; }

	public AuthoredCollision? AuthoredCollision { get; init; }

	public AuthoredPlacement? Added { get; init; }

	public ElementProperties? ElementProperties
	{
		get
		{
			ElementProperties? elementProperties = Element?.Properties;
			if ((object)elementProperties == null)
			{
				SourcePlacement? original = Original;
				if ((object)original == null)
				{
					return null;
				}
				elementProperties = original.Element;
			}
			return elementProperties;
		}
	}

	public bool IsCollision
	{
		get
		{
			if ((object)AuthoredCollision == null)
			{
				return Original?.IsCollisionActor ?? false;
			}
			return true;
		}
	}

	public ImmutableArray<CollisionShape> CollisionShapes => AuthoredCollision?.Shapes ?? Original?.Collision?.Shapes ?? ImmutableArray<CollisionShape>.Empty;

	public MeshOccluder? Occluder
	{
		get
		{
			MeshOccluder? meshOccluder = Added?.Occluder;
			if ((object)meshOccluder == null)
			{
				SourcePlacement? original = Original;
				if ((object)original == null)
				{
					return null;
				}
				meshOccluder = original.Occluder;
			}
			return meshOccluder;
		}
	}

	public ImmutableArray<SlotMaterial> Materials
	{
		get
		{
			ImmutableArray<SlotMaterial>? immutableArray = Added?.Materials;
			if (immutableArray.HasValue)
			{
				ImmutableArray<SlotMaterial> valueOrDefault = immutableArray.GetValueOrDefault();
				if (!valueOrDefault.IsDefault)
				{
					return valueOrDefault;
				}
			}
			return ImmutableArray<SlotMaterial>.Empty;
		}
	}
}
