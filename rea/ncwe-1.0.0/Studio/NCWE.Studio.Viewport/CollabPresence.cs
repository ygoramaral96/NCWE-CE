using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ImGuiNET;
using NCWE.Core;

namespace NCWE.Studio.Viewport;

internal sealed class CollabPresence
{
	private const float Near = 0.05f;

	private static readonly Vector4[] Palette = new Vector4[8]
	{
		new Vector4(1f, 0.62f, 0.25f, 1f),
		new Vector4(0.45f, 0.9f, 0.45f, 1f),
		new Vector4(0.95f, 0.45f, 0.85f, 1f),
		new Vector4(1f, 0.85f, 0.3f, 1f),
		new Vector4(0.45f, 0.75f, 1f, 1f),
		new Vector4(1f, 0.45f, 0.45f, 1f),
		new Vector4(0.6f, 1f, 0.85f, 1f),
		new Vector4(0.75f, 0.6f, 1f, 1f)
	};

	private IReadOnlyList<CollabPeer> _peers = Array.Empty<CollabPeer>();

	private readonly Dictionary<string, (Vector3 Eye, Vector3 Forward)> _shown = new Dictionary<string, (Vector3, Vector3)>(StringComparer.Ordinal);

	private ImDrawListPtr _draw;

	private CameraFrame _frame;

	private Vector2 _viewport;

	private static readonly (int, int)[] Edges = new (int, int)[12]
	{
		(0, 1),
		(1, 2),
		(2, 3),
		(3, 0),
		(4, 5),
		(5, 6),
		(6, 7),
		(7, 4),
		(0, 4),
		(1, 5),
		(2, 6),
		(3, 7)
	};

	public IReadOnlyList<CollabPeer> Peers
	{
		get
		{
			return _peers;
		}
		set
		{
			_peers = value;
			string[] array = _shown.Keys.Where((string k) => value.All((CollabPeer p) => p.Id != k)).ToArray();
			foreach (string key in array)
			{
				_shown.Remove(key);
			}
		}
	}

	public static Vector4 ColorOf(string key)
	{
		uint num = 2166136261u;
		foreach (char c in key)
		{
			num ^= c;
			num *= 16777619;
		}
		return Palette[num % (uint)Palette.Length];
	}

	public void Draw(ImDrawListPtr draw, CameraFrame frame, Vector2 viewport, float dt)
	{
		if (_peers.Count == 0)
		{
			return;
		}
		_draw = draw;
		_frame = frame;
		_viewport = viewport;
		float amount = 1f - MathF.Exp((0f - dt) * 10f);
		foreach (CollabPeer peer in _peers)
		{
			foreach (Bounds3 item in peer.Selection)
			{
				DrawBox(item, peer.Color, peer.Name);
			}
			Vector3? eye = peer.Eye;
			if (eye.HasValue)
			{
				Vector3 valueOrDefault = eye.GetValueOrDefault();
				Vector3 vector;
				Vector3 vector2;
				if (!_shown.TryGetValue(peer.Id, out (Vector3, Vector3) value) || !(Vector3.DistanceSquared(value.Item1, valueOrDefault) < 62500f))
				{
					Vector3 forward = peer.Forward;
					vector = forward;
					vector2 = valueOrDefault;
				}
				else
				{
					Vector3 vector3 = Vector3.Lerp(value.Item1, valueOrDefault, amount);
					Vector3 forward = Vector3.Normalize(Vector3.Lerp(value.Item2, peer.Forward, amount));
					vector = forward;
					vector2 = vector3;
				}
				if (!float.IsFinite(vector.X))
				{
					vector = peer.Forward;
				}
				_shown[peer.Id] = (vector2, vector);
				DrawCamera(vector2, vector, peer);
			}
		}
	}

	private void DrawCamera(Vector3 eye, Vector3 forward, CollabPeer peer)
	{
		float w = Clip(eye).W;
		if (!Project(eye, out var at))
		{
			DrawOffscreen(eye, peer);
			return;
		}
		if (forward.LengthSquared() < 1E-06f)
		{
			forward = Vector3.UnitY;
		}
		Vector3 vector = Vector3.Cross(forward, Vector3.UnitZ);
		Vector3 vector2 = Vector3.Normalize((vector.LengthSquared() > 1E-06f) ? vector : Vector3.UnitX);
		Vector3 vector3 = Vector3.Normalize(Vector3.Cross(vector2, forward));
		float num = Math.Clamp(w * 0.03f, 0.35f, 6f);
		Vector3 vector4 = eye + forward * num * 2.2f;
		Vector3[] array = new Vector3[4]
		{
			vector4 + (vector2 + vector3 * 0.62f) * num,
			vector4 + (vector2 - vector3 * 0.62f) * num,
			vector4 + (-vector2 - vector3 * 0.62f) * num,
			vector4 + (-vector2 + vector3 * 0.62f) * num
		};
		uint col = U(peer.Color, 0.95f);
		uint col2 = U(peer.Color, 0.16f);
		Vector2[] array2 = new Vector2[4];
		bool flag = true;
		for (int i = 0; i < 4; i++)
		{
			flag &= Project(array[i], out array2[i]);
		}
		if (flag)
		{
			_draw.AddQuadFilled(array2[0], array2[1], array2[2], array2[3], col2);
			for (int j = 0; j < 4; j++)
			{
				_draw.AddLine(at, array2[j], col, 1.4f);
				_draw.AddLine(array2[j], array2[(j + 1) % 4], col, 1.4f);
			}
		}
		_draw.AddCircleFilled(at, 9f, U(peer.Color, 0.18f), 20);
		_draw.AddCircleFilled(at, 4.5f, col, 16);
		_draw.AddCircleFilled(at, 2f, U(new Vector4(1f, 1f, 1f, 1f), 0.95f), 10);
		Tag(at - new Vector2(0f, 14f), peer.Name + (peer.Viewer ? Loc.T(" (viewing)") : ""), peer.Color);
	}

