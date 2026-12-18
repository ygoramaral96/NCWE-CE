using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using ImGuiNET;
using NCWE.Core;

namespace NCWE.Studio.Viewport;

internal sealed class AiPresence
{
	private enum Kind
	{
		Ray,
		Measure,
		Probe,
		Sphere,
		Region,
		Brackets,
		Flash,
		Pin,
		Tag,
		Arrow,
		Path,
		Box,
		Reticle,
		Footprint
	}

	private sealed class Visual
	{
		public Kind Kind;

		public Vector3[] Points = Array.Empty<Vector3>();

		public string?[]? Texts;

		public string? Text;

		public Vector4 Color = Cyan;

		public float Radius;

		public Vector3 Normal;

		public bool Hit = true;

		public bool Legs;

		public bool Closed;

		public bool Removal;

		public bool Annotation;

		public double Born;

		public double Delay;

		public double Duration;
	}

	private IReadOnlyList<NoteMark> _noteMarks = Array.Empty<NoteMark>();

	private static readonly Stopwatch Clock = Stopwatch.StartNew();

	public const double IdleRelease = 300.0;

	private const float Near = 0.05f;

	private const double FadeOut = 0.8;

	private const double PillLinger = 4.0;

	private const int MaximumVisuals = 3000;

	public static readonly Vector4 Cyan = new Vector4(0.13f, 0.89f, 0.95f, 1f);

	public static readonly Vector4 Violet = new Vector4(0.62f, 0.45f, 1f, 1f);

	public static readonly Vector4 Amber = new Vector4(1f, 0.72f, 0.3f, 1f);

	public static readonly Vector4 Green = new Vector4(0.36f, 0.95f, 0.56f, 1f);

	public static readonly Vector4 Red = new Vector4(1f, 0.4f, 0.4f, 1f);

	public static readonly Vector4 White = new Vector4(1f, 1f, 1f, 1f);

	private static readonly Vector4 Ink = new Vector4(0.035f, 0.045f, 0.065f, 1f);

	private static readonly Vector4 Muted = new Vector4(0.68f, 0.73f, 0.8f, 1f);

	private double _lockedAt;

	private double _releasedAt = double.NegativeInfinity;

	private double _lastCommand = double.NegativeInfinity;

	private string? _activity;

	private double _activityAt = double.NegativeInfinity;

	private int _running;

	private double _sweepAt = double.NegativeInfinity;

	private double _shutterAt = double.NegativeInfinity;

	private Vector2 _buttonMin;

	private Vector2 _buttonMax;

	private bool _buttonShown;

	private readonly List<Visual> _visuals = new List<Visual>();

	private ImDrawListPtr _draw;

	private CameraFrame _frame;

	private Vector2 _viewport;

	private double _now;

	private readonly List<(Vector2 Min, Vector2 Max)> _labels = new List<(Vector2, Vector2)>();

	private static readonly (int A, int B)[] Edges = new (int, int)[12]
	{
		(0, 1),
		(1, 3),
		(3, 2),
		(2, 0),
		(4, 5),
		(5, 7),
		(7, 6),
		(6, 4),
		(0, 4),
		(1, 5),
		(2, 6),
		(3, 7)
	};

	private static readonly float[] Steps = new float[12]
	{
		0.1f, 0.25f, 0.5f, 1f, 2f, 5f, 10f, 25f, 50f, 100f,
		250f, 500f
	};

	public static double Now => Clock.Elapsed.TotalSeconds;

	public bool Locked { get; private set; }

	public string? Reason { get; private set; }

	public string Agent { get; private set; } = "AI";

	public DateTime? UserTookBack { get; private set; }

	public double LockedSeconds
	{
		get
		{
			if (!Locked)
			{
				return 0.0;
			}
			return Now - _lockedAt;
		}
	}

	public int Count => _visuals.Count;

	public void SetNoteMarks(IReadOnlyList<NoteMark> marks)
	{
		_noteMarks = marks;
	}

	private void DrawNotes()
	{
		foreach (NoteMark noteMark in _noteMarks)
		{
			Vector4 vector;
			if (noteMark.Draft)
			{
				vector = Cyan;
			}
			else
			{
				vector = (noteMark.Selected ? new Vector4(1f, 1f, 1f, 1f) : Amber);
			}
			float alpha = (noteMark.Draft ? 0.85f : 1f);
			float width = (noteMark.Selected ? 3.5f : 2f);
			Vector3[] points = noteMark.Points;
			switch (noteMark.Kind)
			{
			case NoteKind.Line:
				if (points.Length >= 2)
				{
					for (int i = 0; i + 1 < points.Length; i++)
					{
						Line(points[i], points[i + 1], vector, alpha, width);
					}
				}
				break;
			case NoteKind.Box:
				if (points.Length == 2)
				{
					DrawBox(Vector3.Min(points[0], points[1]), Vector3.Max(points[0], points[1]), vector, alpha, width, glow: true);
				}
				break;
			}
			Vector3[] array = points;
			foreach (Vector3 p in array)
			{
				Dot(p, 3.5f, vector, alpha);
			}
			if (points.Length != 0 && Project(points[0], out var at))
			{
				Label(at, noteMark.Draft ? noteMark.Text : $"{noteMark.Number}  {noteMark.Text}", vector, alpha, 14f);
			}
		}
	}

	public void Lock(string client, string? reason)
	{
		if (!Locked)
		{
			_lockedAt = Now;
		}
		Locked = true;
		Reason = (string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
		Agent = AgentName(client);
		_lastCommand = Now;
	}

	public void Release(string by)
	{
		if (Locked)
		{
			Locked = false;
			_releasedAt = Now;
			if (by == "user")
			{
				UserTookBack = DateTime.Now;
			}
		}
	}

	public void Begin(string client, string op)
	{
		if (!BridgeActivity.IsPollOp(op))
		{
			_running++;
			_activity = ActivityLabel(op);
			_activityAt = (_lastCommand = Now);
			if (!Locked)
			{
				Agent = AgentName(client);
			}
		}
	}

	public void End(string op)
	{
		if (!BridgeActivity.IsPollOp(op))
		{
			_running = Math.Max(0, _running - 1);
			_activityAt = (_lastCommand = Now);
		}
	}

	public void CameraMoved()
	{
		_sweepAt = Now;
	}

	public void Did(string activity)
	{
		_activity = activity;
		_activityAt = Now;
	}

	public void Shutter()
	{
		_shutterAt = Now;
	}

	public bool TakeBackHit(Vector2 pixel)
	{
		if (Locked && _buttonShown && pixel.X >= _buttonMin.X && pixel.Y >= _buttonMin.Y && pixel.X <= _buttonMax.X)
		{
			return pixel.Y <= _buttonMax.Y;
		}
		return false;
	}

	public object State()
	{
		return new
		{
			locked = Locked,
			agent = Agent,
			reason = Reason,
			locked_seconds = Math.Round(LockedSeconds),
			auto_release_after_idle_seconds = 300.0,
			user_took_back = UserTookBack?.ToString("HH:mm:ss")
		};
	}

	internal static string AgentName(string client)
	{
		if (string.IsNullOrWhiteSpace(client) || client == "script")
		{
			return Loc.T("Automation");
		}
		string text = client.Trim().Split(' ')[0];
		switch (text.ToLowerInvariant())
		{
		case "claude-code":
			return "Claude Code";
		case "claude":
		case "claude-ai":
		case "claude-desktop":
			return "Claude";
		case "codex":
		case "codex-mcp-client":
			return "Codex";
		case "cursor":
		case "cursor-vscode":
			return "Cursor";
		case "vscode":
		case "visual-studio-code":
			return "VS Code";
		default:
			return string.Join(' ', from w in text.Replace('-', ' ').Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)
				select char.ToUpperInvariant(w[0]) + w.Substring(1));
		}
	}

