// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core.Animation;
using SharpGLTF.Schema2;
using WolvenKit.Common;
using WolvenKit.Core.Interfaces;
using WolvenKit.Modkit.RED4;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Animation;

public static class GameAnimations
{
	public sealed record Entry(string Name, float Duration, string Rig);

	private sealed class SilentLog : ILoggerService
	{
		public LoggerVerbosity LoggerVerbosity => LoggerVerbosity.Minimal;

		public void SetLoggerVerbosity(LoggerVerbosity verbosity)
		{
		}

		public void Info(string s)
		{
		}

		public void Warning(string s)
		{
		}

		public void Error(string msg)
		{
		}

		public void Error(Exception exception)
		{
		}

		public void Success(string msg)
		{
		}

		public void Debug(string msg)
		{
		}
	}

	public static IReadOnlyList<string> Banks(GameArchiveIndex index, string? filter = null)
	{
		IEnumerable<string> source = index.PathsWithExtension(".anims");
		if (!string.IsNullOrWhiteSpace(filter))
		{
			string[] words = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			source = source.Where((string p) => words.All((string w) => p.Contains(w, StringComparison.OrdinalIgnoreCase)));
		}
		List<string> list = new List<string>();
		list.AddRange(source.Order(StringComparer.OrdinalIgnoreCase));
		return new _003C_003Ez__ReadOnlyList<string>(list);
	}

	public static IReadOnlyList<Entry> Animations(GameArchiveIndex index, string bank)
	{
		using CR2WFile cR2WFile = index.ReadFile(bank) ?? throw new FileNotFoundException("The animation bank is missing: " + bank);
		if (!(cR2WFile.RootChunk is animAnimSet animAnimSet2))
		{
			throw new InvalidDataException("The resource is not an animation bank.");
		}
		string rig = animAnimSet2.Rig.DepotPath.GetResolvedText() ?? "";
		List<Entry> list = new List<Entry>();
		list.AddRange((from a in animAnimSet2.Animations
			select a.Chunk?.Animation.Chunk into a
			where a != null
			select new Entry(a.Name.ToString() ?? "", a.Duration, rig) into e
			where e.Name.Length > 0
			select e).OrderBy((Entry e) => e.Name, StringComparer.OrdinalIgnoreCase));
		return new _003C_003Ez__ReadOnlyList<Entry>(list);
	}

