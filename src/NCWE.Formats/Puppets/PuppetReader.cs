// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using NCWE.Core;
using NCWE.Core.Puppets;
using SharpGLTF.Schema2;
using SharpGLTF.Transforms;
using WolvenKit.Common;
using WolvenKit.Core.Interfaces;
using WolvenKit.Modkit.RED4;
using WolvenKit.Modkit.RED4.GeneralStructs;
using WolvenKit.Modkit.RED4.RigFile;
using WolvenKit.Modkit.RED4.Tools;
using WolvenKit.RED4.Archive.CR2W;
using WolvenKit.RED4.Types;

namespace NCWE.Formats.Puppets;

public sealed class PuppetReader(GameArchiveIndex index)
{
	private sealed class PuppetLog : ILoggerService
	{
		public List<string> Messages { get; } = new List<string>();

		public LoggerVerbosity LoggerVerbosity { get; private set; }

		public void SetLoggerVerbosity(LoggerVerbosity verbosity)
		{
			LoggerVerbosity = verbosity;
		}

		public void Info(string text)
		{
		}

		public void Success(string text)
		{
		}

		public void Debug(string text)
		{
		}

		public void Warning(string text)
		{
			Messages.Add(text);
		}

		public void Error(string text)
		{
			Messages.Add(text);
		}

		public void Error(Exception exception)
		{
			Messages.Add(exception.Message);
		}
	}

	public PuppetModel ReadModel(PuppetModelSource source, CancellationToken cancellation = default(CancellationToken))
	{
		List<RawArmature> list = new List<RawArmature>();
		string[] rigs = source.Rigs;
		foreach (string text in rigs)
		{
			cancellation.ThrowIfCancellationRequested();
			using CR2WFile cr2w = index.ReadFile(text) ?? throw new FileNotFoundException("Puppet rig is missing: " + text);
			list.Add(RIG.ProcessRig(cr2w) ?? throw new InvalidDataException("Invalid puppet rig: " + text));
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("The puppet needs a rig.");
		}
		RawArmature combined = RIG.CombineRigs(list);
		ArgumentNullException.ThrowIfNull(combined.Names, "combined.Names");
		ArgumentNullException.ThrowIfNull(combined.Parent, "combined.Parent");
		ModelRoot model = ModelRoot.CreateModel();
		Dictionary<int, Node> nodes = RIG.ExportNodes(ref model, combined);
		PuppetSkeleton puppetSkeleton = new PuppetSkeleton(Enumerable.Range(0, combined.BoneCount).Select((int num4) =>
		{
			AffineTransform localTransform = nodes[num4].LocalTransform;
			return new PuppetBone(combined.Names[num4], combined.Parent[num4], new BonePose(localTransform.Translation, localTransform.Rotation, localTransform.Scale));
		}));
		List<PuppetMeshPart> list2 = new List<PuppetMeshPart>();
		Span<float> span = stackalloc float[8];
		Span<float> span2 = stackalloc float[8];
		PuppetMeshSource[] meshes = source.Meshes;
		foreach (PuppetMeshSource puppetMeshSource in meshes)
		{
			cancellation.ThrowIfCancellationRequested();
			using CR2WFile cR2WFile = index.ReadFile(puppetMeshSource.Path) ?? throw new FileNotFoundException("Puppet mesh is missing: " + puppetMeshSource.Path);
			if (!(cR2WFile.RootChunk is CMesh { RenderResourceBlob: { Chunk: rendRenderMeshBlob chunk } } cMesh))
			{
				throw new InvalidDataException("Puppet resource is not a renderable mesh.");
			}
			using MemoryStream gfs = new MemoryStream(chunk.RenderBuffer.Buffer.GetBytes());
			List<RawMeshContainer> meshes2 = MeshTools.ContainRawMesh(gfs, MeshTools.GetMeshesinfo(chunk, cMesh), lodFilter: true, puppetMeshSource.ChunkMask);
			MeshTools.UpdateSkinningParamCloth(ref meshes2, cR2WFile);
			MeshTools.UpdateMeshJoints(ref meshes2, combined, MeshTools.GetOrphanRig(cMesh), puppetMeshSource.Path);
			foreach (RawMeshContainer item in meshes2)
			{
				System.Numerics.Vector3[] positions = item.positions;
				if (positions == null || positions.Length <= 0)
				{
					continue;
				}
				uint[] indices = item.indices;
				if (indices == null || indices.Length <= 0)
				{
					continue;
				}
				uint weightCount = item.weightCount;
				if ((weightCount < 1 || weightCount > 8) ? true : false)
				{
					throw new NotSupportedException("Puppet meshes need one to eight skin weights per vertex.");
				}
				if (item.normals?.Length != item.positions.Length || item.weights == null || item.boneindices == null)
				{
					throw new InvalidDataException("Puppet mesh is missing normals or skin data.");
				}
				MeshVertex[] array = new MeshVertex[item.positions.Length];
				PuppetWeights[] array2 = new PuppetWeights[array.Length];
				for (int num = 0; num < array.Length; num++)
				{
					array[num] = new MeshVertex(item.positions[num], item.normals[num]);
					span.Clear();
					span2.Clear();
					float num2 = 0f;
					for (int num3 = 0; num3 < item.weightCount; num3++)
					{
						span[num3] = item.weights[num, num3];
						span2[num3] = (int)item.boneindices[num, num3];
						num2 += span[num3];
						if (!float.IsFinite(span[num3]) || span[num3] < 0f || span2[num3] >= (float)puppetSkeleton.Bones.Length)
						{
							throw new InvalidDataException("Invalid puppet skin weight.");
						}
					}
					if (num2 < 1E-06f)
					{
						throw new InvalidDataException("Puppet vertex has no skin influence.");
					}
					array2[num] = new PuppetWeights(new System.Numerics.Vector4(span2[0], span2[1], span2[2], span2[3]), new System.Numerics.Vector4(span[0], span[1], span[2], span[3]) / num2, new System.Numerics.Vector4(span2[4], span2[5], span2[6], span2[7]), new System.Numerics.Vector4(span[4], span[5], span[6], span[7]) / num2);
				}
				MeshPart meshPart = new MeshPart(item.name ?? puppetMeshSource.Path, item.lod, array, item.indices)
				{
					OneSided = false
				};
				meshPart.Validate();
				list2.Add(new PuppetMeshPart(meshPart, array2, puppetMeshSource.Color));
			}
		}
		if (list2.Count == 0)
		{
			throw new InvalidDataException("Puppet has no visible geometry.");
		}
		string name = source.Name;
		string rig = source.Rigs[0];
		PuppetMeshPart[] parts = list2.ToArray();
		List<string> list3 = new List<string>();
		list3.AddRange(source.Rigs);
		list3.AddRange(source.Meshes.Select((PuppetMeshSource m) => m.Path));
		return new PuppetModel(name, rig, puppetSkeleton, parts, list3.ToArray());
	}

