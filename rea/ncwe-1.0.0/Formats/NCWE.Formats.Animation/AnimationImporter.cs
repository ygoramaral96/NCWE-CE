using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading;
using Assimp;
using Assimp.Configs;
using NCWE.Core.Animation;

namespace NCWE.Formats.Animation;

public static class AnimationImporter
{
	public static readonly string[] Extensions = new string[11]
	{
		".fbx", ".glb", ".gltf", ".dae", ".bvh", ".x", ".smd", ".b3d", ".ms3d", ".ogex",
		".blend"
	};

	public const float SampleRate = 60f;

	public static bool CanRead(string path)
	{
		return Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
	}

	public static AnimSource Read(string path, CancellationToken cancel = default(CancellationToken))
	{
		if (!File.Exists(path))
		{
			throw new FileNotFoundException("The animation file is missing.", path);
		}
		if (new FileInfo(path).Length > 1073741824)
		{
			throw new InvalidDataException("The file is over 1 GB.");
		}
		AssimpContext context = new AssimpContext();
		try
		{
			context.SetConfig(new FBXPreservePivotsConfig(preservePivots: true));
			Scene scene;
			try
			{
				scene = AssimpGuard.Run(() => context.ImportFile(path, PostProcessSteps.None));
			}
			catch (AssimpException ex)
			{
				throw new InvalidDataException("The file could not be read: " + ex.Message, ex);
			}
			if (scene?.RootNode == null)
			{
				throw new InvalidDataException("The file holds no scene.");
			}
			cancel.ThrowIfCancellationRequested();
			return FromScene(scene, path);
		}
		finally
		{
			if (context != null)
			{
				((IDisposable)context).Dispose();
			}
		}
	}

	private static System.Numerics.Matrix4x4 M(Assimp.Matrix4x4 m)
	{
		return new System.Numerics.Matrix4x4(m.A1, m.B1, m.C1, m.D1, m.A2, m.B2, m.C2, m.D2, m.A3, m.B3, m.C3, m.D3, m.A4, m.B4, m.C4, m.D4);
	}

