// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using NCWE.Core.Animation;
using NCWE.Formats.CustomMeshes;
using SharpGLTF.Schema2;
using SharpGLTF.Validation;
using WolvenKit.Common;
using WolvenKit.Common.Model.Arguments;
using WolvenKit.Common.Services;
using WolvenKit.Core.Interfaces;
using WolvenKit.Modkit.RED4;
using WolvenKit.Modkit.RED4.GeneralStructs;
using WolvenKit.Modkit.RED4.RigFile;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Animation;

public static class AnimsCooker
{
	private sealed class CookLogger : ILoggerService
	{
		public List<string> Errors { get; } = new List<string>();

		public LoggerVerbosity LoggerVerbosity { get; private set; }

		public void SetLoggerVerbosity(LoggerVerbosity verbosity)
		{
			LoggerVerbosity = verbosity;
		}

		public void Info(string s)
		{
		}

		public void Warning(string s)
		{
		}

		public void Error(string s)
		{
			Errors.Add(s);
		}

		public void Error(Exception exception)
		{
			Errors.Add(exception.Message);
		}

		public void Success(string s)
		{
		}

		public void Debug(string s)
		{
		}
	}

	public const float PositionTolerance = 0.002f;

	public const float RotationTolerance = 0.01f;

	private const float MotionShare = 0.002f;

	public static CookedAnims Cook(GameArchiveIndex index, RigAnimation animation, string animationName, CancellationToken ct = default(CancellationToken))
	{
		byte[] bytes = CookSet(index, new _003C_003Ez__ReadOnlySingleElementList<(RigAnimation, string)>((animation, animationName)), out (float, float)[] errors, ct);
		(float, float) tuple = errors[0];
		return new CookedAnims(PositionError: tuple.Item1, RotationError: tuple.Item2, Bytes: bytes, Rig: animation.Rig.Id, Joints: 71, Duration: animation.Duration);
	}

	public static byte[] CookSet(GameArchiveIndex index, IReadOnlyList<(RigAnimation Animation, string Name)> animations, CancellationToken ct = default(CancellationToken))
	{
		(float, float)[] errors;
		return CookSet(index, animations, out errors, ct);
	}

