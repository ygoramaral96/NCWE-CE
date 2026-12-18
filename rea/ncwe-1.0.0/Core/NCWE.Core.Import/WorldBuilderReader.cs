using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;

namespace NCWE.Core.Import;

public static class WorldBuilderReader
{
	public enum FileKind
	{
		Unknown,
		Group,
		Project,
		Export,
		AmmPreset
	}

	public static readonly ImmutableArray<string> OccluderMeshes = ImmutableCollectionsMarshal.AsImmutableArray(new string[3] { "engine\\meshes\\editor\\box_occluder.w2mesh", "engine\\meshes\\editor\\plane_occluder_onesided_xz.mesh", "engine\\meshes\\editor\\plane_occluder_twosided_xz.mesh" });

	private const string AmmAreaLight = "base\\amm_props\\entity\\ambient_area_light";

	private const string AmmPointLight = "base\\amm_props\\entity\\ambient_point_light";

	private const string AmmSpotLight = "base\\amm_props\\entity\\ambient_spot_light";

	public static readonly ImmutableArray<string> Presets = ImmutableCollectionsMarshal.AsImmutableArray(new string[59]
	{
		"World Dynamic", "Player Collision", "Player Hitbox", "NPC Collision", "NPC Trace Obstacle", "NPC Hitbox", "Big NPC Collision", "Player Blocker", "Block Player and Vehicles", "Vehicle Blocker",
		"Block PhotoMode Camera", "Ragdoll", "Ragdoll Inner", "RagdollVehicle", "Terrain", "Sight Blocker", "Moving Kinematic", "Interaction Object", "Particle", "Destructible",
		"Debris", "Debris Cluster", "Foliage Debris", "ItemDrop", "Shooting", "Moving Platform", "Water", "Window", "Device transparent", "Device solid visible",
		"Vehicle Device", "Environment transparent", "Bullet logic", "World Static", "Simple Environment Collision", "Complex Environment Collision", "Foliage Trunk", "Foliage Trunk Destructible", "Foliage Low Trunk", "Foliage Crown",
		"Vehicle Part", "Vehicle Proxy", "Vehicle Part Query Only Exception", "Vehicle Chassis", "Chassis Bottom", "Chassis Bottom Traffic", "Vehicle Chassis Traffic", "AV Chassis", "Tank Chassis", "Vehicle Chassis LOD3",
		"Vehicle Chassis Traffic LOD3", "Tank Chassis LOD3", "Drone", "Prop Interaction", "Nameplate", "Road Barrier Simple Collision", "Road Barrier Complex Collision", "Lootable Corpse", "Spider Tank"
	});

	public static readonly ImmutableArray<string> Materials = ImmutableCollectionsMarshal.AsImmutableArray(new string[83]
	{
		"asphalt.physmat", "brick.physmat", "cardboard.physmat", "carpet.physmat", "carpet_techpiercable.physmat", "ceramic.physmat", "character_armor.physmat", "character_cyberflesh.physmat", "character_flesh.physmat", "character_flesh_head.physmat",
		"character_metal.physmat", "character_vr.physmat", "concrete.physmat", "concrete_water_puddles.physmat", "cyberware_flesh.physmat", "cyberware_metal.physmat", "cyberware_metal_head.physmat", "dirt.physmat", "fabrics.physmat", "flesh.physmat",
		"food.physmat", "furniture_leather.physmat", "furniture_upholstery.physmat", "glass.physmat", "glass_bulletproof.physmat", "glass_car.physmat", "glass_dst.physmat", "glass_electronics.physmat", "glass_opaque.physmat", "glass_semitransparent.physmat",
		"grass.physmat", "leather.physmat", "leaves.physmat", "leaves_semitransparent.physmat", "leaves_stealth.physmat", "linoleum.physmat", "meat.physmat", "meatbag.physmat", "metal.physmat", "metal_car.physmat",
		"metal_car_electronics.physmat", "metal_car_pipe_steam.physmat", "metal_car_pipe_water.physmat", "metal_car_ricochet.physmat", "metal_catwalk.physmat", "metal_heavypiercable.physmat", "metal_hollow.physmat", "metal_painted.physmat", "metal_pipe_steam.physmat", "metal_pipe_water.physmat",
		"metal_ricochet.physmat", "metal_road.physmat", "metal_semitransparent.physmat", "metal_techpiercable.physmat", "metal_transparent.physmat", "mud.physmat", "neon.physmat", "oil_spill.physmat", "paper.physmat", "plaster.physmat",
		"plastic.physmat", "plastic_car.physmat", "plastic_car_electronics.physmat", "plastic_electronics.physmat", "plastic_road.physmat", "plexiglass.physmat", "rubber.physmat", "sand.physmat", "stone.physmat", "tarmac.physmat",
		"tiles.physmat", "tire_car.physmat", "trash.physmat", "trash_bag.physmat", "upholstery_car.physmat", "vehicle_chassis.physmat", "water.physmat", "wood.physmat", "wood_bamboo_poles.physmat", "wood_crown.physmat",
		"wood_hedge.physmat", "wood_player_npc_semitransparent.physmat", "wood_tree.physmat"
	});