	internal static AnimSource FromScene(Scene scene, string path)
	{
		List<string> list = new List<string>();
		List<Node> nodes = new List<Node>();
		Dictionary<Node, Node?> parentOf = new Dictionary<Node, Node>();
		Walk(scene.RootNode, null);
		HashSet<string> boneNames = new HashSet<string>(StringComparer.Ordinal);
		Dictionary<string, System.Numerics.Matrix4x4> dictionary = new Dictionary<string, System.Numerics.Matrix4x4>(StringComparer.Ordinal);
		if (scene.HasMeshes)
		{
			foreach (Mesh mesh in scene.Meshes)
			{
				foreach (Bone bone in mesh.Bones)
				{
					boneNames.Add(bone.Name);
					if (!dictionary.ContainsKey(bone.Name) && System.Numerics.Matrix4x4.Invert(M(bone.OffsetMatrix), out var result))
					{
						dictionary[bone.Name] = result;
					}
				}
			}
		}
		if (scene.HasAnimations)
		{
			foreach (Assimp.Animation animation2 in scene.Animations)
			{
				foreach (NodeAnimationChannel nodeAnimationChannel in animation2.NodeAnimationChannels)
				{
					boneNames.Add(nodeAnimationChannel.NodeName);
				}
			}
		}
		HashSet<Node> keep = new HashSet<Node>();
		foreach (Node item in nodes)
		{
			if (boneNames.Contains(item.Name))
			{
				Node node = item;
				while (node != null && keep.Add(node))
				{
					node = parentOf[node];
				}
			}
		}
		if (keep.Count == 0)
		{
			throw new InvalidDataException("The file has no skeleton: no skinned bones and nothing animated.");
		}
		HashSet<Node> hashSet = new HashSet<Node>();
		foreach (Node item2 in nodes.Where((Node n) => boneNames.Contains(n.Name)))
		{
			Node node2 = item2;
			while (true)
			{
				Node node3 = parentOf[node2];
				if (node3 == null || parentOf[node3] == null)
				{
					break;
				}
				node2 = node3;
			}
			if (parentOf[node2] != null && hashSet.Add(node2))
			{
				Below(node2);
			}
		}
		List<Node> list2 = nodes.Where((Node n) => keep.Contains(n) && !Helper(n)).ToList();
		Dictionary<Node, int> index = new Dictionary<Node, int>();
		for (int num = 0; num < list2.Count; num++)
		{
			index[list2[num]] = num;
		}
		Dictionary<Node, System.Numerics.Matrix4x4> dictionary2 = new Dictionary<Node, System.Numerics.Matrix4x4>();
		foreach (Node item3 in nodes)
		{
			Node node4 = parentOf[item3];
			dictionary2[item3] = ((node4 != null) ? (M(item3.Transform) * dictionary2[node4]) : M(item3.Transform));
		}
		bool flag = dictionary.Count > 0;
		System.Numerics.Matrix4x4[] array = new System.Numerics.Matrix4x4[list2.Count];
		for (int num2 = 0; num2 < list2.Count; num2++)
		{
			Node node5 = list2[num2];
			Node node6 = KeptParent(node5);
			if (flag && dictionary.TryGetValue(node5.Name, out var value))
			{
				array[num2] = value * MeshSpace(scene, nodes, dictionary2, node5.Name);
				continue;
			}
			System.Numerics.Matrix4x4 matrix4x = ((node6 != null) ? (dictionary2[node5] * Inverse(dictionary2[node6])) : dictionary2[node5]);
			array[num2] = ((node6 != null) ? (matrix4x * array[index[node6]]) : matrix4x);
		}
		List<SourceBone> list3 = new List<SourceBone>();
		for (int num3 = 0; num3 < list2.Count; num3++)
		{
			Node node7 = KeptParent(list2[num3]);
			int num4 = ((node7 == null) ? (-1) : index[node7]);
			System.Numerics.Matrix4x4 rest = ((num4 >= 0) ? (array[num3] * Inverse(array[num4])) : array[num3]);
			list3.Add(new SourceBone(Unique(list2[num3].Name, list3), num4, rest));
		}
		SourceSkeleton skeleton = new SourceSkeleton(list3);
		if (flag)
		{
			list.Add("Rest pose: the meshes' bind pose.");
		}
		else
		{
			list.Add("Rest pose: the file's own node transforms (no skinned mesh).");
		}
		List<SourceClip> list4 = new List<SourceClip>();
		string text = Path.GetExtension(path).ToLowerInvariant();
		bool flag2 = ((text == ".gltf" || text == ".glb") ? true : false);
		bool flag3 = flag2;
		if (scene.HasAnimations)
		{
			for (int num5 = 0; num5 < scene.Animations.Count; num5++)
			{
				Assimp.Animation animation = scene.Animations[num5];
				double num6;
				if (flag3)
				{
					num6 = 1000.0;
				}
				else
				{
					num6 = ((animation.TicksPerSecond > 0.0) ? animation.TicksPerSecond : 30.0);
				}
				double num7 = animation.DurationInTicks / num6;
				if (!double.IsFinite(num7) || num7 <= 0.0)
				{
					continue;
				}
				int num8 = Math.Clamp((int)Math.Ceiling(num7 * 60.0) + 1, 2, 360001);
				List<NodeAnimationChannel> list5 = animation.NodeAnimationChannels.Where((NodeAnimationChannel c) => c.HasPositionKeys || c.HasRotationKeys || c.HasScalingKeys).ToList();
				Dictionary<string, NodeAnimationChannel> byNode = new Dictionary<string, NodeAnimationChannel>(StringComparer.Ordinal);
				foreach (NodeAnimationChannel item4 in list5)
				{
					byNode[item4.NodeName] = item4;
				}
				Dictionary<string, Dictionary<string, NodeAnimationChannel>> dictionary3 = new Dictionary<string, Dictionary<string, NodeAnimationChannel>>(StringComparer.Ordinal);
				HashSet<string> hashSet2 = new HashSet<string>(nodes.Select((Node n) => n.Name), StringComparer.Ordinal);
				foreach (NodeAnimationChannel item5 in list5)
				{
					if (hashSet2.Contains(item5.NodeName))
					{
						continue;
					}
					Match match = HelperChannel().Match(item5.NodeName);
					if (match != null && match.Success && hashSet2.Contains(match.Groups[1].Value))
					{
						if (!dictionary3.TryGetValue(match.Groups[1].Value, out var value2))
						{
							value2 = (dictionary3[match.Groups[1].Value] = new Dictionary<string, NodeAnimationChannel>(StringComparer.Ordinal));
						}
						value2[match.Groups[2].Value] = item5;
					}
				}
				List<SourceTrack> list6 = new List<SourceTrack>();
				HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
				for (int num9 = 0; num9 < list2.Count; num9++)
				{
					Node node8 = list2[num9];
					List<Node> list7 = new List<Node> { node8 };
					Node node9 = parentOf[node8];
					while (node9 != null && Helper(node9))
					{
						list7.Insert(0, node9);
						node9 = parentOf[node9];
					}
					dictionary3.TryGetValue(node8.Name, out var value3);
					if (!list7.Any((Node c) => byNode.ContainsKey(c.Name)) && value3 == null)
					{
						continue;
					}
					foreach (Node item6 in list7)
					{
						used.Add(item6.Name);
					}
					if (value3 != null)
					{
						foreach (NodeAnimationChannel value4 in value3.Values)
						{
							used.Add(value4.NodeName);
						}
					}
					Vector3[] array2 = new Vector3[num8];
					System.Numerics.Quaternion[] array3 = new System.Numerics.Quaternion[num8];
					Vector3[] array4 = new Vector3[num8];
					bool flag4 = false;
					for (int num10 = 0; num10 < num8; num10++)
					{
						double ticks = (double)num10 / (double)(num8 - 1) * animation.DurationInTicks;
						System.Numerics.Matrix4x4.Decompose(Compose(list7, byNode, ticks, value3), out var scale, out var rotation, out var translation);
						array2[num10] = translation;
						array3[num10] = System.Numerics.Quaternion.Normalize(rotation);
						array4[num10] = scale;
						if (Vector3.Distance(scale, Vector3.One) > 0.0001f)
						{
							flag4 = true;
						}
					}
					for (int num11 = 1; num11 < num8; num11++)
					{
						if (System.Numerics.Quaternion.Dot(array3[num11 - 1], array3[num11]) < 0f)
						{
							array3[num11] = -array3[num11];
						}
					}
					list6.Add(new SourceTrack(num9, array2, array3, flag4 ? array4 : null));
				}
				List<string> list8 = byNode.Keys.Where((string k) => !used.Contains(k)).ToList();
				if (list8.Count > 0)
				{
					list.Add($"{list8.Count} of {byNode.Count} animated nodes are not bones of the skeleton and are left out: {string.Join(", ", list8.Take(12))}{((list8.Count > 12) ? "…" : "")}");
				}
				if (list6.Count != 0)
				{
					string name = (string.IsNullOrWhiteSpace(animation.Name) ? $"Take {num5 + 1}" : animation.Name);
					if (list4.Any((SourceClip c) => c.Name == name))
					{
						name += $" ({num5 + 1})";
					}
					SourceClip sourceClip = new SourceClip(name, 60f, num8, list6.ToArray());
					list4.Add(flag ? Rebase(skeleton, sourceClip, list2, KeptParent, dictionary2) : sourceClip);
				}
			}
		}
		if (list4.Count == 0)
		{
			list.Add("The file holds no animation: only its skeleton was read.");
		}
		return new AnimSource(path, Path.GetExtension(path).TrimStart('.').ToUpperInvariant(), skeleton, list4.ToArray())
		{
			Notes = list.ToArray()
		};
		void Below(Node n)
		{
			foreach (Node child in n.Children)
			{
				if (!child.HasMeshes)
				{
					keep.Add(child);
					Below(child);
				}
			}
		}
		static bool Helper(Node n)
		{
			return n.Name.Contains("$AssimpFbx$", StringComparison.Ordinal);
		}
		Node? KeptParent(Node n)
		{
			for (Node node10 = parentOf[n]; node10 != null; node10 = parentOf[node10])
			{
				if (index.ContainsKey(node10))
				{
					return node10;
				}
			}
			return null;
		}
		void Walk(Node n, Node? parent)
		{
			nodes.Add(n);
			parentOf[n] = parent;
			foreach (Node child2 in n.Children)
			{
				Walk(child2, n);
			}
		}
	}

