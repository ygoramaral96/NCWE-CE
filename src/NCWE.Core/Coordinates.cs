// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core;

public static class Coordinates
{
	public static Vector3 GameToView(Vector3 p)
	{
		return new Vector3(p.X, p.Z, 0f - p.Y);
	}

	public static Vector3 ViewToGame(Vector3 p)
	{
		return new Vector3(p.X, 0f - p.Z, p.Y);
	}
}