	public static FileKind Detect(JsonNode? root)
	{
		if (!(root is JsonObject jsonObject))
		{
			return FileKind.Unknown;
		}
		if (jsonObject["sectors"] is JsonArray)
		{
			return FileKind.Export;
		}
		if (jsonObject["groups"] is JsonArray && jsonObject.ContainsKey("projectName"))
		{
			return FileKind.Project;
		}
		if (jsonObject["props"] is JsonArray)
		{
			return FileKind.AmmPreset;
		}
		if (jsonObject["spawnable"] is JsonObject || jsonObject["childs"] is JsonArray || jsonObject.ContainsKey("modulePath"))
		{
			return FileKind.Group;
		}
		return FileKind.Unknown;
	}

	public static WorldImport Read(JsonNode root, string fileName, Func<string, JsonNode?>? group = null)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fileName);
		switch (Detect(root))
		{
		case FileKind.Export:
		{
			string text4 = Text(root["name"]);
			WorldImport worldImport4 = new WorldImport("World Builder export", (text4 != null && text4.Length > 0) ? text4 : fileNameWithoutExtension);
			ReadExport((JsonObject)root, worldImport4);
			return worldImport4;
		}
		case FileKind.Project:
		{
			string text2 = Text(root["projectName"]);
			WorldImport worldImport2 = new WorldImport("World Builder project", (text2 != null && text2.Length > 0) ? text2 : fileNameWithoutExtension);
			{
				foreach (JsonNode item in ((JsonObject)root)["groups"].AsArray())
				{
					string text3 = Text(item?["name"]) ?? "";
					if (text3.Length != 0)
					{
						if (!(group?.Invoke(text3) is JsonObject node))
						{
							worldImport2.Note($"The group \"{text3}\" of the project was not found beside it (data/objects/{text3}.json).");
						}
						else
						{
							ReadSaved(node, ImmutableArray<string>.Empty, hidden: false, worldImport2);
						}
					}
				}
				return worldImport2;
			}
		}
		case FileKind.AmmPreset:
		{
			WorldImport worldImport3 = new WorldImport("AMM preset", (Text(root["file_name"]) ?? fileNameWithoutExtension).Replace(".json", "", StringComparison.OrdinalIgnoreCase));
			ReadAmm((JsonObject)root, worldImport3);
			return worldImport3;
		}
		case FileKind.Group:
		{
			string format = ((root["spawnable"] is JsonObject) ? "World Builder object" : "World Builder group");
			string text = Text(root["name"]);
			WorldImport worldImport = new WorldImport(format, (text != null && text.Length > 0) ? text : fileNameWithoutExtension);
			ReadSaved((JsonObject)root, ImmutableArray<string>.Empty, hidden: false, worldImport);
			return worldImport;
		}
		default:
			throw new InvalidDataException("This file is not a World Builder group, project or export, nor an AMM preset.");
		}
	}

	private static void ReadSaved(JsonObject node, ImmutableArray<string> folder, bool hidden, WorldImport import)
	{
		string text = Text(node["name"]) ?? "";
		hidden |= !Flag(node["visible"], fallback: true);
		if (node["spawnable"] is JsonObject jsonObject)
		{
			ImportedObject importedObject = Saved(jsonObject, (text.Length > 0) ? text : "Object", import);
			if ((object)importedObject != null)
			{
				import.Objects.Add(importedObject with
				{
					Folder = folder,
					Hidden = hidden,
					NodeReference = NodeReferences.Validate(Text(jsonObject["nodeRef"]) ?? "")
				});
			}
			return;
		}
		string? obj = Text(node["modulePath"]) ?? "";
		bool flag = obj.EndsWith("randomizedGroup", StringComparison.Ordinal);
		if (obj.EndsWith("scatteredGroup", StringComparison.Ordinal))
		{
			import.Note("Scattered groups are imported as they were saved: what they scatter is not made again.");
		}
		ImmutableArray<string> folder2 = folder.Add((text.Length > 0) ? text : "Group");
		foreach (JsonNode item in (node["childs"] as JsonArray) ?? new JsonArray())
		{
			if (item is JsonObject jsonObject2)
			{
				if (flag && !Flag(jsonObject2["visible"], fallback: true))
				{
					import.Skip("alternatives of randomized groups");
				}
				else
				{
					ReadSaved(jsonObject2, folder2, hidden, import);
				}
			}
		}
	}

	private static ImportedObject? Saved(JsonObject s, string name, WorldImport import)
	{
		string text = Text(s["modulePath"]) ?? "";
		string resource = Text(s["spawnData"]) ?? "";
		Vector3 position = Vector(s["position"]) ?? Vector3.Zero;
		JsonNode jsonNode = s["rotation"];
		Quaternion rotation = new EulerAngles((float)Number(jsonNode?["yaw"]), (float)Number(jsonNode?["pitch"]), (float)Number(jsonNode?["roll"])).ToQuaternion();
		Vector3 vector = Vector(s["scale"]) ?? Vector3.One;
		PlacementTransform placementTransform = new PlacementTransform(position, rotation, Vector3.One);
		switch (text)
		{
		case "mesh/mesh":
		case "mesh/rotatingMesh":
		case "mesh/clothMesh":
		case "physics/dynamicMesh":
		{
			if (text != "mesh/mesh")
			{
				import.Note("Rotating, cloth and dynamic meshes are imported as static meshes.");
			}
			int num3 = (int)Number(s["occluderType"]);
			ImportedObject importedObject2 = new ImportedObject(ImportedKind.Mesh, name, placementTransform with
			{
				Scale = vector
			})
			{
				Resource = resource
			};
			string text4 = Text(s["app"]);
			importedObject2.Appearance = ((text4 != null && text4.Length > 0) ? text4 : "default");
			importedObject2.Occluder = ((num3 > 0 && num3 < MeshOccluder.Types.Length) ? new MeshOccluder(MeshOccluder.Types[num3]) : null);
			return importedObject2;
		}
		case "entity/device":
		case "entity/entityTemplate":
		case "entity/ammEntity":
		{
			if (s["instanceDataChanges"] is JsonObject { Count: >0 })
			{
				import.Note("Entities keep their template and appearance; the properties changed on them in World Builder (instance data) are not kept.");
			}
			if (text == "entity/device")
			{
				import.Note("Devices are imported as plain entities: their connections to other devices are not kept.");
			}
			ImportedObject importedObject = new ImportedObject(ImportedKind.Entity, name, placementTransform)
			{
				Resource = resource
			};
			string text3 = Text(s["app"]);
			importedObject.Appearance = ((text3 != null && text3.Length > 0) ? text3 : "default");
			return importedObject;
		}
		case "light/light":
		{
			JsonArray jsonArray = s["color"] as JsonArray;
			ElementProperties elementProperties = new ElementProperties(ElementKind.Light);
			ElementProperties elementProperties2 = elementProperties;
			elementProperties2.LightType = ((int)Number(s["lightType"], 1.0)) switch
			{
				0 => LightKind.Point, 
				2 => LightKind.Area, 
				_ => LightKind.Spot, 
			};
			elementProperties.Color = ((jsonArray != null && jsonArray.Count >= 3) ? Vector3.Clamp(new Vector3((float)Number(jsonArray[0], 1.0), (float)Number(jsonArray[1], 1.0), (float)Number(jsonArray[2], 1.0)), Vector3.Zero, new Vector3(64f)) : Vector3.One);
			elementProperties.Temperature = (float)Number(s["temperature"], -1.0);
			elementProperties.Intensity = Math.Clamp((float)Number(s["intensity"], 100.0), 0f, 1000000f);
			elementProperties.Radius = Math.Clamp((float)Number(s["radius"], 15.0), 0.01f, 1000f);
			elementProperties.InnerAngle = Math.Clamp((float)Number(s["innerAngle"], 20.0), 0f, 360f);
			elementProperties.OuterAngle = Math.Clamp((float)Number(s["outerAngle"], 60.0), 0f, 360f);
			elementProperties.Shadows = Flag(s["localShadows"], fallback: true);
			ElementProperties properties = elementProperties;
			if (Number(s["flickerStrength"]) != 0.0)
			{
				import.Note("Lights keep their kind, color, power, reach and cone; their flicker is not kept.");
			}
			return new ImportedObject(ImportedKind.Light, name, placementTransform)
			{
				Properties = properties
			};
		}
		case "visual/decal":
			if (Flag(s["horizontalFlip"], fallback: false) || Flag(s["verticalFlip"], fallback: false))
			{
				import.Note("Decals keep their material, size and opacity; mirrored ones are imported unmirrored.");
			}
			return new ImportedObject(ImportedKind.Decal, name, placementTransform with
			{
				Scale = vector
			})
			{
				Resource = resource,
				Properties = new ElementProperties(ElementKind.Decal)
				{
					Resource = resource,
					Alpha = Math.Clamp((float)Number(s["alpha"], 1.0), 0f, 1f)
				}
			};
		case "visual/particle":
			return new ImportedObject(ImportedKind.Particle, name, placementTransform)
			{
				Resource = resource
			};
		case "visual/effect":
			return new ImportedObject(ImportedKind.Effect, name, placementTransform)
			{
				Resource = resource
			};
		case "collision/collider":
		{
			CollisionShape collisionShape = ((int)Number(s["shape"])) switch
			{
				1 => new CollisionShape(CollisionShapeKind.Capsule, Vector3.Zero, Quaternion.Identity, new Vector3(MathF.Max(vector.Y, 0.01f), MathF.Max(vector.Z, 0f), 0f)), 
				2 => new CollisionShape(CollisionShapeKind.Sphere, Vector3.Zero, Quaternion.Identity, new Vector3(MathF.Max(vector.X, 0.01f), 0f, 0f)), 
				_ => new CollisionShape(CollisionShapeKind.Box, Vector3.Zero, Quaternion.Identity, Vector3.Max(vector, new Vector3(0.005f))), 
			};
			return new ImportedObject(ImportedKind.Collision, name, placementTransform)
			{
				Shapes = ImmutableCollectionsMarshal.AsImmutableArray(new CollisionShape[1] { collisionShape with
				{
					Preset = Preset(s["preset"]),
					Material = Material(s["material"])
				} })
			};
		}
		case "collision/meshCollider":
		{
			if (!ulong.TryParse(Text(s["shapeHash"]), NumberStyles.None, CultureInfo.InvariantCulture, out var result) || result == 0L)
			{
				import.Skip("collision meshes without their shape");
				return null;
			}
			ulong.TryParse(Text(s["sectorHash"]), NumberStyles.None, CultureInfo.InvariantCulture, out var result2);
			CollisionShapeKind kind2 = ((Text(s["meshType"]) == "ConvexMesh") ? CollisionShapeKind.ConvexMesh : CollisionShapeKind.TriangleMesh);
			return new ImportedObject(ImportedKind.Collision, name, placementTransform with
			{
				Scale = vector
			})
			{
				CookedSector = result2,
				Shapes = ImmutableCollectionsMarshal.AsImmutableArray(new CollisionShape[1]
				{
					new CollisionShape(kind2, Vector3.Zero, Quaternion.Identity, Vector3.One)
					{
						MeshHash = result,
						Preset = Preset(s["preset"]),
						Material = Material(s["material"])
					}
				})
			};
		}
		case "meta/occluder":
		{
			int num = (int)Number(s["occluderMesh"], 1.0);
			int num2 = (int)Number(s["occluderType"]);
			string resource2 = ((num >= 1 && num <= OccluderMeshes.Length) ? OccluderMeshes[num - 1] : OccluderMeshes[0]);
			return new ImportedObject(ImportedKind.Occluder, name, placementTransform with
			{
				Scale = vector
			})
			{
				Resource = resource2,
				Occluder = new MeshOccluder((num2 >= 0 && num2 < MeshOccluder.Types.Length) ? MeshOccluder.Types[num2] : "Default")
			};
		}
		case "visual/audio":
			import.Skip("sound emitters");
			import.Note("Sound emitters are not imported: in Studio a game sound is placed by copying one of the game's emitters.");
			return null;
		default:
		{
			string text2 = Text(s["dataType"]);
			string kind;
			if (text2 != null && text2.Length > 0)
			{
				kind = text2;
			}
			else
			{
				kind = ((text.Length > 0) ? text : "unknown objects");
			}
			import.Skip(kind);
			return null;
		}
		}
	}

	private static void ReadExport(JsonObject root, WorldImport import)
	{
		foreach (JsonNode item in root["sectors"].AsArray())
		{
			if (!(item is JsonObject jsonObject))
			{
				continue;
			}
			string text = Text(jsonObject["name"]) ?? "sector";
			if (jsonObject["variants"] is JsonArray { Count: >0 })
			{
				import.Note("The export has variants (states a quest switches): their nodes are imported as plain objects.");
			}
			foreach (JsonNode item2 in (jsonObject["nodes"] as JsonArray) ?? new JsonArray())
			{
				if (item2 is JsonObject jsonObject2)
				{
					ImportedObject importedObject = Exported(jsonObject2, import);
					if ((object)importedObject != null)
					{
						import.Objects.Add(importedObject with
						{
							Folder = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { text }),
							NodeReference = NodeReferences.Validate(Text(jsonObject2["nodeRef"]) ?? "")
						});
					}
				}
			}
		}
		if (root["devices"] is JsonObject { Count: >0 })
		{
			import.Note("Devices are imported as plain entities: their connections to other devices are not kept.");
		}
	}

	private static ImportedObject? Exported(JsonObject node, WorldImport import)
	{
		string text = Text(node["type"]) ?? "";
		string text2 = Text(node["name"]);
		string text3 = ((text2 != null && text2.Length > 0) ? text2 : text);
		Vector3 position = Vector(node["position"]) ?? Vector3.Zero;
		JsonNode jsonNode = node["rotation"];
		Quaternion value = ((jsonNode == null) ? Quaternion.Identity : new Quaternion((float)Number(jsonNode["i"]), (float)Number(jsonNode["j"]), (float)Number(jsonNode["k"]), (float)Number(jsonNode["r"], 1.0)));
		if (value.LengthSquared() < 1E-08f)
		{
			value = Quaternion.Identity;
		}
		Vector3 scale = Vector(node["scale"]) ?? Vector3.One;
		PlacementTransform placementTransform = new PlacementTransform(position, Quaternion.Normalize(value), Vector3.One);
		JsonObject jsonObject = (node["data"] as JsonObject) ?? new JsonObject();
		switch (text)
		{
		case "worldDynamicMeshNode":
		case "worldClothMeshNode":
		case "worldMeshNode":
		case "worldRotatingMeshNode":
		{
			if (text != "worldMeshNode")
			{
				import.Note("Rotating, cloth and dynamic meshes are imported as static meshes.");
			}
			string text4 = Text(jsonObject["occluderType"]) ?? "Default";
			ImportedObject importedObject = new ImportedObject(ImportedKind.Mesh, text3, placementTransform with
			{
				Scale = scale
			})
			{
				Resource = Depot(jsonObject["mesh"])
			};
			string text5 = Value(jsonObject["meshAppearance"]);
			importedObject.Appearance = ((text5 != null && text5.Length > 0) ? text5 : "default");
			importedObject.Occluder = ((text4 != "Default" && MeshOccluder.Types.Contains(text4)) ? new MeshOccluder(text4) : null);
			return importedObject;
		}
		case "worldDeviceNode":
		case "worldEntityNode":
		{
			if (jsonObject["instanceData"] != null)
			{
				import.Note("Entities keep their template and appearance; the properties changed on them in World Builder (instance data) are not kept.");
			}
			ImportedObject importedObject2 = new ImportedObject(ImportedKind.Entity, text3, placementTransform)
			{
				Resource = Depot(jsonObject["entityTemplate"])
			};
			string text6 = Value(jsonObject["appearanceName"]);
			importedObject2.Appearance = ((text6 != null && text6.Length > 0) ? text6 : "default");
			return importedObject2;
		}
		case "worldStaticLightNode":
		{
			JsonNode jsonNode6 = jsonObject["color"];
			ElementProperties elementProperties = new ElementProperties(ElementKind.Light);
			ElementProperties elementProperties2 = elementProperties;
			string text8 = Text(jsonObject["type"]);
			LightKind lightType = ((!(text8 == "LT_Point")) ? ((!(text8 == "LT_Area")) ? LightKind.Spot : LightKind.Area) : LightKind.Point);
			elementProperties2.LightType = lightType;
			elementProperties.Color = ((jsonNode6 == null) ? Vector3.One : (new Vector3((float)Number(jsonNode6["Red"], 255.0), (float)Number(jsonNode6["Green"], 255.0), (float)Number(jsonNode6["Blue"], 255.0)) / 255f));
			elementProperties.Intensity = Math.Clamp((float)Number(jsonObject["intensity"], 100.0), 0f, 1000000f);
			elementProperties.Radius = Math.Clamp((float)Number(jsonObject["radius"], 15.0), 0.01f, 1000f);
			elementProperties.InnerAngle = Math.Clamp((float)Number(jsonObject["innerAngle"], 20.0), 0f, 360f);
			elementProperties.OuterAngle = Math.Clamp((float)Number(jsonObject["outerAngle"], 60.0), 0f, 360f);
			elementProperties.Shadows = Number(jsonObject["enableLocalShadows"], 1.0) != 0.0;
			ElementProperties properties = elementProperties;
			return new ImportedObject(ImportedKind.Light, text3, placementTransform)
			{
				Properties = properties
			};
		}
		case "worldStaticDecalNode":
		{
			string resource = Depot(jsonObject["material"]);
			return new ImportedObject(ImportedKind.Decal, text3, placementTransform with
			{
				Scale = scale
			})
			{
				Resource = resource,
				Properties = new ElementProperties(ElementKind.Decal)
				{
					Resource = resource,
					Alpha = Math.Clamp((float)Number(jsonObject["alpha"], 1.0), 0f, 1f)
				}
			};
		}
		case "worldStaticParticleNode":
			return new ImportedObject(ImportedKind.Particle, text3, placementTransform)
			{
				Resource = Depot(jsonObject["particleSystem"])
			};
		case "worldEffectNode":
			return new ImportedObject(ImportedKind.Effect, text3, placementTransform)
			{
				Resource = Depot(jsonObject["effect"])
			};
		case "worldStaticOccluderMeshNode":
		{
			string text9 = Text(jsonObject["occluderType"]) ?? "Default";
			return new ImportedObject(ImportedKind.Occluder, text3, placementTransform with
			{
				Scale = scale
			})
			{
				Resource = Depot(jsonObject["mesh"]),
				Occluder = new MeshOccluder(MeshOccluder.Types.Contains(text9) ? text9 : "Default")
			};
		}
		case "worldCollisionNode":
		{
			ulong.TryParse(Text(jsonObject["sectorHash"]), NumberStyles.None, CultureInfo.InvariantCulture, out var result);
			object obj = jsonObject["compiledData"]?["Data"]?["Actors"] as JsonArray;
			ImportedObject importedObject3 = null;
			int num = 0;
			if (obj == null)
			{
				obj = new JsonArray();
			}
			foreach (JsonNode item in (JsonArray)obj)
			{
				if (!(item is JsonObject jsonObject2))
				{
					continue;
				}
				Vector3 position2 = new Vector3(Fixed(jsonObject2["Position"]?["x"]), Fixed(jsonObject2["Position"]?["y"]), Fixed(jsonObject2["Position"]?["z"]));
				JsonNode jsonNode2 = jsonObject2["Scale"];
				Vector3 scale2 = ((jsonNode2 != null) ? new Vector3((float)Number(jsonNode2["X"], 1.0), (float)Number(jsonNode2["Y"], 1.0), (float)Number(jsonNode2["Z"], 1.0)) : Vector3.One);
				ImmutableArray<CollisionShape>.Builder builder = ImmutableArray.CreateBuilder<CollisionShape>();
				foreach (JsonNode item2 in (jsonObject2["Shapes"] as JsonArray) ?? new JsonArray())
				{
					if (!(item2 is JsonObject jsonObject3))
					{
						continue;
					}
					JsonNode jsonNode3 = jsonObject3["Rotation"];
					Quaternion value2 = ((jsonNode3 != null) ? new Quaternion((float)Number(jsonNode3["i"]), (float)Number(jsonNode3["j"]), (float)Number(jsonNode3["k"]), (float)Number(jsonNode3["r"], 1.0)) : Quaternion.Identity);
					if (value2.LengthSquared() < 1E-08f)
					{
						value2 = Quaternion.Identity;
					}
					JsonNode jsonNode4 = jsonObject3["Position"];
					Vector3 position3 = ((jsonNode4 != null) ? new Vector3((float)Number(jsonNode4["X"]), (float)Number(jsonNode4["Y"]), (float)Number(jsonNode4["Z"])) : Vector3.Zero);
					JsonNode jsonNode5 = jsonObject3["Size"];
					Vector3 value3 = ((jsonNode5 != null) ? new Vector3((float)Number(jsonNode5["X"]), (float)Number(jsonNode5["Y"]), (float)Number(jsonNode5["Z"])) : Vector3.One);
					string text7 = Value(jsonObject3["Preset"]);
					string preset = ((text7 != null && text7.Length > 0) ? text7 : "World Static");
					JsonArray obj2 = jsonObject3["Materials"] as JsonArray;
					string material = ((obj2 != null) ? obj2.Select(Value).FirstOrDefault((string m) => !string.IsNullOrEmpty(m)) : null) ?? "concrete.physmat";
					CollisionShape collisionShape;
					switch (Text(jsonObject3["ShapeType"]))
					{
					case "Box":
						collisionShape = new CollisionShape(CollisionShapeKind.Box, position3, Quaternion.Normalize(value2), Vector3.Max(value3, new Vector3(0.005f)));
						break;
					case "Capsule":
						collisionShape = new CollisionShape(CollisionShapeKind.Capsule, position3, Quaternion.Normalize(value2), new Vector3(MathF.Max(value3.X, 0.01f), MathF.Max(value3.Y, 0f), 0f));
						break;
					case "Sphere":
						collisionShape = new CollisionShape(CollisionShapeKind.Sphere, position3, Quaternion.Normalize(value2), new Vector3(MathF.Max(value3.X, 0.01f), 0f, 0f));
						break;
					case "ConvexMesh":
					case "TriangleMesh":
					{
						if (ulong.TryParse(Text(jsonObject3["Hash"]), NumberStyles.None, CultureInfo.InvariantCulture, out var result2) && result2 != 0L)
						{
							collisionShape = new CollisionShape((Text(jsonObject3["ShapeType"]) == "ConvexMesh") ? CollisionShapeKind.ConvexMesh : CollisionShapeKind.TriangleMesh, position3, Quaternion.Normalize(value2), Vector3.One)
							{
								MeshHash = result2
							};
							break;
						}
						goto default;
					}
					default:
						collisionShape = null;
						break;
					}
					CollisionShape collisionShape2 = collisionShape;
					if ((object)collisionShape2 == null)
					{
						import.Skip("collision shapes of an unknown kind");
						continue;
					}
					builder.Add(collisionShape2 with
					{
						Preset = preset,
						Material = material
					});
				}
				if (builder.Count != 0)
				{
					ImportedObject importedObject4 = new ImportedObject(ImportedKind.Collision, (num == 0) ? text3 : $"{text3} ({num + 1})", new PlacementTransform(position2, Quaternion.Identity, scale2))
					{
						Shapes = builder.ToImmutable(),
						CookedSector = result
					};
					if ((object)importedObject3 == null)
					{
						importedObject3 = importedObject4;
					}
					else
					{
						import.Objects.Add(importedObject4);
					}
					num++;
				}
			}
			if ((object)importedObject3 == null)
			{
				import.Skip("collision nodes without a shape");
			}
			return importedObject3;
		}
		case "worldStaticSoundEmitterNode":
			import.Skip("sound emitters");
			import.Note("Sound emitters are not imported: in Studio a game sound is placed by copying one of the game's emitters.");
			return null;
		default:
			import.Skip((text.Length > 0) ? text : "unknown nodes");
			return null;
		}
	}

	private static void ReadAmm(JsonObject root, WorldImport import)
	{
		Dictionary<string, JsonObject> dictionary = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
		foreach (JsonNode item in (root["lights"] as JsonArray) ?? new JsonArray())
		{
			if (item is JsonObject jsonObject)
			{
				string text = Text(jsonObject["uid"]);
				if (text != null && text.Length > 0)
				{
					dictionary[text] = jsonObject;
				}
			}
		}
		foreach (JsonNode item2 in root["props"].AsArray())
		{
			if (!(item2 is JsonObject jsonObject2))
			{
				continue;
			}
			Dictionary<string, double> dictionary2 = LuaTable(Text(jsonObject2["pos"]));
			Vector3 vector = new Vector3((float)dictionary2.GetValueOrDefault("x"), (float)dictionary2.GetValueOrDefault("y"), (float)dictionary2.GetValueOrDefault("z"));
			EulerAngles eulerAngles = new EulerAngles((float)dictionary2.GetValueOrDefault("yaw"), (float)dictionary2.GetValueOrDefault("pitch"), (float)dictionary2.GetValueOrDefault("roll"));
			Dictionary<string, double> dictionary3 = LuaTable(Text(jsonObject2["scale"]));
			Vector3 vector2 = ((dictionary3.Count >= 3) ? new Vector3((float)dictionary3.GetValueOrDefault("x", 100.0), (float)dictionary3.GetValueOrDefault("y", 100.0), (float)dictionary3.GetValueOrDefault("z", 100.0)) : new Vector3(100f));
			if (Vector3.Distance(vector, vector2) < 100f)
			{
				vector2 = new Vector3(100f);
			}
			string text2 = Text(jsonObject2["template_path"]) ?? "";
			string text3 = Text(jsonObject2["name"]);
			string name = ((text3 != null && text3.Length > 0) ? text3 : Path.GetFileNameWithoutExtension(text2));
			string key = Text(jsonObject2["uid"]) ?? "";
			if ((text2.Contains("base\\amm_props\\entity\\ambient_area_light", StringComparison.OrdinalIgnoreCase) || text2.Contains("base\\amm_props\\entity\\ambient_point_light", StringComparison.OrdinalIgnoreCase) || text2.Contains("base\\amm_props\\entity\\ambient_spot_light", StringComparison.OrdinalIgnoreCase)) && dictionary.TryGetValue(key, out var value))
			{
				List<double> list = LuaList(Text(value["color"]));
				Dictionary<string, double> dictionary4 = LuaTable(Text(value["angles"]));
				Quaternion rotation = eulerAngles.ToQuaternion();
				Quaternion rotation2 = new EulerAngles(eulerAngles.Yaw - 90.25572f, eulerAngles.Pitch - 65.13491f, eulerAngles.Roll - 90.23202f).ToQuaternion();
				Vector3 position = vector + Vector3.Transform(new Vector3(0.061408997f, -0.05025482f, -0.21749115f), rotation);
				import.Objects.Add(new ImportedObject(ImportedKind.Light, name, new PlacementTransform(position, rotation2, Vector3.One))
				{
					Folder = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { "Lights" }),
					Properties = new ElementProperties(ElementKind.Light)
					{
						LightType = (text2.Contains("base\\amm_props\\entity\\ambient_area_light", StringComparison.OrdinalIgnoreCase) ? LightKind.Area : ((!text2.Contains("base\\amm_props\\entity\\ambient_point_light", StringComparison.OrdinalIgnoreCase)) ? LightKind.Spot : LightKind.Point)),
						Color = ((list.Count >= 3) ? Vector3.Clamp(new Vector3((float)list[0], (float)list[1], (float)list[2]), Vector3.Zero, new Vector3(64f)) : Vector3.One),
						Intensity = Math.Clamp((float)Number(value["intensity"], 100.0), 0f, 1000000f),
						Radius = Math.Clamp((float)Number(value["radius"], 15.0), 0.01f, 1000f),
						InnerAngle = Math.Clamp((float)dictionary4.GetValueOrDefault("inner", 20.0), 0f, 360f),
						OuterAngle = Math.Clamp((float)dictionary4.GetValueOrDefault("outer", 60.0), 0f, 360f),
						Shadows = true
					}
				});
			}
			else if (text2.Length == 0)
			{
				import.Skip("props without a template");
			}
			else
			{
				if (vector2 != new Vector3(100f))
				{
					import.Note("Scaled AMM props are imported as entities with their scale; an entity takes it only where its components do.");
				}
				List<ImportedObject> objects = import.Objects;
				ImportedObject importedObject = new ImportedObject(ImportedKind.Entity, name, new PlacementTransform(vector, eulerAngles.ToQuaternion(), vector2 / 100f))
				{
					Resource = text2
				};
				ImportedObject importedObject2 = importedObject;
				string text4 = Text(jsonObject2["app"]);
				importedObject2.Appearance = ((text4 != null && text4.Length > 0) ? text4 : "default");
				importedObject.Folder = ImmutableCollectionsMarshal.AsImmutableArray(new string[1] { "Props" });
				objects.Add(importedObject);
			}
		}
	}

	private static Dictionary<string, double> LuaTable(string? text)
	{
		Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in LuaField().Matches(text ?? ""))
		{
			if (double.TryParse(item.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				dictionary[item.Groups[1].Value] = result;
			}
		}
		return dictionary;
	}

	private static List<double> LuaList(string? text)
	{
		List<double> list = new List<double>();
		foreach (Match item in LuaNumber().Matches((text ?? "").Trim().TrimStart('{').TrimEnd('}')))
		{
			if (double.TryParse(item.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				list.Add(result);
			}
		}
		return list;
	}

	[GeneratedRegex("([A-Za-z_]\\w*)\\s*=\\s*(-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][-+]?\\d+)?)")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex LuaField()
	{
		return _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaField_3.Instance;
	}

	[GeneratedRegex("-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][-+]?\\d+)?")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex LuaNumber()
	{
		return _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__LuaNumber_4.Instance;
	}

	internal static double Number(JsonNode? node, double fallback = 0.0)
	{
		if (!(node is JsonValue jsonValue))
		{
			return fallback;
		}
		if (jsonValue.TryGetValue<double>(out var value))
		{
			if (!double.IsFinite(value))
			{
				return fallback;
			}
			return value;
		}
		if (jsonValue.TryGetValue<bool>(out var value2))
		{
			return value2 ? 1 : 0;
		}
		if (!jsonValue.TryGetValue<string>(out string value3) || !double.TryParse(value3, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !double.IsFinite(result))
		{
			return fallback;
		}
		return result;
	}

	internal static bool Flag(JsonNode? node, bool fallback)
	{
		if (!(node is JsonValue jsonValue))
		{
			return fallback;
		}
		if (jsonValue.TryGetValue<bool>(out var value))
		{
			return value;
		}
		if (jsonValue.TryGetValue<double>(out var value2))
		{
			return value2 != 0.0;
		}
		if (jsonValue.TryGetValue<string>(out string value3))
		{
			return (value3 == "true" || value3 == "1") ? true : false;
		}
		return fallback;
	}

	internal static string? Text(JsonNode? node)
	{
		if (!(node is JsonValue jsonValue))
		{
			return null;
		}
		if (jsonValue.TryGetValue<string>(out string value))
		{
			return value;
		}
		return jsonValue.ToJsonString().Trim('"');
	}

	internal static Vector3? Vector(JsonNode? node)
	{
		if (!(node is JsonObject jsonObject) || (!jsonObject.ContainsKey("x") && !jsonObject.ContainsKey("X")))
		{
			return null;
		}
		return new Vector3((float)Number(jsonObject["x"] ?? jsonObject["X"]), (float)Number(jsonObject["y"] ?? jsonObject["Y"]), (float)Number(jsonObject["z"] ?? jsonObject["Z"]));
	}

	private static string? Value(JsonNode? node)
	{
		if (!(node is JsonObject jsonObject))
		{
			return Text(node);
		}
		return Text(jsonObject["$value"]);
	}

	private static string Depot(JsonNode? reference)
	{
		return Value(reference?["DepotPath"]) ?? "";
	}

	private static float Fixed(JsonNode? coordinate)
	{
		return (float)(Number(coordinate?["Bits"]) / 131072.0);
	}

	private static string Preset(JsonNode? index)
	{
		int num = (int)Number(index, 33.0);
		if (num < 0 || num >= Presets.Length)
		{
			return "World Static";
		}
		return Presets[num];
	}

	private static string Material(JsonNode? index)
	{
		int num = (int)Number(index, -1.0);
		if (num < 0 || num >= Materials.Length)
		{
			return "concrete.physmat";
		}
		return Materials[num];
	}
}