	private static System.Numerics.Matrix4x4 Sample(NodeAnimationChannel c, System.Numerics.Matrix4x4 rest, double ticks)
	{
		System.Numerics.Matrix4x4.Decompose(rest, out var scale, out var rotation, out var translation);
		if (c.HasPositionKeys)
		{
			translation = Key(c.PositionKeys, ticks);
		}
		if (c.HasRotationKeys)
		{
			rotation = KeyRotation(c.RotationKeys, ticks);
		}
		if (c.HasScalingKeys)
		{
			scale = Key(c.ScalingKeys, ticks);
		}
		return System.Numerics.Matrix4x4.CreateScale(scale) * System.Numerics.Matrix4x4.CreateFromQuaternion(rotation) * System.Numerics.Matrix4x4.CreateTranslation(translation);
	}

	private static System.Numerics.Matrix4x4 Compose(List<Node> chain, Dictionary<string, NodeAnimationChannel> byNode, double ticks, Dictionary<string, NodeAnimationChannel>? own = null)
	{
		System.Numerics.Matrix4x4 identity = System.Numerics.Matrix4x4.Identity;
		for (int num = chain.Count - 1; num >= 0; num--)
		{
			Node node = chain[num];
			System.Numerics.Matrix4x4 matrix4x = (byNode.TryGetValue(node.Name, out NodeAnimationChannel value) ? Sample(value, M(node.Transform), ticks) : M(node.Transform));
			if (num == chain.Count - 1 && own != null)
			{
				System.Numerics.Matrix4x4.Decompose(matrix4x, out var scale, out var rotation, out var translation);
				if (own.TryGetValue("Translation", out NodeAnimationChannel value2) && value2.HasPositionKeys)
				{
					translation = Key(value2.PositionKeys, ticks);
				}
				if (own.TryGetValue("Rotation", out NodeAnimationChannel value3) && value3.HasRotationKeys)
				{
					rotation = KeyRotation(value3.RotationKeys, ticks);
				}
				if (own.TryGetValue("Scaling", out NodeAnimationChannel value4) && value4.HasScalingKeys)
				{
					scale = Key(value4.ScalingKeys, ticks);
				}
				matrix4x = System.Numerics.Matrix4x4.CreateScale(scale) * System.Numerics.Matrix4x4.CreateFromQuaternion(rotation) * System.Numerics.Matrix4x4.CreateTranslation(translation);
			}
			identity *= matrix4x;
		}
		return identity;
	}

