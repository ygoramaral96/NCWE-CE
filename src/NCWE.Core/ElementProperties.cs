// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace NCWE.Core;

public sealed record ElementProperties(ElementKind Kind)
{
	public LightKind LightType { get; init; }

	public Vector3 Color { get; init; } = Vector3.One;

	public float Temperature { get; init; } = -1f;

	public float Intensity { get; init; } = 100f;

	public float Radius { get; init; } = 6f;

	public float InnerAngle { get; init; } = 30f;

	public float OuterAngle { get; init; } = 45f;

	public bool Shadows { get; init; }

	public string Resource { get; init; } = "";

	public string Appearance { get; init; } = "";

	public DoorSettings? Door { get; init; }

	public float Alpha { get; init; } = 1f;

	public string OccluderType { get; init; } = "Default";

	public int AutohideScale { get; init; } = 255;

	public SoundSettings? Audio { get; init; }

	public string SoundEvent { get; init; } = "";

	public InteriorSettings? Interior { get; init; }

	public ZoneSettings? Zone { get; init; }

	public NifInteraction? Interaction { get; init; }

	public WorkspotSettings? Workspot { get; init; }

	public NpcSpawnSettings? Npc { get; init; }

	public CommunitySettings? Community { get; init; }

	public CrowdExclusionSettings? CrowdExclusion { get; init; }

	public ReflectionProbeSettings? Probe { get; init; }

	public string ResourceExtension
	{
		get
		{
			switch (Kind)
			{
			case ElementKind.Particle:
				return ".particle";
			case ElementKind.Effect:
				return ".effect";
			case ElementKind.Decal:
				return ".mi";
			case ElementKind.Door:
			case ElementKind.Entity:
				return ".ent";
			case ElementKind.Workspot:
				return ".workspot";
			case ElementKind.ReflectionProbe:
				return ".envprobe";
			default:
				return "";
			}
		}
	}

	public Vector3 DisplayColor
	{
		get
		{
			if (Kind != ElementKind.Light || !(Temperature > 0f))
			{
				return Color;
			}
			return Kelvin(Temperature);
		}
	}

	public static readonly string BoxOccluder = "engine\\meshes\\editor\\box_occluder.w2mesh";

	public static readonly string PlaneOccluder = "engine\\meshes\\editor\\plane_occluder_twosided.mesh";

	public static string NodeType(ElementKind kind)
	{
		switch (kind)
		{
		case ElementKind.Light:
			return "worldStaticLightNode";
		case ElementKind.Particle:
			return "worldStaticParticleNode";
		case ElementKind.Effect:
			return "worldEffectNode";
		case ElementKind.Sound:
			return "worldStaticSoundEmitterNode";
		case ElementKind.Door:
		case ElementKind.Entity:
			return "worldEntityNode";
		case ElementKind.Occluder:
			return "worldStaticOccluderMeshNode";
		case ElementKind.CustomSound:
		case ElementKind.NativeInteraction:
			return "";
		case ElementKind.Interior:
			return "worldAmbientAreaNode";
		case ElementKind.Zone:
			return "worldInteriorAreaNode";
		case ElementKind.Workspot:
			return "worldAISpotNode";
		case ElementKind.NpcSpawner:
			return "worldPopulationSpawnerNode";
		case ElementKind.Community:
			return "worldCompiledCommunityAreaNode_Streamable";
		case ElementKind.CrowdExclusion:
			return "worldCrowdNullAreaNode";
		case ElementKind.ReflectionProbe:
			return "worldReflectionProbeNode";
		default:
			return "worldStaticDecalNode";
		}
	}

	public string NodeType()
	{
		return NodeType(Kind);
	}