	private void DrawOffscreen(Vector3 eye, CollabPeer peer)
	{
		Vector4 vector = Clip(eye);
		Vector2 value = new Vector2(vector.X, 0f - vector.Y) * MathF.Sign((vector.W == 0f) ? 1f : vector.W);
		if (!(value.LengthSquared() < 1E-08f))
		{
			value = Vector2.Normalize(value);
			Vector2 vector2 = _viewport / 2f;
			Vector2 vector3 = _viewport / 2f - new Vector2(28f, 28f);
			float num = MathF.Min(MathF.Abs(vector3.X / ((value.X == 0f) ? 1E-06f : value.X)), MathF.Abs(vector3.Y / ((value.Y == 0f) ? 1E-06f : value.Y)));
			Vector2 vector4 = vector2 + value * num;
			Vector2 vector5 = new Vector2(0f - value.Y, value.X);
			_draw.AddTriangleFilled(vector4 + value * 9f, vector4 - value * 5f + vector5 * 6f, vector4 - value * 5f - vector5 * 6f, U(peer.Color, 0.9f));
			Tag(vector4 - value * 18f, peer.Name, peer.Color);
		}
	}

	private void DrawBox(Bounds3 box, Vector4 color, string name)
	{
		Vector3 min = box.Min;
		Vector3 max = box.Max;
		Vector3[] array = new Vector3[8]
		{
			new Vector3(min.X, min.Y, min.Z),
			new Vector3(max.X, min.Y, min.Z),
			new Vector3(max.X, max.Y, min.Z),
			new Vector3(min.X, max.Y, min.Z),
			new Vector3(min.X, min.Y, max.Z),
			new Vector3(max.X, min.Y, max.Z),
			new Vector3(max.X, max.Y, max.Z),
			new Vector3(min.X, max.Y, max.Z)
		};
		uint col = U(color, 0.22f);
		uint col2 = U(color, 0.95f);
		(int, int)[] edges = Edges;
		for (int i = 0; i < edges.Length; i++)
		{
			var (num, num2) = edges[i];
			if (Segment(array[num], array[num2], out var sa, out var sb))
			{
				_draw.AddLine(sa, sb, col, 4.5f);
				_draw.AddLine(sa, sb, col2, 1.5f);
			}
		}
		if (Project(new Vector3((min.X + max.X) / 2f, (min.Y + max.Y) / 2f, max.Z), out var at))
		{
			Tag(at - new Vector2(0f, 8f), name, color);
		}
	}

	private void Tag(Vector2 at, string text, Vector4 color)
	{
		Vector2 vector = ImGui.CalcTextSize(text);
		Vector2 p_min = new Vector2(at.X - vector.X / 2f - 6f, at.Y - vector.Y - 4f);
		Vector2 p_max = new Vector2(at.X + vector.X / 2f + 6f, at.Y + 1f);
		_draw.AddRectFilled(p_min, p_max, U(new Vector4(0.035f, 0.045f, 0.065f, 1f), 0.82f), 4f);
		_draw.AddRect(p_min, p_max, U(color, 0.9f), 4f, ImDrawFlags.None, 1f);
		_draw.AddText(new Vector2(p_min.X + 6f, p_min.Y + 2f), U(color, 1f), text);
	}

	private Vector4 Clip(Vector3 game)
	{
		return Vector4.Transform(new Vector4(Coordinates.GameToView(game) - _frame.Origin, 1f), _frame.ViewProjection);
	}

	private Vector2 Screen(Vector4 c)
	{
		return new Vector2((c.X / c.W * 0.5f + 0.5f) * _viewport.X, (0.5f - c.Y / c.W * 0.5f) * _viewport.Y);
	}

	private bool Project(Vector3 game, out Vector2 at)
	{
		Vector4 c = Clip(game);
		at = ((c.W > 0.05f) ? Screen(c) : default(Vector2));
		if (c.W > 0.05f && at.X >= -40f && at.Y >= -40f && at.X <= _viewport.X + 40f)
		{
			return at.Y <= _viewport.Y + 40f;
		}
		return false;
	}

	private bool Segment(Vector3 a, Vector3 b, out Vector2 sa, out Vector2 sb)
	{
		Vector4 vector = Clip(a);
		Vector4 vector2 = Clip(b);
		sa = (sb = default);
		if (vector.W <= 0.05f && vector2.W <= 0.05f)
		{
			return false;
		}
		if (vector.W <= 0.05f)
		{
			vector = Vector4.Lerp(vector, vector2, (0.05f - vector.W) / (vector2.W - vector.W));
		}
		else if (vector2.W <= 0.05f)
		{
			vector2 = Vector4.Lerp(vector2, vector, (0.05f - vector2.W) / (vector.W - vector2.W));
		}
		sa = Screen(vector);
		sb = Screen(vector2);
		if (MathF.Abs(sa.X) < 100000f && MathF.Abs(sa.Y) < 100000f && MathF.Abs(sb.X) < 100000f)
		{
			return MathF.Abs(sb.Y) < 100000f;
		}
		return false;
	}

	private static uint U(Vector4 c, float alpha)
	{
		Vector4 vector = c;
		vector.W = Math.Clamp(c.W * alpha, 0f, 1f);
		return ImGui.ColorConvertFloat4ToU32(vector);
	}
}