	[GeneratedRegex("^(.*)_\\$AssimpFbx\\$_(Translation|Rotation|Scaling)$")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex HelperChannel()
	{
		return _003CRegexGenerator_g_003EF0CF251E3228AEB9E898D12995E545833DFAF0ED93038949314D4FFCA19B28029__HelperChannel_0.Instance;
	}

	private static Vector3 Key(List<VectorKey> keys, double t)
	{
		if (keys.Count == 1 || t <= keys[0].Time)
		{
			return V(keys[0].Value);
		}
		List<VectorKey> list = keys;
		if (t >= list[list.Count - 1].Time)
		{
			List<VectorKey> list2 = keys;
			return V(list2[list2.Count - 1].Value);
		}
		int num = Search(keys.Count, (int k) => keys[k].Time, t);
		VectorKey vectorKey = keys[num];
		VectorKey vectorKey2 = keys[num + 1];
		float amount = ((vectorKey2.Time > vectorKey.Time) ? ((float)((t - vectorKey.Time) / (vectorKey2.Time - vectorKey.Time))) : 0f);
		return Vector3.Lerp(V(vectorKey.Value), V(vectorKey2.Value), amount);
	}

	private static System.Numerics.Quaternion KeyRotation(List<QuaternionKey> keys, double t)
	{
		if (keys.Count == 1 || t <= keys[0].Time)
		{
			return Q(keys[0].Value);
		}
		List<QuaternionKey> list = keys;
		if (t >= list[list.Count - 1].Time)
		{
			List<QuaternionKey> list2 = keys;
			return Q(list2[list2.Count - 1].Value);
		}
		int num = Search(keys.Count, (int k) => keys[k].Time, t);
		QuaternionKey quaternionKey = keys[num];
		QuaternionKey quaternionKey2 = keys[num + 1];
		float amount = ((quaternionKey2.Time > quaternionKey.Time) ? ((float)((t - quaternionKey.Time) / (quaternionKey2.Time - quaternionKey.Time))) : 0f);
		return System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.Slerp(Q(quaternionKey.Value), Q(quaternionKey2.Value), amount));
		static System.Numerics.Quaternion Q(Assimp.Quaternion q)
		{
			return System.Numerics.Quaternion.Normalize(new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
		}
	}

	private static int Search(int count, Func<int, double> time, double t)
	{
		int num = 0;
		int num2 = count - 1;
		while (num2 - num > 1)
		{
			int num3 = (num + num2) / 2;
			if (time(num3) <= t)
			{
				num = num3;
			}
			else
			{
				num2 = num3;
			}
		}
		return num;
	}

	private static Vector3 V(Vector3D v)
	{
		return new Vector3(v.X, v.Y, v.Z);
	}

	private static System.Numerics.Matrix4x4 Inverse(System.Numerics.Matrix4x4 m)
	{
		if (!System.Numerics.Matrix4x4.Invert(m, out var result))
		{
			return System.Numerics.Matrix4x4.Identity;
		}
		return result;
	}

	private static System.Numerics.Matrix4x4 MeshSpace(Scene scene, List<Node> nodes, Dictionary<Node, System.Numerics.Matrix4x4> world, string bone)
	{
		int m;
		for (m = 0; m < scene.MeshCount; m++)
		{
			if (scene.Meshes[m].Bones.Any((Bone b) => b.Name == bone))
			{
				Node node = nodes.FirstOrDefault((Node n) => n.MeshIndices.Contains(m));
				if (node != null)
				{
					return world[node];
				}
			}
		}
		return System.Numerics.Matrix4x4.Identity;
	}

	private static string Unique(string name, List<SourceBone> bones)
	{
		if (string.IsNullOrEmpty(name))
		{
			name = "bone";
		}
		string n = name;
		int num = 2;
		while (bones.Any((SourceBone b) => b.Name == n))
		{
			n = $"{name} ({num++})";
		}
		return n;
	}

	private static SourceClip Rebase(SourceSkeleton skeleton, SourceClip clip, List<Node> kept, Func<Node, Node?> keptParent, Dictionary<Node, System.Numerics.Matrix4x4> nodeWorld)
	{
		Dictionary<int, SourceTrack> dictionary = clip.Tracks.ToDictionary((SourceTrack t) => t.Bone);
		System.Numerics.Matrix4x4[] array = new System.Numerics.Matrix4x4[kept.Count];
		for (int num = 0; num < kept.Count; num++)
		{
			Node node = keptParent(kept[num]);
			array[num] = ((node != null) ? (nodeWorld[kept[num]] * Inverse(nodeWorld[node])) : nodeWorld[kept[num]]);
		}
		Vector3[][] array2 = new Vector3[kept.Count][];
		System.Numerics.Quaternion[][] array3 = new System.Numerics.Quaternion[kept.Count][];
		for (int num2 = 0; num2 < kept.Count; num2++)
		{
			array2[num2] = new Vector3[clip.Frames];
			array3[num2] = new System.Numerics.Quaternion[clip.Frames];
		}
		System.Numerics.Matrix4x4[] array4 = new System.Numerics.Matrix4x4[kept.Count];
		for (int num3 = 0; num3 < clip.Frames; num3++)
		{
			for (int num4 = 0; num4 < kept.Count; num4++)
			{
				System.Numerics.Matrix4x4 matrix4x;
				if (!dictionary.TryGetValue(num4, out var value))
				{
					matrix4x = array[num4];
				}
				else
				{
					Vector3[]? scale = value.Scale;
					matrix4x = System.Numerics.Matrix4x4.CreateScale((scale != null) ? scale[num3] : Vector3.One) * System.Numerics.Matrix4x4.CreateFromQuaternion(value.Rotation[num3]) * System.Numerics.Matrix4x4.CreateTranslation(value.Translation[num3]);
				}
				System.Numerics.Matrix4x4 matrix4x2 = matrix4x;
				int parent = skeleton.Bones[num4].Parent;
				array4[num4] = ((parent >= 0) ? (matrix4x2 * array4[parent]) : matrix4x2);
			}
			for (int num5 = 0; num5 < kept.Count; num5++)
			{
				int parent2 = skeleton.Bones[num5].Parent;
				System.Numerics.Matrix4x4.Decompose((parent2 >= 0) ? (array4[num5] * Inverse(array4[parent2])) : array4[num5], out var _, out var rotation, out var translation);
				array2[num5][num3] = translation;
				array3[num5][num3] = System.Numerics.Quaternion.Normalize(rotation);
			}
		}
		List<SourceTrack> list = new List<SourceTrack>();
		for (int num6 = 0; num6 < kept.Count; num6++)
		{
			for (int num7 = 1; num7 < clip.Frames; num7++)
			{
				if (System.Numerics.Quaternion.Dot(array3[num6][num7 - 1], array3[num6][num7]) < 0f)
				{
					array3[num6][num7] = -array3[num6][num7];
				}
			}
			list.Add(new SourceTrack(num6, array2[num6], array3[num6], null));
		}
		return clip with
		{
			Tracks = list.ToArray()
		};
	}
}