	public ElementProperties Validated()
	{
		if (!Finite(Color.X) || !Finite(Color.Y) || !Finite(Color.Z) || Color.X < 0f || Color.Y < 0f || Color.Z < 0f)
		{
			throw new InvalidDataException("Element color must be finite and positive.");
		}
		if (!Finite(Temperature) || Temperature > 40000f)
		{
			throw new InvalidDataException("Light temperature must be at most 40,000 K.");
		}
		if (!Finite(Intensity) || Intensity < 0f || Intensity > 1000000f)
		{
			throw new InvalidDataException("Light intensity must be between 0 and 1,000,000 lm.");
		}
		if (!Finite(Radius) || Radius <= 0f || Radius > 1000f)
		{
			throw new InvalidDataException("Radius must be between 0 and 1,000 m.");
		}
		if (!Finite(InnerAngle) || !Finite(OuterAngle) || InnerAngle < 0f || OuterAngle < 0f || InnerAngle > 360f || OuterAngle > 360f)
		{
			throw new InvalidDataException("Light angles must be between 0 and 360°.");
		}
		if (!Finite(Alpha) || Alpha < 0f || Alpha > 1f)
		{
			throw new InvalidDataException("Decal opacity must be between 0 and 1.");
		}
		if (ResourceExtension.Length > 0 && !Resource.EndsWith(ResourceExtension, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException($"A {Kind} element needs a {ResourceExtension} resource.");
		}
		if (Kind == ElementKind.Occluder)
		{
			if (!Resource.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase) && !Resource.EndsWith(".w2mesh", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("An occluder needs an occluder mesh.");
			}
			new MeshOccluder(OccluderType, AutohideScale).Validated();
		}
		if (Kind == ElementKind.Door)
		{
			return this with
			{
				Door = (Door ?? new DoorSettings()).Validated()
			};
		}
		if (Kind == ElementKind.CustomSound)
		{
			return this with
			{
				Audio = (Audio ?? throw new InvalidDataException("A custom sound needs a sound of the library.")).Validated(Radius)
			};
		}
		if (Kind == ElementKind.Interior)
		{
			return this with
			{
				Interior = (Interior ?? new InteriorSettings()).Validated()
			};
		}
		if (Kind == ElementKind.Zone)
		{
			return this with
			{
				Zone = (Zone ?? new ZoneSettings()).Validated()
			};
		}
		if (Kind == ElementKind.NativeInteraction)
		{
			return this with
			{
				Interaction = (Interaction ?? throw new InvalidDataException("An NIF interaction needs settings.")).Validated()
			};
		}
		if (Kind == ElementKind.Workspot)
		{
			return this with
			{
				Workspot = (Workspot ?? new WorkspotSettings()).Validated()
			};
		}
		if (Kind == ElementKind.NpcSpawner)
		{
			return this with
			{
				Npc = (Npc ?? new NpcSpawnSettings()).Validated()
			};
		}
		if (Kind == ElementKind.Community)
		{
			return this with
			{
				Community = (Community ?? new CommunitySettings()).Validated()
			};
		}
		if (Kind == ElementKind.CrowdExclusion)
		{
			return this with
			{
				CrowdExclusion = (CrowdExclusion ?? new CrowdExclusionSettings()).Validated()
			};
		}
		if (Kind == ElementKind.ReflectionProbe)
		{
			return this with
			{
				Probe = (Probe ?? new ReflectionProbeSettings()).Validated()
			};
		}
		return this;
		static bool Finite(float v)
		{
			return float.IsFinite(v);
		}
	}

	public static Vector3 Kelvin(float kelvin)
	{
		float num = Math.Clamp(kelvin, 1000f, 40000f) / 100f;
		float x = ((num <= 66f) ? 255f : (329.69873f * MathF.Pow(num - 60f, -0.13320476f)));
		float y = ((num <= 66f) ? (99.4708f * MathF.Log(num) - 161.11957f) : (288.12216f * MathF.Pow(num - 60f, -0.075514846f)));
		float z;
		if (num >= 66f)
		{
			z = 255f;
		}
		else
		{
			z = ((num <= 19f) ? 0f : (138.51773f * MathF.Log(num - 10f) - 305.0448f));
		}
		return Vector3.Clamp(new Vector3(x, y, z) / 255f, Vector3.Zero, Vector3.One);
	}

	public static ElementProperties Preset(ElementKind kind, LightKind light = LightKind.Point)
	{
		return kind switch
		{
			ElementKind.Light => new ElementProperties(kind)
			{
				LightType = light,
				Temperature = 4000f,
				Intensity = ((light == LightKind.Spot) ? 400 : 200),
				Radius = ((light == LightKind.Spot) ? 10 : 6)
			}, 
			ElementKind.Sound => new ElementProperties(kind)
			{
				Radius = 5f
			}, 
			ElementKind.Occluder => new ElementProperties(kind)
			{
				Resource = BoxOccluder
			}, 
			ElementKind.Interior => new ElementProperties(kind)
			{
				Interior = new InteriorSettings()
			}, 
			ElementKind.Zone => new ElementProperties(kind)
			{
				Zone = new ZoneSettings
				{
					Restrictions = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { "GameplayRestriction.NoCombat" })
				}
			}, 
			ElementKind.Workspot => new ElementProperties(kind)
			{
				Workspot = new WorkspotSettings()
			}, 
			ElementKind.NpcSpawner => new ElementProperties(kind)
			{
				Npc = new NpcSpawnSettings(),
				Appearance = "default"
			}, 
			ElementKind.Community => new ElementProperties(kind)
			{
				Community = new CommunitySettings()
			}, 
			ElementKind.CrowdExclusion => new ElementProperties(kind)
			{
				CrowdExclusion = new CrowdExclusionSettings()
			}, 
			ElementKind.ReflectionProbe => new ElementProperties(kind)
			{
				Probe = new ReflectionProbeSettings()
			}, 
			_ => new ElementProperties(kind), 
		};
	}
}