	public static byte[] CookSet(GameArchiveIndex index, IReadOnlyList<(RigAnimation Animation, string Name)> animations, out (float Position, float Rotation)[] errors, CancellationToken ct = default(CancellationToken))
	{
		int count = animations.Count;
		if ((count < 1 || count > 256) ? true : false)
		{
			throw new ArgumentException("A bank holds 1 to 256 animations.");
		}
		CyberpunkRig rig = animations[0].Animation.Rig;
		if (animations.Any(((RigAnimation Animation, string Name) a) => a.Animation.Rig.Body != rig.Body))
		{
			throw new ArgumentException("A bank's animations share one rig.");
		}
		if (animations.Select(((RigAnimation Animation, string Name) a) => a.Name).Distinct(StringComparer.Ordinal).Count() != animations.Count)
		{
			throw new ArgumentException("Two animations of the bank have the same name.");
		}
		foreach (var (rigAnimation, text) in animations)
		{
			if (string.IsNullOrWhiteSpace(text) || text.Length > 128 || text.Any((char c) =>
			{
				bool flag2 = char.IsAsciiLetterOrDigit(c);
				if (!flag2)
				{
					bool flag3 = ((c == '-' || c == '.' || c == '_') ? true : false);
					flag2 = flag3;
				}
				return !flag2;
			}))
			{
				throw new ArgumentException("An animation's game name holds 1 to 128 letters, digits, underscores, hyphens or dots: " + text);
			}
			if (rigAnimation.Frames < 2)
			{
				throw new ArgumentException("An animation needs at least two frames: " + text);
			}
		}
		ct.ThrowIfCancellationRequested();
		OodleBootstrap.LoadFromGame(index.GameDirectory);
		using CR2WFile cR2WFile = index.ReadFile(rig.DepotPath) ?? throw new FileNotFoundException("The game rig is missing from the archives.", rig.DepotPath);
		RawArmature rawArmature = RIG.ProcessRig(cR2WFile) ?? throw new InvalidDataException("The game rig could not be read: " + rig.DepotPath);
		ModelRoot modelRoot = ModelRoot.ReadGLB(new MemoryStream(WriteGlb(animations, nativeImport: true)), new ReadSettings
		{
			Validation = ValidationMode.TryFix
		});
		animAnimSet animAnimSet2 = new animAnimSet
		{
			Rig = new CResourceReference<animRig>(rig.DepotPath),
			Tags = new redTagList
			{
				Tags = new CArray<CName> { "locomotion" }
			},
			Animations = new CArray<CHandle<animAnimSetEntry>>(),
			AnimationDataChunks = new CArray<animAnimDataChunk>()
		};
		CookLogger cookLogger = new CookLogger();
		HashService hashService = new HashService(autoLoad: false);
		HookService hookService = new HookService();
		ModTools obj = new ModTools(cookLogger, null, hashService, new Red4ParserService(hashService, cookLogger, hookService), null, hookService);
		GltfImportArgs gltfImportArgs = new GltfImportArgs
		{
			ImportFormat = GltfImportAsFormat.Anims,
			Keep = true
		};
		MethodInfo methodInfo = typeof(ModTools).GetMethod("PutAnimations", BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingMethodException("This WolvenKit has no animation importer (ModTools.PutAnimations).");
		object[] array = new object[6] { animAnimSet2, rawArmature, modelRoot, "ncwe.anims.glb", rig.DepotPath, gltfImportArgs };
		bool flag;
		try
		{
			flag = (bool)methodInfo.Invoke(obj, array);
		}
		catch (TargetInvocationException ex) when (ex.InnerException != null)
		{
			throw new InvalidDataException("WolvenKit could not import the animation: " + ex.InnerException.Message, ex.InnerException);
		}
		animAnimSet2 = (animAnimSet)array[0];
		if (!flag || cookLogger.Errors.Count > 0)
		{
			throw new InvalidDataException("WolvenKit could not import the animation." + ((cookLogger.Errors.Count > 0) ? (" " + string.Join(" ", cookLogger.Errors)) : ""));
		}
		byte[] array2 = CustomCr2w.Write(animAnimSet2);
		errors = Verify(array2, cR2WFile, rig, animations);
		return array2;
	}

	private static (float, float)[] Verify(byte[] bytes, CR2WFile rigFile, CyberpunkRig rig, IReadOnlyList<(RigAnimation Animation, string Name)> animations)
	{
		using CR2WFile cR2WFile = CustomCr2w.Read(bytes);
		if (!(cR2WFile.RootChunk is animAnimSet { Rig: { DepotPath: var depotPath } } animAnimSet2))
		{
			throw new InvalidDataException("The cooked file is not an animation set.");
		}
		if (depotPath.GetResolvedText() != rig.DepotPath)
		{
			throw new InvalidDataException("The cooked set changed its rig.");
		}
		if (animAnimSet2.Animations.Count != animations.Count)
		{
			throw new InvalidDataException($"The cooked set holds {animAnimSet2.Animations.Count} animations, not {animations.Count}.");
		}
		(float, float)[] array = new (float, float)[animations.Count];
		for (int i = 0; i < animations.Count; i++)
		{
			var (rigAnimation, name) = animations[i];
			if (!((animAnimSet2.Animations.FirstOrDefault((CHandle<animAnimSetEntry> e) => e.Chunk?.Animation.Chunk?.Name.GetResolvedText() == name)?.Chunk ?? throw new InvalidDataException("The cooked set lost the animation " + name + ".")).Animation.Chunk.AnimBuffer.Chunk is animAnimationBufferCompressed animAnimationBufferCompressed2))
			{
				throw new InvalidDataException("The cooked animation is not a compressed buffer.");
			}
			if ((ushort)animAnimationBufferCompressed2.NumJoints != 71)
			{
				throw new InvalidDataException($"The cooked animation has {animAnimationBufferCompressed2.NumJoints} joints, not {71}.");
			}
			using CR2WFile cR2WFile2 = CustomCr2w.Read(bytes);
			animAnimSet animAnimSet3 = (animAnimSet)cR2WFile2.RootChunk;
			animAnimSet3.Animations = new CArray<CHandle<animAnimSetEntry>> { animAnimSet3.Animations.First((CHandle<animAnimSetEntry> e) => e.Chunk?.Animation.Chunk?.Name.GetResolvedText() == name) };
			ModelRoot gltfModel = ModelRoot.CreateModel();
			if (!new ModTools(new CookLogger(), null, null, null, null, null).GetAnimation(cR2WFile2, rigFile, name + ".anims", ref gltfModel, includeRig: true, additiveAddRelative: false, incRootMotion: false) || gltfModel.LogicalAnimations.Count != 1)
			{
				throw new InvalidDataException("The cooked animation could not be decoded again: " + name);
			}
			float num = 0f;
			float num2 = 0f;
			Dictionary<string, (IAnimationSampler<System.Numerics.Vector3>, IAnimationSampler<System.Numerics.Quaternion>)> dictionary = new Dictionary<string, (IAnimationSampler<System.Numerics.Vector3>, IAnimationSampler<System.Numerics.Quaternion>)>(StringComparer.Ordinal);
			foreach (AnimationChannel channel in gltfModel.LogicalAnimations[0].Channels)
			{
				(IAnimationSampler<System.Numerics.Vector3>, IAnimationSampler<System.Numerics.Quaternion>) valueOrDefault = dictionary.GetValueOrDefault(channel.TargetNode.Name);
				if (channel.TargetNodePath == PropertyPath.translation)
				{
					valueOrDefault.Item1 = channel.GetTranslationSampler();
				}
				else if (channel.TargetNodePath == PropertyPath.rotation)
				{
					valueOrDefault.Item2 = channel.GetRotationSampler();
				}
				dictionary[channel.TargetNode.Name] = valueOrDefault;
			}
			List<string> list = new List<string>();
			int[] joints = rig.Joints;
			foreach (int num4 in joints)
			{
				string name2 = rig.Bones[num4].Name;
				dictionary.TryGetValue(name2, out var value);
				IAnimationSampler<System.Numerics.Vector3> item = value.Item1;
				(float, System.Numerics.Vector3)[] array2 = ((item != null) ? item.GetLinearKeys().ToArray() : null);
				IAnimationSampler<System.Numerics.Quaternion> item2 = value.Item2;
				(float, System.Numerics.Quaternion)[] array3 = ((item2 != null) ? item2.GetLinearKeys().ToArray() : null);
				for (int num5 = 0; num5 < rigAnimation.Frames; num5++)
				{
					float time = (float)num5 / rigAnimation.Fps;
					System.Numerics.Vector3 vector = ((array2 != null && array2.Length > 0) ? Sample(array2, time, System.Numerics.Vector3.Lerp) : rig.Bones[num4].Translation);
					System.Numerics.Quaternion value2 = ((array3 != null && array3.Length > 0) ? Sample(array3, time, (System.Numerics.Quaternion x, System.Numerics.Quaternion y, float t) => AnimMath.Nlerp(x, y, t)) : rig.Bones[num4].Rotation);
					System.Numerics.Quaternion quaternion = System.Numerics.Quaternion.Normalize(rigAnimation.Rotations[num4][num5]);
					value2 = System.Numerics.Quaternion.Normalize(value2);
					if (System.Numerics.Quaternion.Dot(value2, quaternion) < 0f)
					{
						value2 = -value2;
					}
					float f = System.Numerics.Vector3.Distance(vector, rigAnimation.Positions[num4][num5]);
					float num6 = (float.IsFinite(f) ? MaxComponent(vector - rigAnimation.Positions[num4][num5]) : float.PositiveInfinity);
					float num7 = MathF.Max(MathF.Max(MathF.Abs(value2.X - quaternion.X), MathF.Abs(value2.Y - quaternion.Y)), MathF.Max(MathF.Abs(value2.Z - quaternion.Z), MathF.Abs(value2.W - quaternion.W)));
					num = MathF.Max(num, num6);
					num2 = MathF.Max(num2, num7);
					var (num8, num9) = Step(rigAnimation, num4, num5);
					if ((num6 > 0.002f + 0.002f * num8 || num7 > 0.01f + 0.002f * num9) && list.Count < 4)
					{
						list.Add($"{name2} at frame {num5}: {num6:G3} m, {num7:G3}");
					}
				}
			}
			if (list.Count > 0)
			{
				throw new InvalidDataException($"The cooked animation {name} differs from the edited one (position {num:G3} m, rotation {num2:G3}): " + string.Join("; ", list));
			}
			array[i] = (num, num2);
		}
		return array;
	}

	private static float MaxComponent(System.Numerics.Vector3 v)
	{
		return MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z)));
	}

	private static (float Position, float Rotation) Step(RigAnimation a, int joint, int f)
	{
		float num = 0f;
		float num2 = 0f;
		System.Numerics.Quaternion quaternion = System.Numerics.Quaternion.Normalize(a.Rotations[joint][f]);
		InlineArray2<int> buffer = default;
		buffer[0] = f - 1;
		buffer[1] = f + 1;
		ReadOnlySpan<int> readOnlySpan = buffer;
		for (int i = 0; i < readOnlySpan.Length; i++)
		{
			int num3 = readOnlySpan[i];
			if (num3 >= 0 && num3 < a.Frames)
			{
				num = MathF.Max(num, MaxComponent(a.Positions[joint][num3] - a.Positions[joint][f]));
				System.Numerics.Quaternion quaternion2 = System.Numerics.Quaternion.Normalize(a.Rotations[joint][num3]);
				if (System.Numerics.Quaternion.Dot(quaternion2, quaternion) < 0f)
				{
					quaternion2 = -quaternion2;
				}
				System.Numerics.Quaternion quaternion3 = quaternion2 - quaternion;
				num2 = MathF.Max(num2, MathF.Max(MathF.Max(MathF.Abs(quaternion3.X), MathF.Abs(quaternion3.Y)), MathF.Max(MathF.Abs(quaternion3.Z), MathF.Abs(quaternion3.W))));
			}
		}
		return (Position: num, Rotation: num2);
	}

	private static T Sample<T>((float Key, T Value)[] keys, float time, Func<T, T, float, T> lerp)
	{
		if (time <= keys[0].Key)
		{
			return keys[0].Value;
		}
		if (time >= keys[^1].Key)
		{
			return keys[^1].Value;
		}
		int num = 0;
		int num2 = keys.Length - 1;
		while (num2 - num > 1)
		{
			int num3 = (num + num2) / 2;
			if (keys[num3].Key <= time)
			{
				num = num3;
			}
			else
			{
				num2 = num3;
			}
		}
		float num4 = keys[num2].Key - keys[num].Key;
		return lerp(keys[num].Value, keys[num2].Value, (num4 > 0f) ? ((time - keys[num].Key) / num4) : 0f);
	}

	public static byte[] WriteGlb(IReadOnlyList<(RigAnimation Animation, string Name)> animations, bool nativeImport)
	{
		CyberpunkRig rig = animations[0].Animation.Rig;
		JsonObject jsonObject = (JsonObject)rig.Document.DeepClone();
		foreach (JsonNode item2 in jsonObject["nodes"].AsArray())
		{
			item2.AsObject().Remove("mesh");
		}
		foreach (JsonNode item3 in jsonObject["skins"].AsArray())
		{
			item3.AsObject().Remove("inverseBindMatrices");
		}
		jsonObject.Remove("meshes");
		jsonObject.Remove("materials");
		jsonObject.Remove("textures");
		jsonObject.Remove("images");
		jsonObject.Remove("samplers");
		jsonObject["extras"] = new JsonObject { ["ncweTargetRig"] = rig.Id };
		JsonArray jsonArray = new JsonArray();
		JsonArray accessors = new JsonArray();
		JsonArray views = new JsonArray();
		MemoryStream binary = new MemoryStream();
		try
		{
			foreach (var animation in animations)
			{
				RigAnimation a = animation.Animation;
				string item = animation.Name;
				int frames = a.Frames;
				int num = Floats(from f in Enumerable.Range(0, frames)
					select (float)f / a.Fps, 1);
				JsonArray jsonArray2 = new JsonArray();
				JsonArray jsonArray3 = new JsonArray();
				int[] joints = rig.Joints;
				foreach (int num3 in joints)
				{
					IEnumerable<System.Numerics.Quaternion> source = a.Rotations[num3].Select((System.Numerics.Quaternion q) =>
					{
						q = System.Numerics.Quaternion.Normalize(q);
						return (!nativeImport || !(q.W > 0f)) ? q : (-q);
					});
					(string, int, IEnumerable<float>)[] array = new (string, int, IEnumerable<float>)[2]
					{
						("translation", 3, a.Positions[num3].SelectMany((System.Numerics.Vector3 p) => new float[3] { p.X, p.Y, p.Z })),
						("rotation", 4, source.SelectMany((System.Numerics.Quaternion q) => new float[4] { q.X, q.Y, q.Z, q.W }))
					};
					for (int num4 = 0; num4 < array.Length; num4++)
					{
						var (text, width, values) = array[num4];
						jsonArray3.Add(new JsonObject
						{
							["sampler"] = jsonArray2.Count,
							["target"] = new JsonObject
							{
								["node"] = num3,
								["path"] = text
							}
						});
						jsonArray2.Add(new JsonObject
						{
							["input"] = num,
							["output"] = Floats(values, width),
							["interpolation"] = "LINEAR"
						});
					}
				}
				JsonObject jsonObject2 = new JsonObject
				{
					["name"] = item,
					["channels"] = jsonArray3,
					["samplers"] = jsonArray2
				};
				jsonObject2["extras"] = JsonNode.Parse("{\"schema\":{\"type\":\"wkit.cp2077.gltf.anims\",\"version\":5},\"animationType\":\"Normal\",\"rootMotionType\":\"Unknown\",\r\n\"frameClamping\":false,\"frameClampingStartFrame\":-1,\"frameClampingEndFrame\":-1,\"numExtraJoints\":0,\"numExtraTracks\":0,\r\n\"constTrackKeys\":[],\"trackKeys\":[],\"fallbackFrameIndices\":[],\"animEvents\":[],\r\n\"optimizationHints\":{\"preferSIMD\":false,\"maxRotationCompression\":0,\"simdQuantizationBits\":0}}");
				jsonArray.Add(jsonObject2);
			}
			jsonObject["animations"] = jsonArray;
			jsonObject["accessors"] = accessors;
			jsonObject["bufferViews"] = views;
			jsonObject["buffers"] = new JsonArray((JsonNode)new JsonObject { ["byteLength"] = (int)binary.Length });
			byte[] bytes = Encoding.UTF8.GetBytes(jsonObject.ToJsonString());
			int num5 = (bytes.Length + 3) & -4;
			int num6 = ((int)binary.Length + 3) & -4;
			using MemoryStream memoryStream = new MemoryStream();
			using BinaryWriter binaryWriter = new BinaryWriter(memoryStream);
			binaryWriter.Write(1179937895u);
			binaryWriter.Write(2);
			binaryWriter.Write(28 + num5 + num6);
			binaryWriter.Write(num5);
			binaryWriter.Write(1313821514u);
			binaryWriter.Write(bytes);
			for (int num7 = bytes.Length; num7 < num5; num7++)
			{
				binaryWriter.Write((byte)32);
			}
			binaryWriter.Write(num6);
			binaryWriter.Write(5130562u);
			binaryWriter.Write(binary.ToArray());
			for (int num8 = (int)binary.Length; num8 < num6; num8++)
			{
				binaryWriter.Write((byte)0);
			}
			binaryWriter.Flush();
			return memoryStream.ToArray();
		}
		finally
		{
			if (binary != null)
			{
				((IDisposable)binary).Dispose();
			}
		}
		int Floats(IEnumerable<float> source2, int num9, bool bounds = false)
		{
			float[] v = source2.ToArray();
			if (v.Length == 0 || v.Length % num9 != 0 || v.Any((float x) => !float.IsFinite(x)))
			{
				throw new InvalidDataException("An animation value is not a number.");
			}
			int num10 = (int)binary.Length;
			using (BinaryWriter binaryWriter2 = new BinaryWriter(binary, Encoding.UTF8, leaveOpen: true))
			{
				float[] array2 = v;
				foreach (float value in array2)
				{
					binaryWriter2.Write(value);
				}
			}
			views.Add(new JsonObject
			{
				["buffer"] = 0,
				["byteOffset"] = num10,
				["byteLength"] = v.Length * 4
			});
			JsonObject jsonObject3 = new JsonObject
			{
				["bufferView"] = views.Count - 1,
				["componentType"] = 5126,
				["count"] = v.Length / num9
			};
			JsonObject jsonObject4 = jsonObject3;
			jsonObject4["type"] = num9 switch
			{
				1 => "SCALAR", 
				3 => "VEC3", 
				_ => "VEC4", 
			};
			JsonObject jsonObject5 = jsonObject3;
			if (bounds || num9 == 1)
			{
				jsonObject5["min"] = new JsonArray(new ReadOnlySpan<JsonNode>(Enumerable.Range(0, num9).Select((Func<int, JsonNode>)((int c) => JsonValue.Create(Enumerable.Range(0, v.Length / num9).Min((int i) => v[i * num9 + c])))).ToArray()));
				jsonObject5["max"] = new JsonArray(new ReadOnlySpan<JsonNode>(Enumerable.Range(0, num9).Select((Func<int, JsonNode>)((int c) => JsonValue.Create(Enumerable.Range(0, v.Length / num9).Max((int i) => v[i * num9 + c])))).ToArray()));
			}
			accessors.Add(jsonObject5);
			return accessors.Count - 1;
		}
	}
}