	public static AnimSource Read(GameArchiveIndex index, string bank, string animation, CancellationToken cancel = default(CancellationToken))
	{
		List<Node> joints;
		List<Node> order;
		HashSet<Node> seen;
		using (CR2WFile cR2WFile = index.ReadFile(bank) ?? throw new FileNotFoundException("The animation bank is missing: " + bank))
		{
			if (!(cR2WFile.RootChunk is animAnimSet animAnimSet2))
			{
				throw new InvalidDataException("The resource is not an animation bank.");
			}
			CHandle<animAnimSetEntry> cHandle = animAnimSet2.Animations.FirstOrDefault((CHandle<animAnimSetEntry> a) => a.Chunk?.Animation.Chunk?.Name.ToString() == animation) ?? throw new InvalidDataException($"There is no animation '{animation}' in {bank}.");
			string text = animAnimSet2.Rig.DepotPath.GetResolvedText() ?? throw new InvalidDataException("The bank names no rig.");
			using CR2WFile rigFile = index.ReadFile(text) ?? throw new FileNotFoundException("The animation's rig is missing: " + text);
			animAnimSet2.Animations = new CArray<CHandle<animAnimSetEntry>> { cHandle };
			ModTools modTools = new ModTools(new SilentLog(), null, null, null, null, null);
			ModelRoot gltfModel = ModelRoot.CreateModel();
			if (!modTools.GetAnimation(cR2WFile, rigFile, bank, ref gltfModel, includeRig: true, additiveAddRelative: true, incRootMotion: false) || gltfModel.LogicalAnimations.Count != 1 || gltfModel.LogicalSkins.Count == 0)
			{
				throw new InvalidDataException("The game animation could not be decoded.");
			}
			cancel.ThrowIfCancellationRequested();
			Skin skin = gltfModel.LogicalSkins[0];
			joints = (from i in Enumerable.Range(0, skin.JointsCount)
				select skin.GetJoint(i).Joint).ToList();
			order = new List<Node>();
			seen = new HashSet<Node>();
			foreach (Node item in joints)
			{
				Add(item);
			}
			Dictionary<Node, int> index2 = order.Select((Node n, int i) => (n: n, i: i)).ToDictionary(((Node n, int i) x) => x.n, ((Node n, int i) x) => x.i);
			SourceSkeleton skeleton = new SourceSkeleton(order.Select((Node n) =>
			{
				string name = n.Name;
				Node visualParent = n.VisualParent;
				int value2;
				return new SourceBone(name, (visualParent != null && index2.TryGetValue(visualParent, out value2)) ? value2 : (-1), n.LocalMatrix);
			}).ToList());
			SharpGLTF.Schema2.Animation animation2 = gltfModel.LogicalAnimations[0];
			float num = Math.Max(cHandle.Chunk.Animation.Chunk.Duration, 0.001f);
			int num2 = Math.Clamp((int)MathF.Ceiling(num * 60f) + 1, 2, 360001);
			List<SourceTrack> list = new List<SourceTrack>();
			foreach (var (key, list3) in (from c in animation2.Channels
				group c by c.TargetNode).ToDictionary((IGrouping<Node, AnimationChannel> g) => g.Key, (IGrouping<Node, AnimationChannel> g) => g.ToList()))
			{
				if (!index2.TryGetValue(key, out var value))
				{
					continue;
				}
				System.Numerics.Vector3[] array = null;
				System.Numerics.Quaternion[] array2 = null;
				System.Numerics.Vector3[] array3 = null;
				foreach (AnimationChannel item2 in list3)
				{
					if (item2.TargetNodePath == PropertyPath.translation)
					{
						array = Sample(item2.GetTranslationSampler().GetLinearKeys().ToArray(), num2, num, System.Numerics.Vector3.Lerp);
					}
					else if (item2.TargetNodePath == PropertyPath.rotation)
					{
						array2 = Sample(item2.GetRotationSampler().GetLinearKeys().ToArray(), num2, num, (System.Numerics.Quaternion a, System.Numerics.Quaternion z, float u) => AnimMath.Nlerp(a, z, u));
					}
					else if (item2.TargetNodePath == PropertyPath.scale)
					{
						array3 = Sample(item2.GetScaleSampler().GetLinearKeys().ToArray(), num2, num, System.Numerics.Vector3.Lerp);
					}
				}
				if (array2 != null)
				{
					for (int num3 = 0; num3 < num2; num3++)
					{
						array2[num3] = System.Numerics.Quaternion.Normalize(array2[num3]);
					}
				}
				if (array != null || array2 != null || array3 != null)
				{
					list.Add(new SourceTrack(value, array, array2, array3));
				}
			}
			SourceClip sourceClip = new SourceClip(animation, 60f, num2, list.ToArray());
			return new AnimSource(bank, "Cyberpunk 2077", skeleton, new SourceClip[1] { sourceClip })
			{
				Notes = new string[1] { "Game animation on " + Path.GetFileNameWithoutExtension(text) + "." }
			};
		}
		void Add(Node n)
		{
			if (joints.Contains(n) && !seen.Contains(n))
			{
				Node visualParent = n.VisualParent;
				if (visualParent != null && joints.Contains(visualParent))
				{
					Add(visualParent);
				}
				if (seen.Add(n))
				{
					order.Add(n);
				}
			}
		}
	}

	private static T[] Sample<T>((float Time, T Value)[] keys, int frames, float duration, Func<T, T, float, T> lerp)
	{
		T[] array = new T[frames];
		if (keys.Length == 0)
		{
			return array;
		}
		int i = 0;
		for (int j = 0; j < frames; j++)
		{
			float num;
			for (num = (float)j / (float)(frames - 1) * duration; i < keys.Length - 2 && num >= keys[i + 1].Time; i++)
			{
			}
			if (keys.Length == 1 || num <= keys[0].Time)
			{
				array[j] = keys[0].Value;
				continue;
			}
			if (num >= keys[^1].Time)
			{
				array[j] = keys[^1].Value;
				continue;
			}
			(float, T) tuple = keys[i];
			(float, T) tuple2 = keys[i + 1];
			float arg = ((tuple2.Item1 > tuple.Item1) ? ((num - tuple.Item1) / (tuple2.Item1 - tuple.Item1)) : 0f);
			array[j] = lerp(tuple.Item2, tuple2.Item2, arg);
		}
		return array;
	}
}