	public PuppetClip ReadClip(string resource, string animation, bool rootMotion = true, CancellationToken cancellation = default(CancellationToken))
	{
		cancellation.ThrowIfCancellationRequested();
		using CR2WFile cR2WFile = index.ReadFile(resource) ?? throw new FileNotFoundException("Animation bank is missing: " + resource);
		if (!(cR2WFile.RootChunk is animAnimSet animAnimSet2))
		{
			throw new InvalidDataException("Resource is not an animation bank.");
		}
		CHandle<animAnimSetEntry> cHandle = animAnimSet2.Animations.FirstOrDefault((CHandle<animAnimSetEntry> a) => a.Chunk?.Animation.Chunk?.Name.ToString() == animation) ?? throw new InvalidDataException($"Animation '{animation}' is absent from {resource}.");
		string text = animAnimSet2.Rig.DepotPath.GetResolvedText() ?? throw new InvalidDataException("Animation bank has no resolved rig path.");
		using CR2WFile rigFile = index.ReadFile(text) ?? throw new FileNotFoundException("Animation rig is missing: " + text);
		animAnimSet2.Animations = new CArray<CHandle<animAnimSetEntry>> { cHandle };
		PuppetLog puppetLog = new PuppetLog();
		ModTools modTools = new ModTools(puppetLog, null, null, null, null, null);
		ModelRoot gltfModel = ModelRoot.CreateModel();
		if (!modTools.GetAnimation(cR2WFile, rigFile, resource, ref gltfModel, includeRig: true, additiveAddRelative: true, rootMotion) || gltfModel.LogicalAnimations.Count != 1)
		{
			throw new InvalidDataException("The native animation could not be decoded.");
		}
		cancellation.ThrowIfCancellationRequested();
		SharpGLTF.Schema2.Animation animation2 = gltfModel.LogicalAnimations[0];
		string name = gltfModel.LogicalSkins[0].GetJoint(0).Joint.Name;
		Dictionary<string, PuppetBoneAnimation> dictionary = new Dictionary<string, PuppetBoneAnimation>(StringComparer.Ordinal);
		foreach (AnimationChannel channel in animation2.Channels)
		{
			string name2 = channel.TargetNode.Name;
			PuppetBoneAnimation puppetBoneAnimation = dictionary.GetValueOrDefault(name2) ?? new PuppetBoneAnimation(name2);
			float timeScale = ((rootMotion && name2 == name && cHandle.Chunk.Animation.Chunk.MotionExtraction?.Chunk is animSplineCompressedMotionExtraction animSplineCompressedMotionExtraction2) ? ((float)animSplineCompressedMotionExtraction2.Duration) : 1f);
			if (channel.TargetNodePath == PropertyPath.translation)
			{
				puppetBoneAnimation = puppetBoneAnimation with
				{
					Translation = Track(channel.GetTranslationSampler(), timeScale)
				};
			}
			else if (channel.TargetNodePath == PropertyPath.rotation)
			{
				puppetBoneAnimation = puppetBoneAnimation with
				{
					Rotation = Track(channel.GetRotationSampler(), timeScale)
				};
			}
			else if (channel.TargetNodePath == PropertyPath.scale)
			{
				puppetBoneAnimation = puppetBoneAnimation with
				{
					Scale = Track(channel.GetScaleSampler())
				};
			}
			dictionary[name2] = puppetBoneAnimation;
		}
		return new PuppetClip(animation, resource, text, cHandle.Chunk.Animation.Chunk.Duration, dictionary.Values.ToArray())
		{
			HasRootMotion = (rootMotion && cHandle.Chunk.Animation.Chunk.MotionExtraction?.Chunk != null),
			Diagnostics = puppetLog.Messages.ToArray()
		};
	}

	private static PuppetTrack<T> Track<T>(IAnimationSampler<T> sampler, float timeScale = 1f) where T : struct
	{
		return new PuppetTrack<T>(from k in sampler.GetLinearKeys()
			select new PuppetKey<T>(k.Key * timeScale, k.Value), (sampler.InterpolationMode == AnimationInterpolationMode.STEP) ? PuppetInterpolation.Step : PuppetInterpolation.Linear);
	}
}
