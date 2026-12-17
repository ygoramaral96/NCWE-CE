// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Immutable;
using System.IO;
using System.Numerics;
using System.Text.Json.Serialization;

namespace NCWE.Core;

public sealed record AuthoredElement(string Id, string Name, ElementProperties Properties, PlacementTransform Transform)
{
	public string NodeReference { get; init; } = "";

	public SourceAnchor? Template { get; init; }

	public ulong NativePopulationId { get; init; }

	[JsonIgnore]
	public bool ReplacesNativePopulation
	{
		get
		{
			if (NativePopulationId != 0L)
			{
				SourceAnchor template = Template;
				if ((object)template != null)
				{
					return Replaces.Contains(template.ObjectId);
				}
			}
			return false;
		}
	}

	public ImmutableArray<string> Replaces { get; init; } = ImmutableArray<string>.Empty;

	public static string NewId()
	{
		return "e:" + Guid.NewGuid().ToString("N");
	}

	public AuthoredElement Validated()
	{
		if (NativePopulationId != 0L && ((object)Template == null || !PopulationRules.IsPopulation(Properties.Kind)))
		{
			throw new InvalidDataException("A native population identity needs a population source template.");
		}
		if (!Id.StartsWith("e:", StringComparison.Ordinal) || Id.Length < 4)
		{
			throw new InvalidDataException("An element needs an e: identity.");
		}
		if (string.IsNullOrWhiteSpace(Name))
		{
			throw new InvalidDataException("An element needs a name.");
		}
		ElementProperties elementProperties = Properties.Validated();
		if (elementProperties.Kind == ElementKind.ReflectionProbe && (Transform.Scale.X <= 0f || Transform.Scale.Y <= 0f || Transform.Scale.Z <= 0f))
		{
			throw new InvalidDataException("A reflection probe needs positive box extents.");
		}
		NodeReferences.Validate(NodeReference);
		if (elementProperties.Kind == ElementKind.NativeInteraction && ((object)Template != null || NodeReference.Length > 0 || Transform.Scale != Vector3.One))
		{
			throw new InvalidDataException("An NIF interaction is an unscaled workspot marker, without a game-node template or NodeRef of its own.");
		}
		if (PopulationRules.Unscaled(elementProperties.Kind) && NativePopulationId == 0L && Transform.Scale != Vector3.One)
		{
			throw new InvalidDataException("NPCs, workspots and communities can be moved and rotated, but cannot be scaled.");
		}
		if (elementProperties.Kind == ElementKind.CrowdExclusion)
		{
			Vector3 vector = elementProperties.CrowdExclusion.Shape().Size(Transform.Scale);
			if (vector.X < 0.2f || vector.Y < 0.2f || vector.Z < 0.2f || vector.X > 4000f || vector.Y > 4000f || vector.Z > 4000f)
			{
				throw new InvalidDataException("A crowd exclusion area is between 0.2 and 4,000 m a side.");
			}
		}
		if (elementProperties.Kind == ElementKind.Sound && (object)Template == null)
		{
			throw new InvalidDataException("A sound emitter is created from an existing one (its audio settings are copied).");
		}
		if (elementProperties.Kind == ElementKind.CustomSound && (object)Template != null)
		{
			throw new InvalidDataException("A custom sound is not a copy of a game node.");
		}
		if (elementProperties.Kind == ElementKind.Interior)
		{
			if ((object)Template != null)
			{
				throw new InvalidDataException("An interior zone is not a copy of a game node.");
			}
			Vector3 scale = Transform.Scale;
			if (!(scale.X >= 0.2f) || !(scale.Y >= 0.2f) || !(scale.Z >= 0.2f) || scale.X > 2000f || scale.Y > 2000f || scale.Z > 2000f)
			{
				throw new InvalidDataException("An interior zone is a box between 0.2 and 2,000 m a side.");
			}
		}
		if (elementProperties.Kind == ElementKind.Zone)
		{
			ZoneSettings zone = elementProperties.Zone;
			Vector3 vector2 = zone.Size(Transform.Scale);
			if (!(vector2.X >= 0.2f) || !(vector2.Y >= 0.2f) || !(vector2.Z >= 0.2f) || vector2.X > 4000f || vector2.Y > 4000f || vector2.Z > 4000f)
			{
				throw new InvalidDataException("A zone is between 0.2 and 4,000 m a side.");
			}
			SourceAnchor template = Template;
			if ((object)template != null && !ZoneSettings.NodeTypes.Contains(template.NodeType))
			{
				throw new InvalidDataException("The template node is not a zone.");
			}
			SourceAnchor template2 = Template;
			bool flag = (object)template2 != null;
			if (flag)
			{
				bool flag2 = zone.Kind == ZoneKind.Security;
				string nodeType = template2.NodeType;
				bool flag3 = ((nodeType == "worldDeviceNode" || nodeType == "worldEntityNode") ? true : false);
				flag = flag2 != flag3;
			}
			if (flag)
			{
				throw new InvalidDataException("A copied zone keeps its kind: a security area stays one, an area node stays one.");
			}
		}
		else
		{
			SourceAnchor template3 = Template;
			bool flag = (object)template3 != null && template3.NodeType != elementProperties.NodeType();
			if (flag)
			{
				ElementKind kind = elementProperties.Kind;
				bool flag3 = (uint)(kind - 5) <= 1u;
				flag = !flag3 || !(template3.NodeType == "worldDeviceNode");
			}
			if (flag && (elementProperties.Kind != ElementKind.Community || !(template3.NodeType == "worldCompiledCommunityAreaNode")))
			{
				throw new InvalidDataException("The template node is not of the element's type.");
			}
		}
		return this with
		{
			Properties = elementProperties,
			Transform = Transform.Validated(),
			Replaces = (Replaces.IsDefault ? ImmutableArray<string>.Empty : Replaces)
		};
	}
}