	internal static string ActivityLabel(string op)
	{
		switch (op)
		{
		case "api.camera":
		case "goto":
			return Loc.T("Moving the camera");
		case "screenshot":
		case "api.screenshot":
			return Loc.T("Looking at the view");
		case "api.raycast":
			return Loc.T("Casting rays");
		case "api.ground":
			return Loc.T("Probing the ground");
		case "api.measure":
			return Loc.T("Measuring");
		case "api.measure.space":
			return Loc.T("Measuring the space");
		case "api.annotate":
			return Loc.T("Pointing things out");
		case "api.say":
			return Loc.T("Writing to you");
		case "api.pick":
			return Loc.T("Pointing at the view");
		case "api.query":
			return Loc.T("Searching the area");
		case "api.object":
		case "api.selection":
			return Loc.T("Inspecting objects");
		case "api.select":
			return Loc.T("Selecting");
		case "api.place":
		case "api.prefab.place":
			return Loc.T("Placing objects");
		case "api.elements.add":
			return Loc.T("Adding elements");
		case "api.elements.edit":
			return Loc.T("Editing an element");
		case "api.transform":
			return Loc.T("Moving objects");
		case "api.duplicate":
			return Loc.T("Duplicating");
		case "api.delete":
		case "api.clear_area":
			return Loc.T("Removing objects");
		case "api.undo":
			return Loc.T("Undoing");
		case "api.redo":
			return Loc.T("Redoing");
		case "api.control":
			return Loc.T("Taking the view");
		case "api.project.export":
			return Loc.T("Exporting the mod");
		case "api.view":
			return Loc.T("Changing the view");
		default:
			if (op.StartsWith("api.collisions.", StringComparison.Ordinal))
			{
				return Loc.T("Editing collision");
			}
			if (op.StartsWith("api.occlusion.", StringComparison.Ordinal))
			{
				return Loc.T("Editing occlusion");
			}
			if (op.StartsWith("api.roads.", StringComparison.Ordinal))
			{
				return Loc.T("Working on roads");
			}
			if (op.StartsWith("api.elevators.", StringComparison.Ordinal))
			{
				return Loc.T("Working on elevators");
			}
			if (op.StartsWith("api.traffic.", StringComparison.Ordinal))
			{
				return Loc.T("Working on traffic");
			}
			if (op.StartsWith("api.assets.", StringComparison.Ordinal))
			{
				return Loc.T("Browsing assets");
			}
			if (op.StartsWith("api.custom.", StringComparison.Ordinal) || op.StartsWith("api.sounds.", StringComparison.Ordinal))
			{
				return Loc.T("Using the library");
			}
			if (op.StartsWith("api.project", StringComparison.Ordinal))
			{
				return Loc.T("Managing the project");
			}
			return Loc.T("Working");
		}
	}

	private void Add(Visual v)
	{
		v.Born = Now;
		if (_visuals.Count >= 3000)
		{
			_visuals.RemoveRange(0, _visuals.Count - 3000 + 1);
		}
		_visuals.Add(v);
	}

	public void Ray(Vector3 origin, Vector3 end, bool hit, Vector3 normal, string? label, double delay = 0.0, double duration = 8.0)
	{
		Add(new Visual
		{
			Kind = Kind.Ray,
			Points = new Vector3[2] { origin, end },
			Hit = hit,
			Normal = normal,
			Text = label,
			Delay = delay,
			Duration = duration,
			Color = Cyan
		});
	}

	public void Measure(Vector3[] points, string?[] labels, string? total, bool legs, bool closed, Vector4 color, double duration = 20.0)
	{
		Add(new Visual
		{
			Kind = Kind.Measure,
			Points = points,
			Texts = labels,
			Text = total,
			Legs = legs,
			Closed = closed,
			Color = color,
			Duration = duration
		});
	}

	public void Probe(Vector3 top, Vector3 bottom, bool hit, string? label, double delay = 0.0, double duration = 8.0)
	{
		Add(new Visual
		{
			Kind = Kind.Probe,
			Points = new Vector3[2] { top, bottom },
			Hit = hit,
			Text = label,
			Delay = delay,
			Duration = duration,
			Color = Green
		});
	}

	public void Sphere(Vector3 center, float radius, Vector4 color, double duration = 3.5)
	{
		Add(new Visual
		{
			Kind = Kind.Sphere,
			Points = new Vector3[1] { center },
			Radius = radius,
			Color = color,
			Duration = duration
		});
	}

	public void Region(Vector3 min, Vector3 max, Vector4 color, double duration = 3.5)
	{
		Add(new Visual
		{
			Kind = Kind.Region,
			Points = new Vector3[2] { min, max },
			Color = color,
			Duration = duration
		});
	}

	public void Brackets(Bounds3 box, Vector4 color, double delay = 0.0, double duration = 3.5)
	{
		Add(new Visual
		{
			Kind = Kind.Brackets,
			Points = new Vector3[2] { box.Min, box.Max },
			Color = color,
			Delay = delay,
			Duration = duration
		});
	}

	public void Flash(Bounds3 box, Vector4 color, bool removal = false, double delay = 0.0, double duration = 2.4)
	{
		Add(new Visual
		{
			Kind = Kind.Flash,
			Points = new Vector3[2] { box.Min, box.Max },
			Color = color,
			Removal = removal,
			Delay = delay,
			Duration = duration
		});
	}

	public void Reticle(Vector3 point, string? label, double duration = 5.0)
	{
		Add(new Visual
		{
			Kind = Kind.Reticle,
			Points = new Vector3[1] { point },
			Text = label,
			Duration = duration,
			Color = Amber
		});
	}

