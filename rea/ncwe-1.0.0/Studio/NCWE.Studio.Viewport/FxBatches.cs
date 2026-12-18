using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Render;

namespace NCWE.Studio.Viewport;

internal static class FxBatches
{
	[ThreadStatic]
	private static int[]? _order;

	[ThreadStatic]
	private static uint[]? _birth;

	public static void Collect(FxPlayback playback, Dictionary<(FxEmitterInstance Emitter, int Mesh), ParticleBatch> cache, in Matrix4x4 toWorld, List<ParticleBatch> output, ref int particles, int budget)
	{
		Vector3 centre = Coordinates.GameToView(toWorld.Translation);
		foreach (FxSystemInstance system in playback.Systems)
		{
			FxEmitterInstance[] emitters = system.Emitters;
			foreach (FxEmitterInstance fxEmitterInstance in emitters)
			{
				if (fxEmitterInstance.Count == 0 || particles + fxEmitterInstance.Count > budget || !fxEmitterInstance.Emitter.Drawable)
				{
					continue;
				}
				bool flag = fxEmitterInstance.Emitter.Drawer == FxDrawer.Mesh;
				int num = ((!flag) ? 1 : fxEmitterInstance.Emitter.Meshes.Length);
				for (int j = 0; j < num; j++)
				{
					if (!cache.TryGetValue((fxEmitterInstance, j), out ParticleBatch value))
					{
						(FxEmitterInstance, int) key = (fxEmitterInstance, j);
						ParticleBatch particleBatch = new ParticleBatch
						{
							Emitter = fxEmitterInstance.Emitter,
							Mesh = (flag ? CustomMeshInfo.Fnv1a64(fxEmitterInstance.Emitter.Meshes[j]) : 0)
						};
						value = particleBatch;
						cache[key] = particleBatch;
					}
					if (flag)
					{
						FillMeshes(value, fxEmitterInstance, j, in toWorld, centre);
					}
					else
					{
						Fill(value, fxEmitterInstance, in toWorld, centre);
					}
					if (value.Count != 0)
					{
						particles += value.Count;
						output.Add(value);
					}
				}
			}
		}
		if (cache.Count <= 64)
		{
			return;
		}
		foreach (var item in cache.Keys.Where(((FxEmitterInstance Emitter, int Mesh) e) => e.Emitter.Finished).ToList())
		{
			cache.Remove(item);
		}
	}

