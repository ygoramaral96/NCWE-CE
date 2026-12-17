// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;

namespace NCWE.Core;

public readonly record struct RoadProfile(float CarriageLeft, float CarriageRight, float OuterLeft, float OuterRight, float Curb)
{
	public bool SidewalkLeft
	{
		get
		{
			if (Curb > 0.05f)
			{
				return OuterLeft > CarriageLeft + 0.3f;
			}
			return false;
		}
	}

	public bool SidewalkRight
	{
		get
		{
			if (Curb > 0.05f)
			{
				return OuterRight > CarriageRight + 0.3f;
			}
			return false;
		}
	}

	public float Carriage => MathF.Max(CarriageLeft, CarriageRight);

	public float Outer => MathF.Max(OuterLeft, OuterRight);

	public RoadProfile Mirrored => new RoadProfile(CarriageRight, CarriageLeft, OuterRight, OuterLeft, Curb);

	private const float SidewalkHeight = 0.35f;

	public static RoadProfile Flat(float half)
	{
		return new RoadProfile(half, half, half, half, 0f);
	}

	public static RoadProfile Of(MeshAsset template, RoadBending.Axis axis)
	{
		float length = RoadBending.Length(template, axis);
		if (!(length > 0.1f))
		{
			return Flat(MathF.Max(0.5f, RoadBending.HalfWidth(template, axis)));
		}
		int count = Math.Max(2, (int)MathF.Ceiling(length / 2.5f) + 1);
		Matrix4x4[] frames = (from k in Enumerable.Range(0, count)
			select new Matrix4x4(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 1f, 0f, length * (float)k / (float)(count - 1), 0f, 1f)).ToArray();
		ImmutableArray<CollisionShape> immutableArray = RoadCollision.Shapes(RoadBending.Deform(template, frames, "profile", axis), frames);
		if (immutableArray.IsDefaultOrEmpty)
		{
			return Flat(MathF.Max(0.5f, RoadBending.HalfWidth(template, axis)));
		}
		float road = ((IEnumerable<CollisionShape>)immutableArray).Min((Func<CollisionShape, float>)Top);
		CollisionShape[] array = immutableArray.Where((CollisionShape s) => Top(s) <= road + 0.08f).ToArray();
		CollisionShape[] array2 = immutableArray.Where((CollisionShape s) => Top(s) > road + 0.08f && Top(s) <= road + 0.35f).ToArray();
		float num = MathF.Max(0.5f, 0f - array.Min((CollisionShape s) => s.Position.X - s.Size.X));
		float num2 = MathF.Max(0.5f, array.Max((CollisionShape s) => s.Position.X + s.Size.X));
		CollisionShape[] source = array.Concat(array2).ToArray();
		float outerLeft = MathF.Max(num, 0f - source.Min((CollisionShape s) => s.Position.X - s.Size.X));
		float outerRight = MathF.Max(num2, source.Max((CollisionShape s) => s.Position.X + s.Size.X));
		float curb = ((array2.Length == 0) ? 0f : (((IEnumerable<CollisionShape>)array2).Average((Func<CollisionShape, float>)Top) - road));
		return new RoadProfile(num, num2, outerLeft, outerRight, curb);
		static float Top(CollisionShape s)
		{
			return s.Position.Z + s.Size.Z;
		}
	}
}
