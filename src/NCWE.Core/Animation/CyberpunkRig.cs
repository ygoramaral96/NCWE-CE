// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NCWE.Core.Animation;

public sealed class CyberpunkRig
{
	public const int JointCount = 71;

	private static readonly CyberpunkRig?[] Cache = new CyberpunkRig[2];

	public AnimBody Body { get; }

	public string Id
	{
		get
		{
			if (Body != AnimBody.Female)
			{
				return "man_base";
			}
			return "woman_base";
		}
	}

	public string DepotPath => $"base\\characters\\base_entities\\{Id}\\{Id}.rig";

	public JsonObject Document { get; }

	public RigBone[] Bones { get; }

	public int[] Joints { get; }

	public IReadOnlyDictionary<string, int> Names { get; }

	public int Hips => Names["Hips"];

	public int RootBone => Names["Root"];

	public static CyberpunkRig Load(AnimBody body)
	{
		int num = ((body == AnimBody.Female) ? 1 : 0);
		CyberpunkRig cyberpunkRig = Cache[num];
		if (cyberpunkRig != null)
		{
			return cyberpunkRig;
		}
		string text = ((body == AnimBody.Female) ? "woman_base" : "man_base");
		using Stream utf8Json = typeof(CyberpunkRig).Assembly.GetManifestResourceStream("NCWE.Core.Animation.Rigs." + text + ".rig.json") ?? throw new InvalidDataException("The game rig " + text + " is missing from NCWE.Core.");
		return Cache[num] = new CyberpunkRig((JsonObject)JsonNode.Parse(utf8Json), body);
	}

	public CyberpunkRig(JsonObject document, AnimBody body)
	{
		Body = body;
		Document = document;
		JsonArray jsonArray = document["nodes"].AsArray();
		int[] parents = Enumerable.Repeat(-1, jsonArray.Count).ToArray();
		for (int i = 0; i < jsonArray.Count; i++)
		{
			foreach (JsonNode item in jsonArray[i]?["children"]?.AsArray() ?? new JsonArray())
			{
				parents[item.GetValue<int>()] = i;
			}
		}
		Bones = ((IEnumerable<JsonNode>)jsonArray).Select((Func<JsonNode, int, RigBone>)((JsonNode n, int num2) =>
		{
			return new RigBone(n["name"]?.GetValue<string>() ?? $"node{num2}", num2, parents[num2], V(n["translation"], Vector3.Zero), Q(n["rotation"]));
			static Quaternion Q(JsonNode? jsonNode)
			{
				float[] array = ((jsonNode != null) ? jsonNode.Deserialize<float[]>() : null);
				if (array == null || array.Length != 4)
				{
					return Quaternion.Identity;
				}
				return Quaternion.Normalize(new Quaternion(array[0], array[1], array[2], array[3]));
			}
			static Vector3 V(JsonNode? jsonNode, Vector3 fallback)
			{
				float[] array = ((jsonNode != null) ? jsonNode.Deserialize<float[]>() : null);
				if (array == null || array.Length != 3)
				{
					return fallback;
				}
				return new Vector3(array[0], array[1], array[2]);
			}
		})).ToArray();
		for (int num = 0; num < Bones.Length; num++)
		{
			if (Bones[num].Parent >= num)
			{
				throw new InvalidDataException("The rig is not in parent-first order.");
			}
		}
		Joints = document["skins"][0]["joints"].Deserialize<int[]>();
		Names = Bones.ToDictionary((RigBone b) => b.Name, (RigBone b) => b.Index, StringComparer.Ordinal);
		if (Joints.Length != 71)
		{
			throw new InvalidDataException($"Expected the game's {71}-joint {Id} rig.");
		}
	}

	public Pose[] Rest(Pose basis)
	{
		Pose[] array = new Pose[Bones.Length];
		RigBone[] bones = Bones;
		foreach (RigBone rigBone in bones)
		{
			array[rigBone.Index] = ((rigBone.Parent >= 0) ? array[rigBone.Parent] : basis).Compose(new Pose(rigBone.Translation, rigBone.Rotation));
		}
		return array;
	}

	public bool IsJoint(int bone)
	{
		return Array.IndexOf(Joints, bone) >= 0;
	}
}