	private static void Fill(ParticleBatch batch, FxEmitterInstance emitter, in Matrix4x4 toWorld, Vector3 centre)
	{
		int count = emitter.Count;
		FxEmitter emitter2 = emitter.Emitter;
		if (emitter2.Ribbon)
		{
			FillRibbon(batch, emitter, in toWorld, centre);
			return;
		}
		if (batch.Instances.Length < count)
		{
			batch.Instances = new ParticleInstance[Math.Max(count, Math.Min(emitter2.MaxParticles, 4096))];
		}
		batch.Count = count;
		batch.Center = centre;
		bool flag = emitter2.Drawer == FxDrawer.MotionBlur;
		if (emitter2.Drawer == FxDrawer.EmitterOrientation)
		{
			Vector3 orientation = emitter2.Orientation;
			Matrix4x4 matrix = Matrix4x4.CreateFromQuaternion(new EulerAngles(orientation.Y, orientation.X, orientation.Z).ToQuaternion()) * toWorld;
			batch.PlaneU = Coordinates.GameToView(Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitX, matrix)));
			batch.PlaneV = Coordinates.GameToView(Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, matrix)));
		}
		for (int i = 0; i < count; i++)
		{
			ref FxParticle reference = ref emitter.Particles[i];
			ref ParticleInstance reference2 = ref batch.Instances[i];
			reference2.Position = Coordinates.GameToView(emitter.WorldPosition(in reference, in toWorld));
			reference2.Rotation = reference.Rotation;
			reference2.Size = new Vector2(MathF.Abs(reference.Size.X), MathF.Abs(reference.Size.Y));
			reference2.Frame = reference.Frame;
			reference2.Color = new Vector4(reference.Color, reference.Alpha);
			reference2.Pivot = emitter2.PivotOffset;
			if (flag)
			{
				Vector3 vector = (reference2.Axis = Coordinates.GameToView(emitter.WorldDirection(reference.Velocity, in toWorld)));
				reference2.Stretch = 1f + vector.Length() * emitter2.StretchPerVelocity;
			}
			else
			{
				reference2.Axis = default;
				reference2.Stretch = 1f;
			}
		}
	}

	private static void FillRibbon(ParticleBatch batch, FxEmitterInstance emitter, in Matrix4x4 toWorld, Vector3 centre)
	{
		int count = emitter.Count;
		FxEmitter emitter2 = emitter.Emitter;
		batch.Center = centre;
		batch.Count = 0;
		if (count >= 2)
		{
			if (_order == null || _order.Length < count)
			{
				_order = new int[Math.Max(count, 256)];
				_birth = new uint[_order.Length];
			}
			int[] order = _order;
			uint[] birth = _birth;
			FxParticle[] particles = emitter.Particles;
			for (int i = 0; i < count; i++)
			{
				order[i] = i;
				birth[i] = uint.MaxValue - particles[i].Order;
			}
			Array.Sort(birth, order, 0, count);
			if (batch.Instances.Length < count)
			{
				batch.Instances = new ParticleInstance[Math.Max(count, Math.Min(emitter2.MaxParticles, 4096))];
			}
			float num = 0f;
			float texturesPerUnit = emitter2.TexturesPerUnit;
			Vector3 vector = Coordinates.GameToView(emitter.WorldPosition(in particles[order[0]], in toWorld));
			for (int j = 1; j < count; j++)
			{
				ref FxParticle reference = ref particles[order[j - 1]];
				ref FxParticle reference2 = ref particles[order[j]];
				Vector3 vector2 = Coordinates.GameToView(emitter.WorldPosition(in reference2, in toWorld));
				float num2 = Vector3.Distance(vector, vector2);
				ref ParticleInstance reference3 = ref batch.Instances[batch.Count++];
				reference3.Position = vector;
				reference3.Axis = vector2 - vector;
				reference3.Pivot = 0f;
				reference3.Size = new Vector2(MathF.Abs(reference.Size.X), MathF.Abs(reference2.Size.X));
				reference3.Frame = num * texturesPerUnit;
				num += num2;
				reference3.Stretch = num * texturesPerUnit;
				reference3.Color = new Vector4(reference.Color, reference.Alpha);
				reference3.Rotation = reference2.Alpha;
				vector = vector2;
			}
		}
	}

	private static void FillMeshes(ParticleBatch batch, FxEmitterInstance emitter, int mesh, in Matrix4x4 toWorld, Vector3 centre)
	{
		FxEmitter emitter2 = emitter.Emitter;
		int count = 0;
		if (batch.Instances.Length < emitter.Count)
		{
			batch.Instances = new ParticleInstance[Math.Max(emitter.Count, Math.Min(emitter2.MaxParticles, 4096))];
		}
		batch.Center = centre;
		Quaternion quaternion = Quaternion.CreateFromRotationMatrix(toWorld);
		for (int i = 0; i < emitter.Count; i++)
		{
			ref FxParticle reference = ref emitter.Particles[i];
			if (emitter2.Meshes.Length <= 1 || reference.Mesh == mesh)
			{
				ref ParticleInstance reference2 = ref batch.Instances[count++];
				reference2.Position = Coordinates.GameToView(emitter.WorldPosition(in reference, in toWorld));
				reference2.Size = new Vector2(MathF.Abs(reference.Size.X), MathF.Abs(reference.Size.Z));
				reference2.Frame = MathF.Abs(reference.Size.Y);
				reference2.Rotation = 0f;
				reference2.Stretch = 1f;
				reference2.Color = new Vector4(Vector3.Clamp(reference.Color, Vector3.Zero, Vector3.One), reference.Alpha);
				Quaternion quaternion2;
				if (emitter2.MeshOrientation == FxMeshOrientation.NoRotation)
				{
					quaternion2 = quaternion;
				}
				else if (emitter2.MeshOrientation == FxMeshOrientation.MovementDirection)
				{
					Vector3 value = emitter.WorldDirection(reference.Velocity, in toWorld);
					quaternion2 = ((value.LengthSquared() > 1E-08f) ? Between(Vector3.UnitY, Vector3.Normalize(value)) : quaternion);
				}
				else
				{
					quaternion2 = quaternion * new EulerAngles(reference.Rotation3D.Z * (180f / (float)Math.PI), reference.Rotation3D.X * (180f / (float)Math.PI), reference.Rotation3D.Y * (180f / (float)Math.PI)).ToQuaternion();
				}
				reference2.Axis = Coordinates.GameToView(new Vector3(quaternion2.X, quaternion2.Y, quaternion2.Z));
				reference2.Pivot = quaternion2.W;
			}
		}
		batch.Count = count;
	}

	private static Quaternion Between(Vector3 from, Vector3 to)
	{
		float num = Vector3.Dot(from, to);
		if (num < -0.9999f)
		{
			return Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)Math.PI);
		}
		return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + num));
	}

	public static string Coverage(FxSystem system)
	{
		int num = system.Emitters.Count((FxEmitter e) => e.Drawable);
		if (num != system.Emitters.Length)
		{
			return Loc.F("{0} of {1} emitters shown", num, system.Emitters.Length);
		}
		return Loc.F("{0} emitters", num);
	}
}