	public void Footprint(Vector3 center, Vector3[] ring, string? label, double delay, double duration = 20.0)
	{
		Visual visual = new Visual
		{
			Kind = Kind.Footprint
		};
		int num = 0;
		Vector3[] array = new Vector3[1 + ring.Length];
		array[num] = center;
		num++;
		ReadOnlySpan<Vector3> readOnlySpan = new ReadOnlySpan<Vector3>(ring);
		readOnlySpan.CopyTo(new Span<Vector3>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		visual.Points = array;
		visual.Text = label;
		visual.Delay = delay;
		visual.Duration = duration;
		visual.Color = Cyan;
		Add(visual);
	}

	public void Pin(Vector3 point, string? text, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Pin,
			Points = new Vector3[1] { point },
			Text = text,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public void Tag(Vector3 point, string text, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Tag,
			Points = new Vector3[1] { point },
			Text = text,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public void Arrow(Vector3 from, Vector3 to, string? text, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Arrow,
			Points = new Vector3[2] { from, to },
			Text = text,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public void Path(Vector3[] points, bool closed, string? text, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Path,
			Points = points,
			Closed = closed,
			Text = text,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public void Box(Bounds3 box, string? text, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Box,
			Points = new Vector3[2] { box.Min, box.Max },
			Text = text,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public void Globe(Vector3 center, float radius, string? text, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Sphere,
			Points = new Vector3[1] { center },
			Radius = radius,
			Text = text,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public void Measured(Vector3[] points, string?[] labels, string? total, bool closed, Vector4 color, double duration)
	{
		Add(new Visual
		{
			Kind = Kind.Measure,
			Points = points,
			Texts = labels,
			Text = total,
			Closed = closed,
			Color = color,
			Duration = duration,
			Annotation = true
		});
	}

	public int ClearAnnotations()
	{
		return _visuals.RemoveAll((Visual v) => v.Annotation);
	}

	public int ClearAll()
	{
		int count = _visuals.Count;
		_visuals.Clear();
		return count;
	}

	public void DrawWorld(ImDrawListPtr draw, CameraFrame frame, Vector2 viewport)
	{
		_draw = draw;
		_frame = frame;
		_viewport = viewport;
		_now = Now;
		if (Locked && _now - _lastCommand > 300.0)
		{
			Release("idle");
		}
		_visuals.RemoveAll((Visual v) => v.Duration > 0.0 && _now - v.Born - v.Delay > v.Duration + 0.8);
		_labels.Clear();
		DrawNotes();
		for (int num = _visuals.Count - 1; num >= 0; num--)
		{
			Visual visual = _visuals[num];
			double num2 = _now - visual.Born - visual.Delay;
			if (!(num2 < 0.0))
			{
				float num3 = ((visual.Duration <= 0.0 || num2 <= visual.Duration) ? 1f : ((float)Math.Max(0.0, 1.0 - (num2 - visual.Duration) / 0.8)));
				if (!(num3 <= 0f))
				{
					switch (visual.Kind)
					{
					case Kind.Ray:
						DrawRay(visual, num2, num3);
						break;
					case Kind.Measure:
						DrawMeasure(visual, num2, num3);
						break;
					case Kind.Probe:
						DrawProbe(visual, num2, num3);
						break;
					case Kind.Sphere:
						DrawSphere(visual, num2, num3);
						break;
					case Kind.Region:
						DrawRegion(visual, num2, num3);
						break;
					case Kind.Brackets:
						DrawBrackets(visual.Points[0], visual.Points[1], visual.Color, num3 * Ease(num2 / 0.18) * ((num2 < 0.5) ? (1f + 0.6f * (float)(1.0 - num2 / 0.5)) : 1f));
						break;
					case Kind.Flash:
						DrawFlash(visual, num2, num3);
						break;
					case Kind.Pin:
						DrawPin(visual, num2, num3);
						break;
					case Kind.Tag:
					{
						if (Project(visual.Points[0], out var at2))
						{
							Dot2(at2, 3f, visual.Color, num3);
							Label(at2, visual.Text, visual.Color, num3 * Ease(num2 / 0.2));
						}
						break;
					}
					case Kind.Arrow:
						DrawArrow(visual, num2, num3);
						break;
					case Kind.Path:
						DrawPath(visual, num2, num3);
						break;
					case Kind.Box:
					{
						DrawBox(visual.Points[0], visual.Points[1], visual.Color, num3 * Ease(num2 / 0.25), 1.6f, glow: true);
						string text = visual.Text;
						if (text != null && Project(new Vector3((visual.Points[0].X + visual.Points[1].X) / 2f, (visual.Points[0].Y + visual.Points[1].Y) / 2f, visual.Points[1].Z), out var at))
						{
							Label(at, text, visual.Color, num3);
						}
						break;
					}
					case Kind.Reticle:
						DrawReticle(visual, num2, num3);
						break;
					case Kind.Footprint:
						DrawFootprint(visual, num2, num3);
						break;
					}
				}
			}
		}
	}

	public void DrawScreen(ImDrawListPtr draw, Vector2 viewport, Vector2 pointer, bool pointerOver)
	{
		_draw = draw;
		_viewport = viewport;
		_now = Now;
		DrawSweep();
		DrawShutter();
		DrawEdges();
		DrawPill(pointer, pointerOver);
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
		if (c.W > 0.05f && MathF.Abs(at.X) < 100000f)
		{
			return MathF.Abs(at.Y) < 100000f;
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

	private static float Ease(double t)
	{
		float num = (float)Math.Clamp(t, 0.0, 1.0);
		return 1f - (1f - num) * (1f - num) * (1f - num);
	}

	private static Vector4 Bright(Vector4 c)
	{
		Vector4 result = Vector4.Lerp(c, White, 0.35f);
		result.W = c.W;
		return result;
	}

	private void Line2(Vector2 a, Vector2 b, Vector4 color, float alpha, float width, bool glow)
	{
		if (glow)
		{
			_draw.AddLine(a, b, U(color, alpha * 0.08f), width * 6.5f);
			_draw.AddLine(a, b, U(color, alpha * 0.2f), width * 3f);
		}
		_draw.AddLine(a, b, U(Bright(color), alpha), width);
	}

	private void Line(Vector3 a, Vector3 b, Vector4 color, float alpha, float width = 1.6f, bool glow = true)
	{
		if (alpha > 0.003f && Segment(a, b, out var sa, out var sb))
		{
			Line2(sa, sb, color, alpha, width, glow);
		}
	}

	private void Fading(Vector3 a, Vector3 b, Vector4 color, float from, float to, float width, int steps = 10)
	{
		for (int i = 0; i < steps; i++)
		{
			Line(Vector3.Lerp(a, b, (float)i / (float)steps), Vector3.Lerp(a, b, (float)(i + 1) / (float)steps), color, from + (to - from) * ((float)i + 0.5f) / (float)steps, width, i == steps - 1);
		}
	}

	private void Dashed(Vector3 a, Vector3 b, Vector4 color, float alpha, float dash = 0.2f, float offset = 0f, float width = 1.3f)
	{
		float num = Vector3.Distance(a, b);
		if (num < 0.0001f)
		{
			return;
		}
		dash = MathF.Max(dash, num / 160f);
		float num2 = dash * 2f;
		for (float num3 = 0f - offset % num2; num3 < num; num3 += num2)
		{
			float num4 = MathF.Max(0f, num3);
			float num5 = MathF.Min(num, num3 + dash);
			if (num5 > num4)
			{
				Line(Vector3.Lerp(a, b, num4 / num), Vector3.Lerp(a, b, num5 / num), color, alpha, width, glow: false);
			}
		}
	}

	private void Dot2(Vector2 at, float radius, Vector4 color, float alpha)
	{
		_draw.AddCircleFilled(at, radius * 2.6f, U(color, alpha * 0.14f), 20);
		_draw.AddCircleFilled(at, radius, U(color, alpha), 16);
		_draw.AddCircleFilled(at, radius * 0.45f, U(White, alpha * 0.9f), 10);
	}

	private void Dot(Vector3 p, float radius, Vector4 color, float alpha)
	{
		if (Project(p, out var at))
		{
			Dot2(at, radius, color, alpha);
		}
	}

	private void Ring(Vector3 center, Vector3 normal, float radius, Vector4 color, float alpha, int segments = 40, float width = 1.5f, bool glow = true)
	{
		if (!(radius <= 0f) && !(alpha <= 0.003f))
		{
			normal = Vector3.Normalize(normal);
			Vector3 vector = Vector3.Normalize(Vector3.Cross(normal, (MathF.Abs(normal.Z) < 0.9f) ? Vector3.UnitZ : Vector3.UnitX));
			Vector3 vector2 = Vector3.Cross(normal, vector);
			Vector3 a = center + vector * radius;
			for (int i = 1; i <= segments; i++)
			{
				float x = (float)i * ((float)Math.PI * 2f) / (float)segments;
				Vector3 vector3 = center + (vector * MathF.Cos(x) + vector2 * MathF.Sin(x)) * radius;
				Line(a, vector3, color, alpha, width, glow);
				a = vector3;
			}
		}
	}

	private void Label(Vector2 at, string text, Vector4 accent, float alpha, float lift = 12f)
	{
		if (alpha <= 0.01f)
		{
			return;
		}
		Vector2 vector = ImGui.CalcTextSize(text);
		Vector2 vector2 = new Vector2(7f, 3f);
		Vector2 vector3 = new Vector2(at.X - vector.X / 2f - vector2.X, at.Y - lift - vector.Y - vector2.Y * 2f);
		Vector2 vector4 = vector3 + vector + vector2 * 2f;
		if (vector4.X < -40f || vector3.X > _viewport.X + 40f || vector4.Y < -40f || vector3.Y > _viewport.Y + 40f)
		{
			return;
		}
		Vector2 vector5 = new Vector2(Math.Clamp(vector3.X, 4f, Math.Max(4f, _viewport.X - (vector4.X - vector3.X) - 4f)) - vector3.X, Math.Clamp(vector3.Y, 4f, Math.Max(4f, _viewport.Y - (vector4.Y - vector3.Y) - 4f)) - vector3.Y);
		vector3 += vector5;
		vector4 += vector5;
		foreach (var (vector6, vector7) in _labels)
		{
			if (vector3.X < vector7.X + 2f && vector4.X > vector6.X - 2f && vector3.Y < vector7.Y + 1f && vector4.Y > vector6.Y - 1f)
			{
				return;
			}
		}
		_labels.Add((vector3, vector4));
		_draw.AddRectFilled(vector3, vector4, U(Ink, 0.86f * alpha), 5f);
		_draw.AddRect(vector3, vector4, U(accent, 0.8f * alpha), 5f, ImDrawFlags.None, 1.2f);
		_draw.AddText(vector3 + vector2, U(White, alpha), text);
	}

	private static Vector3 Corner(Vector3 min, Vector3 max, int i)
	{
		return new Vector3(((i & 1) == 0) ? min.X : max.X, ((i & 2) == 0) ? min.Y : max.Y, ((i & 4) == 0) ? min.Z : max.Z);
	}

	private void DrawBox(Vector3 min, Vector3 max, Vector4 color, float alpha, float width, bool glow)
	{
		(int, int)[] edges = Edges;
		for (int i = 0; i < edges.Length; i++)
		{
			var (i2, i3) = edges[i];
			Line(Corner(min, max, i2), Corner(min, max, i3), color, alpha, width, glow);
		}
	}

	private void DrawBrackets(Vector3 min, Vector3 max, Vector4 color, float alpha)
	{
		if (!(alpha <= 0.003f))
		{
			Vector3 vector = max - min;
			float x = MathF.Max(0.05f, MathF.Min(1.2f, MathF.Min(vector.X, MathF.Min(vector.Y, vector.Z)) * 0.3f + 0.05f));
			for (int i = 0; i < 8; i++)
			{
				Vector3 vector2 = Corner(min, max, i);
				int num = (((i & 1) == 0) ? 1 : (-1));
				int num2 = (((i & 2) == 0) ? 1 : (-1));
				int num3 = (((i & 4) == 0) ? 1 : (-1));
				Line(vector2, vector2 + new Vector3((float)num * MathF.Min(x, vector.X), 0f, 0f), color, alpha, 2f);
				Line(vector2, vector2 + new Vector3(0f, (float)num2 * MathF.Min(x, vector.Y), 0f), color, alpha, 2f);
				Line(vector2, vector2 + new Vector3(0f, 0f, (float)num3 * MathF.Min(x, vector.Z)), color, alpha, 2f);
			}
		}
	}

	private void DrawRay(Visual v, double t, float alpha)
	{
		Vector3 vector = v.Points[0];
		Vector3 vector2 = v.Points[1];
		float num = Vector3.Distance(vector, vector2);
		double num2 = Math.Clamp(num / 45f, 0.2, 0.65);
		Vector4 vector3 = (v.Hit ? v.Color : Violet);
		Dot(vector, 2.6f, vector3, alpha * 0.9f);
		if (t < num2)
		{
			float num3 = Ease(t / num2);
			Vector3 vector4 = Vector3.Lerp(vector, vector2, num3);
			Vector3 vector5 = Vector3.Lerp(vector, vector2, MathF.Max(0f, num3 - MathF.Min(0.3f, 4f / MathF.Max(num, 0.01f))));
			Line(vector, vector5, vector3, alpha * 0.3f, 1.1f, glow: false);
			Fading(vector5, vector4, vector3, alpha * 0.2f, alpha, 2.4f, 6);
			Dot(vector4, 3.6f, vector3, alpha);
			return;
		}
		double num4 = t - num2;
		if (!v.Hit)
		{
			Fading(vector, vector2, vector3, alpha * 0.55f, 0f, 1.2f);
			string text = v.Text;
			if (text != null && Project(Vector3.Lerp(vector, vector2, MathF.Min(1f, 6f / MathF.Max(num, 0.01f))), out var at))
			{
				Label(at, text, vector3, alpha * Ease(num4 / 0.25));
			}
			return;
		}
		Line(vector, vector2, vector3, alpha * 0.55f, 1.3f);
		double num5 = 1.7;
		double num6 = num4 % num5 / num5;
		if (num4 < v.Duration)
		{
			Dot(Vector3.Lerp(vector, vector2, (float)num6), 2.2f, vector3, alpha * 0.7f * (float)Math.Sin(num6 * Math.PI));
		}
		bool flag = v.Normal.LengthSquared() > 0.5f;
		for (int i = 0; i < 2; i++)
		{
			double num7 = num4 - (double)i * 0.16;
			if ((!(num7 <= 0.0) && !(num7 >= 0.75)) || 1 == 0)
			{
				float num8 = (float)(num7 / 0.75);
				Vector2 at2;
				if (flag)
				{
					Ring(vector2 + v.Normal * 0.01f, v.Normal, 0.06f + num8 * 0.85f, Amber, alpha * (1f - num8), 36, 1.6f);
				}
				else if (Project(vector2, out at2))
				{
					_draw.AddCircle(at2, 5f + num8 * 26f, U(Amber, alpha * (1f - num8)), 32, 1.8f);
				}
			}
		}
		if (num4 < 0.3 && Project(vector2, out var at3))
		{
			_draw.AddCircleFilled(at3, 4f + 10f * (float)(1.0 - num4 / 0.3), U(White, alpha * (float)(1.0 - num4 / 0.3) * 0.8f), 24);
		}
		if (flag)
		{
			Ring(vector2 + v.Normal * 0.01f, v.Normal, 0.12f, Amber, alpha * 0.9f, 24, 1.4f, glow: false);
			Line(vector2, vector2 + v.Normal * 0.5f, Amber, alpha * Ease(num4 / 0.3), 1.4f, glow: false);
		}
		Dot(vector2, 3.2f, Amber, alpha);
		string text2 = v.Text;
		if (text2 != null && Project(vector2, out var at4))
		{
			Label(at4, text2, Amber, alpha * Ease((num4 - 0.1) / 0.25));
		}
	}

	private static float NiceStep(float length)
	{
		float[] steps = Steps;
		foreach (float num in steps)
		{
			if (length / num <= 24f)
			{
				return num;
			}
		}
		return 1000f;
	}

	private void DrawMeasure(Visual v, double t, float alpha)
	{
		Vector3[] points = v.Points;
		if (points.Length < 2)
		{
			return;
		}
		int num = (v.Closed ? points.Length : (points.Length - 1));
		float[] array = new float[num];
		float num2 = 0f;
		for (int i = 0; i < num; i++)
		{
			array[i] = Vector3.Distance(points[i], points[(i + 1) % points.Length]);
			num2 += array[i];
		}
		double num3 = Math.Clamp(0.3 + (double)(num2 / 70f), 0.35, 0.95);
		float num4 = Ease(t / num3) * num2;
		float num5 = 0f;
		Vector4 color = v.Color;
		Dot(points[0], 3.2f, color, alpha);
		for (int j = 0; j < num; j++)
		{
			if (!(num4 > num5))
			{
				break;
			}
			Vector3 vector = points[j];
			Vector3 vector2 = points[(j + 1) % points.Length];
			float num6 = array[j];
			float num7 = MathF.Min(1f, (num4 - num5) / MathF.Max(num6, 0.0001f));
			Vector3 vector3 = Vector3.Lerp(vector, vector2, num7);
			Line(vector, vector3, color, alpha, 1.9f);
			Ticks(vector, vector2, num6, num7, color, alpha);
			if (num7 >= 1f)
			{
				Dot(vector2, 3.2f * (1f + 0.5f * MathF.Max(0f, 1f - (float)(t - num3) * 4f)), color, alpha);
			}
			else
			{
				Dot(vector3, 3.4f, White, alpha);
			}
			num5 += num6;
		}
		if (t < num3)
		{
			return;
		}
		float num8 = alpha * Ease((t - num3) / 0.3);
		string[] texts;
		if (v.Legs && points.Length == 2)
		{
			Vector3 vector4 = new Vector3(points[1].X, points[1].Y, points[0].Z);
			Dashed(points[0], vector4, color, alpha * 0.55f, 0.15f, (float)t * 0.4f);
			Dashed(vector4, points[1], color, alpha * 0.55f, 0.15f, (float)t * 0.4f);
			texts = v.Texts;
			if (texts != null && texts.Length > 2)
			{
				string text = v.Texts[1];
				if (text != null && Project(Vector3.Lerp(points[0], vector4, 0.5f), out var at))
				{
					Label(at, text, color, num8 * 0.9f, 6f);
				}
				string text2 = v.Texts[2];
				if (text2 != null && Project(Vector3.Lerp(vector4, points[1], 0.5f), out var at2))
				{
					Label(at2, text2, color, num8 * 0.9f, 6f);
				}
			}
		}
		texts = v.Texts;
		if (texts != null && texts.Length > 0)
		{
			for (int k = 0; k < num; k++)
			{
				if (v.Legs ? (k == 0) : (k < v.Texts.Length))
				{
					string text3 = v.Texts[k];
					if (text3 != null && Project(Vector3.Lerp(points[k], points[(k + 1) % points.Length], 0.5f), out var at3))
					{
						Label(at3, text3, color, num8);
					}
				}
			}
		}
		string text4 = v.Text;
		if (text4 != null)
		{
			Vector3 game = (v.Closed ? (points.Aggregate(Vector3.Zero, (Vector3 s, Vector3 q) => s + q) / points.Length) : points[^1]);
			if (Project(game, out var at4))
			{
				Label(at4, text4, White, num8, (!v.Closed) ? 26 : 0);
			}
		}
	}

	private void Ticks(Vector3 a, Vector3 b, float length, float part, Vector4 color, float alpha)
	{
		if (length < 0.2f || !Segment(a, b, out var sa, out var sb))
		{
			return;
		}
		float num = NiceStep(length);
		int num2 = (int)(length * part / num);
		if (num2 < 1 || Vector2.Distance(sa, sb) / (length / num) < 7f)
		{
			return;
		}
		for (int i = 1; i <= num2; i++)
		{
			float num3 = (float)i * num;
			if (num3 >= length - num * 0.2f)
			{
				break;
			}
			if (Segment(Vector3.Lerp(a, b, num3 / length), Vector3.Lerp(a, b, num3 / length + 0.001f), out var sa2, out var sb2))
			{
				Vector2 vector = sb2 - sa2;
				if (vector.LengthSquared() < 1E-06f)
				{
					vector = sb - sa;
				}
				if (!(vector.LengthSquared() < 1E-06f))
				{
					Vector2 vector2 = Vector2.Normalize(new Vector2(0f - vector.Y, vector.X));
					float num4 = ((i % 5 == 0) ? 7f : 3.5f);
					_draw.AddLine(sa2 - vector2 * num4, sa2 + vector2 * num4, U(Bright(color), alpha * 0.85f), 1.2f);
				}
			}
		}
	}

	private void DrawProbe(Visual v, double t, float alpha)
	{
		Vector3 vector = v.Points[0];
		Vector3 vector2 = v.Points[1];
		double num = Math.Clamp((vector.Z - vector2.Z) / 22f, 0.14, 0.42);
		Vector4 vector3 = (v.Hit ? v.Color : Violet);
		if (t < num)
		{
			float num2 = (float)(t / num);
			num2 *= num2;
			Vector3 vector4 = Vector3.Lerp(vector, vector2, num2);
			Fading(vector, vector4, vector3, alpha * 0.1f, alpha * 0.7f, 1.4f, 5);
			Dot(vector4, 3f, vector3, alpha);
			return;
		}
		double num3 = t - num;
		Line(vector, vector2, vector3, alpha * 0.22f, 1f, glow: false);
		if (!v.Hit)
		{
			if (Project(vector2, out var at))
			{
				_draw.AddLine(at - new Vector2(4f), at + new Vector2(4f), U(vector3, alpha), 1.5f);
				_draw.AddLine(at + new Vector2(-4f, 4f), at + new Vector2(4f, -4f), U(vector3, alpha), 1.5f);
			}
			string text = v.Text;
			if (text != null && Project(vector2, out var at2))
			{
				Label(at2, text, vector3, alpha * Ease(num3 / 0.25));
			}
			return;
		}
		for (int i = 0; i < 2; i++)
		{
			double num4 = num3 - (double)i * 0.18;
			if ((!(num4 <= 0.0) && !(num4 >= 0.7)) || 1 == 0)
			{
				float num5 = (float)(num4 / 0.7);
				Ring(vector2 + new Vector3(0f, 0f, 0.02f), Vector3.UnitZ, 0.05f + num5 * 0.7f, vector3, alpha * (1f - num5), 32, 1.4f, glow: false);
			}
		}
		Dot(vector2, 2.8f, vector3, alpha);
		string text2 = v.Text;
		if (text2 != null && Project(vector2, out var at3))
		{
			Label(at3, text2, vector3, alpha * Ease((num3 - 0.1) / 0.25));
		}
	}

	private void DrawSphere(Visual v, double t, float alpha)
	{
		Vector3 vector = v.Points[0];
		float radius = v.Radius * Ease(t / 0.55);
		Ring(vector, Vector3.UnitZ, radius, v.Color, alpha * 0.9f, 72, 1.6f);
		Ring(vector, Vector3.UnitX, radius, v.Color, alpha * 0.3f, 48, 1.1f, glow: false);
		Ring(vector, Vector3.UnitY, radius, v.Color, alpha * 0.3f, 48, 1.1f, glow: false);
		if (!v.Annotation && t < 2.2)
		{
			double num = t % 1.1 / 1.1;
			Ring(vector, Vector3.UnitZ, v.Radius * (float)(0.2 + num * 0.9), v.Color, alpha * (float)(1.0 - num) * 0.5f, 64, 1.2f, glow: false);
		}
		Dot(vector, 2.4f, v.Color, alpha);
		string text = v.Text;
		if (text != null && Project(vector + new Vector3(0f, 0f, v.Radius), out var at))
		{
			Label(at, text, v.Color, alpha);
		}
	}

	private void DrawRegion(Visual v, double t, float alpha)
	{
		Vector3 min = v.Points[0];
		Vector3 max = v.Points[1];
		float amount = Ease(t / 0.5);
		(int, int)[] edges = Edges;
		for (int i = 0; i < edges.Length; i++)
		{
			(int, int) tuple = edges[i];
			int item = tuple.Item1;
			int item2 = tuple.Item2;
			Vector3 vector = Corner(min, max, item);
			Line(vector, Vector3.Lerp(vector, Corner(min, max, item2), amount), v.Color, alpha * 0.85f, 1.5f);
		}
		if (t < 1.2)
		{
			float z = min.Z + (max.Z - min.Z) * Ease(t / 1.2);
			float num = (float)(1.0 - t / 1.2);
			Line(new Vector3(min.X, min.Y, z), new Vector3(max.X, min.Y, z), v.Color, alpha * num, 1.2f);
			Line(new Vector3(max.X, min.Y, z), new Vector3(max.X, max.Y, z), v.Color, alpha * num, 1.2f);
			Line(new Vector3(max.X, max.Y, z), new Vector3(min.X, max.Y, z), v.Color, alpha * num, 1.2f);
			Line(new Vector3(min.X, max.Y, z), new Vector3(min.X, min.Y, z), v.Color, alpha * num, 1.2f);
		}
	}

	private void DrawFlash(Visual v, double t, float alpha)
	{
		Vector3 vector = v.Points[0];
		Vector3 vector2 = v.Points[1];
		if (t < 0.5)
		{
			float num = Ease(t / 0.5);
			float z = (v.Removal ? (vector2.Z - (vector2.Z - vector.Z) * num) : (vector.Z + (vector2.Z - vector.Z) * num));
			Vector3 min = vector;
			Vector3 max = vector2;
			max.Z = z;
			DrawBox(min, max, v.Color, alpha * 0.9f, 1.5f, glow: true);
			Line(new Vector3(vector.X, vector.Y, z), new Vector3(vector2.X, vector2.Y, z), v.Color, alpha * 0.35f, 1f, glow: false);
			Line(new Vector3(vector2.X, vector.Y, z), new Vector3(vector.X, vector2.Y, z), v.Color, alpha * 0.35f, 1f, glow: false);
		}
		else if (v.Removal)
		{
			Vector3 min2 = vector;
			Vector3 max = vector2;
			max.Z = vector.Z + 0.02f;
			DrawBrackets(min2, max, v.Color, alpha * 0.6f * (float)Math.Max(0.0, 1.0 - (t - 0.5) / 1.2));
		}
		else
		{
			float num2 = (float)Math.Max(0.25, 1.0 - (t - 0.5) / 1.4);
			DrawBox(vector, vector2, v.Color, alpha * num2 * 0.6f, 1.2f, glow: false);
			DrawBrackets(vector, vector2, v.Color, alpha * num2);
		}
	}

	private void DrawPin(Visual v, double t, float alpha)
	{
		Vector3 vector = v.Points[0];
		float num = 0.5f + 0.5f * MathF.Sin((float)t * 4f);
		Vector3 vector2 = vector + new Vector3(0f, 0f, 0.9f * Ease(t / 0.3));
		Line(vector, vector2, v.Color, alpha * 0.8f, 1.4f);
		Ring(vector + new Vector3(0f, 0f, 0.02f), Vector3.UnitZ, 0.12f + 0.1f * num, v.Color, alpha * (0.4f + 0.4f * num), 28, 1.3f, glow: false);
		Dot(vector, 3.4f, v.Color, alpha);
		string text = v.Text;
		if (text != null && Project(vector2, out var at))
		{
			Label(at, text, v.Color, alpha * Ease((t - 0.15) / 0.25), 4f);
		}
	}

	private void DrawArrow(Visual v, double t, float alpha)
	{
		Vector3 a = v.Points[0];
		Vector3 b = Vector3.Lerp(v.Points[0], v.Points[1], Ease(t / 0.45));
		Line(a, b, v.Color, alpha, 2.2f);
		if (Segment(a, b, out var sa, out var sb) && Vector2.Distance(sa, sb) > 4f)
		{
			Vector2 vector = Vector2.Normalize(sb - sa);
			Vector2 vector2 = new Vector2(vector.X * MathF.Cos(2.6f) - vector.Y * MathF.Sin(2.6f), vector.X * MathF.Sin(2.6f) + vector.Y * MathF.Cos(2.6f));
			Vector2 vector3 = new Vector2(vector.X * MathF.Cos(-2.6f) - vector.Y * MathF.Sin(-2.6f), vector.X * MathF.Sin(-2.6f) + vector.Y * MathF.Cos(-2.6f));
			_draw.AddTriangleFilled(sb, sb + vector2 * 13f, sb + vector3 * 13f, U(Bright(v.Color), alpha));
		}
		string text = v.Text;
		if (text != null && Project(v.Points[0], out var at))
		{
			Label(at, text, v.Color, alpha * Ease((t - 0.3) / 0.25), 6f);
		}
	}

	private void DrawPath(Visual v, double t, float alpha)
	{
		Vector3[] points = v.Points;
		int num = (v.Closed ? points.Length : (points.Length - 1));
		float num2 = Ease(t / 0.6) * (float)num;
		for (int i = 0; i < num && num2 > (float)i; i++)
		{
			Vector3 a = points[i];
			Vector3 b = Vector3.Lerp(points[i], points[(i + 1) % points.Length], MathF.Min(1f, num2 - (float)i));
			Line(a, b, v.Color, alpha * 0.25f, 3f, glow: false);
			Dashed(a, b, v.Color, alpha, 0.35f, (0f - (float)t) * 0.8f, 1.8f);
		}
		Vector3[] array = points;
		foreach (Vector3 p in array)
		{
			Dot(p, 2.6f, v.Color, alpha);
		}
		string text = v.Text;
		if (text != null && Project(points[0], out var at))
		{
			Label(at, text, v.Color, alpha * Ease((t - 0.4) / 0.25));
		}
	}

	private void DrawReticle(Visual v, double t, float alpha)
	{
		if (Project(v.Points[0], out var at))
		{
			float num = 14f + 26f * (1f - Ease(t / 0.35));
			float num2 = (float)t * 0.8f + (1f - Ease(t / 0.35)) * 1.6f;
			for (int i = 0; i < 4; i++)
			{
				float num3 = num2 + (float)i * (float)Math.PI / 2f;
				Vector2 vector = at + new Vector2(MathF.Cos(num3), MathF.Sin(num3)) * num;
				Vector2 vector2 = new Vector2(MathF.Cos(num3 + 2.36f), MathF.Sin(num3 + 2.36f)) * 7f;
				Vector2 vector3 = new Vector2(MathF.Cos(num3 - 2.36f), MathF.Sin(num3 - 2.36f)) * 7f;
				_draw.AddLine(vector, vector + vector2, U(Amber, alpha), 2f);
				_draw.AddLine(vector, vector + vector3, U(Amber, alpha), 2f);
			}
			Dot2(at, 2.6f, Amber, alpha);
			string text = v.Text;
			if (text != null)
			{
				Label(at, text, Amber, alpha * Ease((t - 0.2) / 0.25), num + 6f);
			}
		}
	}

	private void DrawFootprint(Visual v, double t, float alpha)
	{
		Vector3 vector = v.Points[0];
		Span<Vector3> span = v.Points.AsSpan(1);
		if (span.Length < 3)
		{
			return;
		}
		float amount = Ease(t / 0.5);
		if (Project(vector, out var at))
		{
			for (int i = 0; i < span.Length; i++)
			{
				if (Project(Vector3.Lerp(vector, span[i], amount), out var at2) && Project(Vector3.Lerp(vector, span[(i + 1) % span.Length], amount), out var at3))
				{
					_draw.AddTriangleFilled(at, at2, at3, U(v.Color, alpha * 0.07f));
				}
			}
		}
		for (int j = 0; j < span.Length; j++)
		{
			Line(Vector3.Lerp(vector, span[j], amount), Vector3.Lerp(vector, span[(j + 1) % span.Length], amount), v.Color, alpha * 0.75f, 1.5f);
		}
		string text = v.Text;
		if (text != null && Project(vector, out var at4))
		{
			Label(at4, text, White, alpha * Ease((t - 0.4) / 0.3), 30f);
		}
	}

	private void DrawSweep()
	{
		double num = _now - _sweepAt;
		if ((!(num < 0.0) && !(num > 0.5)) || 1 == 0)
		{
			float num2 = Ease(num / 0.5) * _viewport.Y;
			float num3 = (float)(1.0 - num / 0.5);
			_draw.AddRectFilledMultiColor(new Vector2(0f, MathF.Max(0f, num2 - 90f)), new Vector2(_viewport.X, num2), U(Cyan, 0f), U(Cyan, 0f), U(Cyan, 0.16f * num3), U(Cyan, 0.16f * num3));
			_draw.AddLine(new Vector2(0f, num2), new Vector2(_viewport.X, num2), U(Bright(Cyan), 0.7f * num3), 1.6f);
		}
	}

	private void DrawShutter()
	{
		double num = _now - _shutterAt;
		if ((!(num < 0.0) && !(num > 0.5)) || 1 == 0)
		{
			float num2 = (float)(1.0 - num / 0.5);
			float num3 = 18f + 10f * Ease(num / 0.5);
			float num4 = 34f;
			_draw.AddRect(Vector2.Zero, _viewport, U(White, 0.55f * num2 * num2), 0f, ImDrawFlags.None, 6f);
			Vector2[] array = new Vector2[4]
			{
				new Vector2(num3, num3),
				new Vector2(_viewport.X - num3, num3),
				new Vector2(_viewport.X - num3, _viewport.Y - num3),
				new Vector2(num3, _viewport.Y - num3)
			};
			Vector2[] array2 = new Vector2[4]
			{
				new Vector2(1f, 0f),
				new Vector2(-1f, 0f),
				new Vector2(-1f, 0f),
				new Vector2(1f, 0f)
			};
			Vector2[] array3 = new Vector2[4]
			{
				new Vector2(0f, 1f),
				new Vector2(0f, 1f),
				new Vector2(0f, -1f),
				new Vector2(0f, -1f)
			};
			for (int i = 0; i < 4; i++)
			{
				_draw.AddLine(array[i], array[i] + array2[i] * num4, U(White, 0.9f * num2), 2.5f);
				_draw.AddLine(array[i], array[i] + array3[i] * num4, U(White, 0.9f * num2), 2.5f);
			}
		}
	}

	private Vector4 Hue(double phase)
	{
		return Vector4.Lerp(Cyan, Violet, 0.5f + 0.5f * (float)Math.Sin(phase));
	}

	private void DrawEdges()
	{
		float num = (Locked ? Ease((_now - _lockedAt) / 0.6) : ((float)Math.Max(0.0, 1.0 - (_now - _releasedAt) / 0.6)));
		bool num2 = _running > 0 || _now - _activityAt < 0.7;
		float w = _viewport.X;
		float h = _viewport.Y;
		if (num > 0f)
		{
			float num3 = 0.5f + 0.5f * MathF.Sin((float)(_now * 6.2831854820251465 / 3.8));
			float num4 = (70f + 50f * num3) * (0.6f + 0.4f * num);
			float alpha = (0.3f + 0.3f * num3) * num;
			double num5 = _now * 0.55;
			Vector4 c = Hue(num5);
			Vector4 c2 = Hue(num5 + 1.6);
			Vector4 c3 = Hue(num5 + 3.1);
			Vector4 c4 = Hue(num5 + 4.7);
			_draw.AddRectFilledMultiColor(new Vector2(0f, 0f), new Vector2(w, num4), U(c, alpha), U(c2, alpha), U(c2, 0f), U(c, 0f));
			_draw.AddRectFilledMultiColor(new Vector2(0f, h - num4), new Vector2(w, h), U(c4, 0f), U(c3, 0f), U(c3, alpha), U(c4, alpha));
			_draw.AddRectFilledMultiColor(new Vector2(0f, 0f), new Vector2(num4, h), U(c, alpha), U(c, 0f), U(c4, 0f), U(c4, alpha));
			_draw.AddRectFilledMultiColor(new Vector2(w - num4, 0f), new Vector2(w, h), U(c2, 0f), U(c2, alpha), U(c3, alpha), U(c3, 0f));
			float alpha2 = (0.55f + 0.35f * num3) * num;
			float num6 = 2.5f;
			_draw.AddRectFilledMultiColor(new Vector2(0f, 0f), new Vector2(w, num6), U(c, alpha2), U(c2, alpha2), U(c2, alpha2), U(c, alpha2));
			_draw.AddRectFilledMultiColor(new Vector2(0f, h - num6), new Vector2(w, h), U(c4, alpha2), U(c3, alpha2), U(c3, alpha2), U(c4, alpha2));
			_draw.AddRectFilledMultiColor(new Vector2(0f, 0f), new Vector2(num6, h), U(c, alpha2), U(c, alpha2), U(c4, alpha2), U(c4, alpha2));
			_draw.AddRectFilledMultiColor(new Vector2(w - num6, 0f), new Vector2(w, h), U(c2, alpha2), U(c2, alpha2), U(c3, alpha2), U(c3, alpha2));
		}
		if (!num2)
		{
			return;
		}
		float perimeter = 2f * (w + h);
		float num7 = (Locked ? 1f : 0.7f);
		float num8 = (float)(_now * 0.6 % 1.0) * perimeter;
		for (int i = 0; i < 2; i++)
		{
			for (int j = 0; j < 26; j++)
			{
				float num9 = 1f - (float)j / 26f;
				Vector2 center = Along(num8 + (float)i * perimeter / 2f - (float)(j * 11));
				Vector4 c5 = Vector4.Lerp(Violet, White, num9 * num9);
				_draw.AddCircleFilled(center, 1f + 3.2f * num9, U(c5, num7 * num9 * 0.9f), 12);
				if (j == 0)
				{
					_draw.AddCircleFilled(center, 11f, U(Cyan, num7 * 0.22f), 20);
				}
			}
		}
		Vector2 Along(float s)
		{
			s = (s % perimeter + perimeter) % perimeter;
			if (s < w)
			{
				return new Vector2(s, 1.5f);
			}
			if (s < w + h)
			{
				return new Vector2(w - 1.5f, s - w);
			}
			if (s < 2f * w + h)
			{
				return new Vector2(w - (s - w - h), h - 1.5f);
			}
			return new Vector2(1.5f, h - (s - 2f * w - h));
		}
	}

	private void DrawPill(Vector2 pointer, bool pointerOver)
	{
		_buttonShown = false;
		double num = _now - _activityAt;
		float num2 = (Locked ? 1f : ((float)Math.Clamp((4.0 - num) / 0.6, 0.0, 1.0)));
		if (num2 <= 0f)
		{
			return;
		}
		bool flag = _running > 0 || num < 0.9;
		string text = (Locked ? Loc.F("{0} has control", Agent) : Agent);
		string text2 = ((flag || !Locked) ? ((_activity ?? Loc.T("Working")) + (flag ? "..." : "")) : (Reason ?? Loc.T("Working in the view")));
		if (Locked & flag)
		{
			string reason = Reason;
			if (reason != null)
			{
				text2 = text2 + "  ·  " + reason;
			}
		}
		string text3 = Loc.T("Take back control");
		Vector2 vector = ImGui.CalcTextSize(text);
		Vector2 vector2 = ImGui.CalcTextSize(text2);
		Vector2 vector3 = ImGui.CalcTextSize(text3);
		float num3 = vector.Y + 16f;
		float num4 = 36f;
		float num5 = 12f;
		float x = num4 + vector.X + num5 + vector2.X + 18f + (Locked ? (num5 + vector3.X + 22f) : 0f);
		x = MathF.Min(x, _viewport.X - 24f);
		Vector2 vector4 = new Vector2(MathF.Round((_viewport.X - x) / 2f), _viewport.Y - 46f - num3 + 8f * (1f - num2));
		Vector2 vector5 = vector4 + new Vector2(x, num3);
		_draw.AddRectFilled(vector4 - new Vector2(4f), vector5 + new Vector2(4f), U(Cyan, 0.06f * num2), num3 / 2f + 4f);
		_draw.AddRectFilled(vector4, vector5, U(Ink, 0.9f * num2), num3 / 2f);
		_draw.AddRect(vector4, vector5, U(Hue(_now * 0.55), 0.75f * num2), num3 / 2f, ImDrawFlags.None, 1.3f);
		if (flag)
		{
			float num6 = vector4.X + (float)(_now * 0.9 % 1.0) * (x + 80f) - 40f;
			float num7 = MathF.Max(vector4.X + num3 / 2f, num6 - 40f);
			float num8 = MathF.Min(vector5.X - num3 / 2f, num6 + 40f);
			if (num8 > num7)
			{
				_draw.AddRectFilledMultiColor(new Vector2(num7, vector4.Y + 1f), new Vector2(MathF.Max(num7, num6), vector4.Y + 2.5f), U(White, 0f), U(White, 0.7f * num2), U(White, 0.7f * num2), U(White, 0f));
				_draw.AddRectFilledMultiColor(new Vector2(MathF.Min(num8, num6), vector4.Y + 1f), new Vector2(num8, vector4.Y + 2.5f), U(White, 0.7f * num2), U(White, 0f), U(White, 0f), U(White, 0.7f * num2));
			}
		}
		Vector2 vector6 = new Vector2(vector4.X + 18f, (vector4.Y + vector5.Y) / 2f);
		float num9 = 0.5f + 0.5f * MathF.Sin((float)(_now * 6.2831854820251465 / 1.9));
		_draw.AddCircleFilled(vector6, 9f + 2f * num9, U(Hue(_now * 0.8), 0.22f * num2), 24);
		_draw.AddCircleFilled(vector6, 5.2f, U(Hue(_now * 0.8 + 1.0), num2), 20);
		_draw.AddCircleFilled(vector6 - new Vector2(1.4f), 2f, U(White, 0.85f * num2), 10);
		if (flag)
		{
			float num10 = (float)(_now * 5.5);
			_draw.PathArcTo(vector6, 9.5f, num10, num10 + 3.8f, 24);
			_draw.PathStroke(U(White, 0.85f * num2), ImDrawFlags.None, 1.8f);
		}
		Vector2 vector7 = new Vector2(vector4.X + num4, vector4.Y + 8f);
		_draw.PushClipRect(vector4, vector5, intersect_with_current_clip_rect: true);
		_draw.AddText(vector7, U(White, num2), text);
		_draw.AddText(vector7 + new Vector2(vector.X + num5, 0f), U(Muted, num2), text2);
		_draw.PopClipRect();
		if (Locked)
		{
			_buttonMax = new Vector2(vector5.X - 5f, vector5.Y - 5f);
			_buttonMin = new Vector2(_buttonMax.X - vector3.X - 20f, vector4.Y + 5f);
			bool flag2 = pointerOver && pointer.X >= _buttonMin.X && pointer.Y >= _buttonMin.Y && pointer.X <= _buttonMax.X && pointer.Y <= _buttonMax.Y;
			_draw.AddRectFilled(_buttonMin, _buttonMax, U(Cyan, (flag2 ? 0.95f : 0.16f) * num2), (_buttonMax.Y - _buttonMin.Y) / 2f);
			_draw.AddText(new Vector2(_buttonMin.X + 10f, _buttonMin.Y + (_buttonMax.Y - _buttonMin.Y - vector3.Y) / 2f), U(flag2 ? Ink : Bright(Cyan), num2), text3);
			_buttonShown = true;
		}
	}
}
