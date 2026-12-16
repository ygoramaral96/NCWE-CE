using System;
using System.Numerics;
using ImGuiNET;
using NCWE.Studio.Session;

namespace NCWE.Studio.Viewport;

internal static class MarkerIcons
{
	private static readonly Vector4 Backdrop = new Vector4(0.07f, 0.08f, 0.1f, 0.8f);

	private static readonly Vector4 Rim = new Vector4(1f, 1f, 1f, 0.35f);

	private static readonly Vector4 Selection = new Vector4(1f, 0.78f, 0.18f, 1f);

	private static readonly Vector4 Grey = new Vector4(0.62f, 0.64f, 0.68f, 1f);

	private static readonly Vector4 Authored = new Vector4(0.3f, 0.85f, 1f, 0.95f);

	public static void Draw(ImDrawListPtr draw, StudioSession.MarkerIcon icon)
	{
		float radius = icon.Radius;
		float alpha = icon.Alpha;
		Vector2 screen = icon.Screen;
		draw.AddCircleFilled(screen, radius + 2f, U(Backdrop), 24);
		float radius2 = radius + 2f;
		Vector4 v;
		if (icon.Selected)
		{
			v = Selection;
		}
		else
		{
			v = (icon.Authored ? Authored : Rim);
		}
		draw.AddCircle(screen, radius2, U(v), 24, (icon.Selected || icon.Authored) ? 2f : 1f);
		Vector4 color = icon.Color;
		switch (icon.Kind)
		{
		case "Npc":
		case "Community":
			draw.AddCircleFilled(screen + new Vector2(0f, (0f - radius) * 0.35f), radius * 0.25f, U(color), 12);
			draw.AddRectFilled(screen + new Vector2((0f - radius) * 0.3f, 0f), screen + new Vector2(radius * 0.3f, radius * 0.6f), U(color), radius * 0.15f);
			if (icon.Kind == "Community")
			{
				draw.AddCircleFilled(screen + new Vector2((0f - radius) * 0.65f, (0f - radius) * 0.15f), radius * 0.17f, U(color), 10);
				draw.AddCircleFilled(screen + new Vector2(radius * 0.65f, (0f - radius) * 0.15f), radius * 0.17f, U(color), 10);
				draw.AddLine(screen + new Vector2((0f - radius) * 0.65f, radius * 0.1f), screen + new Vector2((0f - radius) * 0.65f, radius * 0.6f), U(color), 3f);
				draw.AddLine(screen + new Vector2(radius * 0.65f, radius * 0.1f), screen + new Vector2(radius * 0.65f, radius * 0.6f), U(color), 3f);
			}
			break;
		case "Interaction":
			draw.AddTriangleFilled(screen + new Vector2((0f - radius) * 0.35f, (0f - radius) * 0.65f), screen + new Vector2(radius * 0.6f, 0f), screen + new Vector2((0f - radius) * 0.35f, radius * 0.65f), U(color));
			break;
		case "Light":
		{
			float num = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
			Vector4 v2 = ((num > 0.01f) ? new Vector4(color.X / num, color.Y / num, color.Z / num, 1f) : new Vector4(1f, 0.95f, 0.8f, 1f));
			Vector2 vector = screen + new Vector2(0f, (0f - radius) * 0.16f);
			for (int i = 0; i < 5; i++)
			{
				float x = (float)Math.PI * (1.1f + (float)i * 0.2f);
				Vector2 vector2 = new Vector2(MathF.Cos(x), MathF.Sin(x));
				draw.AddLine(vector + vector2 * radius * 0.62f, vector + vector2 * radius * 0.86f, U(v2), 1.4f);
			}
			draw.AddCircleFilled(vector, radius * 0.44f, U(v2), 16);
			draw.AddRectFilled(screen + new Vector2((0f - radius) * 0.2f, radius * 0.26f), screen + new Vector2(radius * 0.2f, radius * 0.52f), U(Grey), 1.5f);
			break;
		}
		case "Sound":
			draw.AddRectFilled(screen + new Vector2((0f - radius) * 0.58f, (0f - radius) * 0.2f), screen + new Vector2((0f - radius) * 0.3f, radius * 0.2f), U(color));
			draw.AddQuadFilled(screen + new Vector2((0f - radius) * 0.3f, (0f - radius) * 0.2f), screen + new Vector2(radius * 0.02f, (0f - radius) * 0.5f), screen + new Vector2(radius * 0.02f, radius * 0.5f), screen + new Vector2((0f - radius) * 0.3f, radius * 0.2f), U(color));
			draw.PathArcTo(screen + new Vector2(radius * 0.02f, 0f), radius * 0.32f, -0.85f, 0.85f, 8);
			draw.PathStroke(U(color), ImDrawFlags.None, 1.4f);
			draw.PathArcTo(screen + new Vector2(radius * 0.02f, 0f), radius * 0.6f, -0.85f, 0.85f, 10);
			draw.PathStroke(U(color), ImDrawFlags.None, 1.4f);
			break;
		case "Effect":
			draw.AddQuadFilled(screen + new Vector2(0f, (0f - radius) * 0.78f), screen + new Vector2(radius * 0.17f, 0f), screen + new Vector2(0f, radius * 0.78f), screen + new Vector2((0f - radius) * 0.17f, 0f), U(color));
			draw.AddQuadFilled(screen + new Vector2((0f - radius) * 0.78f, 0f), screen + new Vector2(0f, (0f - radius) * 0.17f), screen + new Vector2(radius * 0.78f, 0f), screen + new Vector2(0f, radius * 0.17f), U(color));
			draw.AddCircleFilled(screen + new Vector2(radius * 0.45f, (0f - radius) * 0.45f), radius * 0.13f, U(color), 8);
			break;
		case "Door":
			draw.AddRect(screen + new Vector2((0f - radius) * 0.38f, (0f - radius) * 0.62f), screen + new Vector2(radius * 0.38f, radius * 0.62f), U(color), 1.5f, ImDrawFlags.None, 1.6f);
			draw.AddCircleFilled(screen + new Vector2(radius * 0.18f, radius * 0.05f), radius * 0.1f, U(color), 8);
			break;
		case "Entity":
			draw.AddQuad(screen + new Vector2((0f - radius) * 0.45f, (0f - radius) * 0.2f), screen + new Vector2(0f, (0f - radius) * 0.48f), screen + new Vector2(radius * 0.45f, (0f - radius) * 0.2f), screen + new Vector2(0f, radius * 0.08f), U(color), 1.4f);
			draw.AddLine(screen + new Vector2((0f - radius) * 0.45f, (0f - radius) * 0.2f), screen + new Vector2((0f - radius) * 0.45f, radius * 0.32f), U(color), 1.4f);
			draw.AddLine(screen + new Vector2(radius * 0.45f, (0f - radius) * 0.2f), screen + new Vector2(radius * 0.45f, radius * 0.32f), U(color), 1.4f);
			draw.AddLine(screen + new Vector2(0f, radius * 0.08f), screen + new Vector2(0f, radius * 0.6f), U(color), 1.4f);
			draw.AddLine(screen + new Vector2((0f - radius) * 0.45f, radius * 0.32f), screen + new Vector2(0f, radius * 0.6f), U(color), 1.4f);
			draw.AddLine(screen + new Vector2(radius * 0.45f, radius * 0.32f), screen + new Vector2(0f, radius * 0.6f), U(color), 1.4f);
			break;
		case "Zone":
			draw.PathLineTo(screen + new Vector2((0f - radius) * 0.5f, (0f - radius) * 0.5f));
			draw.PathLineTo(screen + new Vector2(radius * 0.5f, (0f - radius) * 0.5f));
			draw.PathLineTo(screen + new Vector2(radius * 0.5f, radius * 0.05f));
			draw.PathLineTo(screen + new Vector2(0f, radius * 0.62f));
			draw.PathLineTo(screen + new Vector2((0f - radius) * 0.5f, radius * 0.05f));
			draw.PathStroke(U(color), ImDrawFlags.Closed, 1.6f);
			draw.AddLine(screen + new Vector2((0f - radius) * 0.2f, (0f - radius) * 0.05f), screen + new Vector2((0f - radius) * 0.03f, radius * 0.14f), U(color), 1.5f);
			draw.AddLine(screen + new Vector2((0f - radius) * 0.03f, radius * 0.14f), screen + new Vector2(radius * 0.24f, (0f - radius) * 0.22f), U(color), 1.5f);
			break;
		case "Decal":
			draw.AddRect(screen - new Vector2(radius * 0.5f), screen + new Vector2(radius * 0.5f), U(color), 1.5f, ImDrawFlags.None, 1.4f);
			draw.AddTriangleFilled(screen + new Vector2(radius * 0.5f, (0f - radius) * 0.5f), screen + new Vector2(radius * 0.5f, radius * 0.1f), screen + new Vector2((0f - radius) * 0.1f, (0f - radius) * 0.5f), U(color));
			break;
		default:
			draw.AddCircleFilled(screen, radius * 0.35f, U(color), 12);
			break;
		}
		if (!icon.Editable)
		{
			draw.AddLine(screen + new Vector2((0f - radius) * 0.7f, radius * 0.75f), screen + new Vector2(radius * 0.7f, radius * 0.75f), U(Grey), 2f);
		}
		uint U(Vector4 vector4)
		{
			Vector4 vector3 = vector4;
			vector3.W = vector4.W * alpha;
			return ImGui.ColorConvertFloat4ToU32(vector3);
		}
	}
}
