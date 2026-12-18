using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Numerics;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using NCWE.Core;
using NCWE.Core.Animation;
using NCWE.Core.Animation.Locomotion;
using NCWE.Core.Fx;
using NCWE.Core.Import;
using NCWE.Core.MeshEditing;
using NCWE.Core.Navigation;
using NCWE.Core.Terrain;
using NCWE.Export;
using NCWE.Formats;
using NCWE.Formats.Animation;
using NCWE.Formats.CustomDecals;
using NCWE.Formats.CustomMeshes;
using NCWE.Formats.CustomSounds;
using NCWE.Formats.GameAudio;
using NCWE.Formats.Puppets;
using NCWE.Formats.Traffic;
using NCWE.Render;
using NCWE.Studio.Animation;
using NCWE.Studio.Credits;
using NCWE.Studio.Session;
using NCWE.Studio.UvEditor;
using NCWE.Studio.Vfx;
using NCWE.Studio.Viewport;
using WinRT;
using WinRT.Interop;
using WinRT.NCWE_StudioVtableClasses;
using Windows.System;
using WolvenKit.Common.FNV1A;

namespace NCWE.Studio;

[WinRTRuntimeClassName("Windows.Foundation.IClosable")]
[WinRTExposedType(typeof(NCWE_Studio_AutomationWinRTTypeDetails))]
internal sealed class Automation : IDisposable
{
	private readonly record struct RayHit(float Distance, Vector3 Point, string Id, Vector3? Normal);

	private sealed record RoadInfo(string id, string name, string type, float banking, int segments, float[][] points, RoadGround? terrain = null, bool overpass = false, int junctions = 0);

	private sealed record Label(int label, string id, string name, int x, int y);

	private sealed record ObjectInfo(string id, string name, bool canEdit, bool deleted, bool mismatch, int instance, int instances, int placement, ulong sector, string? mesh, float[] position);

	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private readonly record struct VfxTarget(string Kind, string Name, int Emitter, int Index, VfxSelection Selection);

	private const int MaximumRays = 512;

	private string _client = "script";

	private const int MaximumBatch = 2000;

	private D3DRenderer? _previewRenderer;

	private static List<RoadTemplateItem>? s_roadTypes;

	private readonly Dictionary<string, IReadOnlyList<ArchiveResource>> _resourcesByExtension = new Dictionary<string, IReadOnlyList<ArchiveResource>>();

	public const string DefaultPipe = "ncwe-studio";

	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		IncludeFields = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly CancellationTokenSource _stop = new CancellationTokenSource();

	private readonly MainWindow _window;

	private readonly BridgeActivity _activity;

	private readonly string _name;

	private SplashWindow? _splash;

	private readonly object _materialTrialOwner = new object();

	private static readonly JsonSerializerOptions PopulationJson = new JsonSerializerOptions(ProjectStorage.JsonOptions)
	{
		PropertyNameCaseInsensitive = true,
		Converters = { (JsonConverter)new JsonStringEnumConverter() }
	};

	private static bool Show(JsonElement c)
	{
		if (c.TryGetProperty("show", out var value))
		{
			return value.ValueKind != JsonValueKind.False;
		}
		return true;
	}

	private static bool Flag(JsonElement c, string key)
	{
		if (c.TryGetProperty(key, out var value))
		{
			return value.ValueKind == JsonValueKind.True;
		}
		return false;
	}

	private static string Metres(float d)
	{
		if (!(MathF.Abs(d) < 10f))
		{
			if (MathF.Abs(d) < 1000f)
			{
				return $"{d:0.0} m";
			}
			return $"{d / 1000f:0.00} km";
		}
		return $"{d:0.00} m";
	}

	private static float Heading(Vector3 d)
	{
		return (MathF.Atan2(0f - d.X, d.Y) * 180f / (float)Math.PI + 360f) % 360f;
	}

	private static Vector3 Direction(float heading)
	{
		return new Vector3(0f - MathF.Sin(heading * (float)Math.PI / 180f), MathF.Cos(heading * (float)Math.PI / 180f), 0f);
	}

	private object Control(ViewportController v, JsonElement c)
	{
		bool flag = !c.TryGetProperty("locked", out var value) || value.ValueKind != JsonValueKind.False;
		if (flag)
		{
			v.LockForAgent(_client, Str(c, "reason"));
		}
		else
		{
			v.Ai.Release("agent");
			v.Ai.Did("Gave the view back");
		}
		StudioSession session = v.Session;
		string status;
		if (!flag)
		{
			status = v.Ai.Agent + " gave the view back.";
		}
		else
		{
			string agent = v.Ai.Agent;
			string reason = v.Ai.Reason;
			status = agent + " has taken the view" + ((reason != null) ? (": " + reason) : "") + ".";
		}
		session.Status = status;
		return new
		{
			ok = true,
			control = v.Ai.State()
		};
	}

	private object Say(JsonElement c)
	{
		bool flag = Flag(c, "clear");
		bool flag2 = c.TryGetProperty("id", out var value) && value.ValueKind == JsonValueKind.Number;
		string text = Str(c, "text");
		if (flag && text == null && !flag2)
		{
			return new
			{
				ok = true,
				cleared = _window.FeedClear(),
				feed = 0
			};
		}
		if (flag)
		{
			_window.FeedClear();
		}
		string text2 = Str(c, "kind")?.Trim().ToLowerInvariant();
		if (text2 != null && !MainWindow.IsFeedKind(text2))
		{
			throw new InvalidDataException("kind: plan, doing, done, info, warning, error or question.");
		}
		string text3 = Str(c, "status")?.Trim().ToLowerInvariant();
		switch (text3)
		{
		default:
			throw new InvalidDataException("status: running, done or failed.");
		case null:
		case "running":
		case "done":
		case "failed":
		{
			string[] array = ((c.TryGetProperty("steps", out var value2) && value2.ValueKind == JsonValueKind.Array) ? (from s in value2.EnumerateArray()
				where s.ValueKind == JsonValueKind.String
				select s.GetString().Trim() into s
				where s.Length > 0
				select s).ToArray() : null);
			int[] array2 = ((c.TryGetProperty("done_steps", out var value3) && value3.ValueKind == JsonValueKind.Array) ? (from s in value3.EnumerateArray()
				where s.ValueKind == JsonValueKind.Number
				select s.GetInt32()).ToArray() : null);
			if (flag2)
			{
				int @int = value.GetInt32();
				if (!_window.FeedUpdate(@int, text2, text, text3, array, array2))
				{
					throw new InvalidOperationException($"No message {@int} in the feed any more (it left or was cleared): post a new one.");
				}
				return new
				{
					ok = true,
					id = @int,
					feed = _window.FeedCount
				};
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				throw new InvalidDataException("text: what to tell the user (one or two sentences).");
			}
			int id = _window.FeedPost(AiPresence.AgentName(_client), text2 ?? "info", text, array ?? Array.Empty<string>());
			if (array2 != null || text3 != null)
			{
				_window.FeedUpdate(id, null, null, text3, null, array2);
			}
			return new
			{
				ok = true,
				id = id,
				feed = _window.FeedCount
			};
		}
		}
	}

	private object Raycast(StudioSession s, ViewportController v, JsonElement c)
	{
		HashSet<string> ignore = Ids(c, "ignore").ToHashSet(StringComparer.Ordinal);
		bool show = Show(c);
		float num = Float(c, "max_distance", 500f);
		if (c.TryGetProperty("rays", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			JsonElement[] array = value.EnumerateArray().ToArray();
			if (array.Length > 512)
			{
				throw new InvalidDataException($"{array.Length} rays: at most {512} per call.");
			}
			bool normals = (c.TryGetProperty("normal", out var value2) ? (value2.ValueKind == JsonValueKind.True) : (array.Length <= 16));
			object[] array2 = new object[array.Length];
			int num2 = 0;
			for (int i = 0; i < array.Length; i++)
			{
				(Vector3 Origin, Vector3 Direction) tuple = RayOf(array[i]);
				Vector3 item = tuple.Origin;
				Vector3 item2 = tuple.Direction;
				(bool, object, RayHit?) tuple2 = Cast(s, v, item, item2, array[i].TryGetProperty("max_distance", out var value3) ? value3.GetSingle() : num, ignore, normals, show, array.Length <= 12, Math.Min(1.4, (double)i * 0.035));
				array2[i] = tuple2.Item2;
				if (tuple2.Item1)
				{
					num2++;
				}
			}
			return new
			{
				ok = true,
				rays = array.Length,
				hits = num2,
				results = array2
			};
		}
		(Vector3 Origin, Vector3 Direction) tuple3 = RayOf(c);
		Vector3 item3 = tuple3.Origin;
		Vector3 item4 = tuple3.Direction;
		bool normals2 = !c.TryGetProperty("normal", out var value4) || value4.ValueKind != JsonValueKind.False;
		(bool, object, RayHit?) tuple4 = Cast(s, v, item3, item4, num, ignore, normals2, show, label: true, 0.0);
		if (!tuple4.Item1)
		{
			return new
			{
				ok = true,
				hit = false
			};
		}
		RayHit value5 = tuple4.Item3.Value;
		float distance = R(value5.Distance);
		float[] point = A(value5.Point);
		Vector3? normal = value5.Normal;
		object normal2;
		if (normal.HasValue)
		{
			Vector3 valueOrDefault = normal.GetValueOrDefault();
			normal2 = A(valueOrDefault);
		}
		else
		{
			normal2 = null;
		}
		string id = value5.Id;
		ScenePlacement scenePlacement = s.Document.TryGetObject(value5.Id);
		return new
		{
			ok = true,
			hit = true,
			distance = distance,
			point = point,
			normal = (float[])normal2,
			id = id,
			@object = (((object)scenePlacement != null) ? Info(s, scenePlacement, detail: false) : null)
		};
	}

	private static (Vector3 Origin, Vector3 Direction) RayOf(JsonElement c)
	{
		Vector3 vector = V3(c.GetProperty("origin"));
		Vector3 item;
		if (c.TryGetProperty("direction", out var value))
		{
			item = V3(value);
		}
		else
		{
			item = (c.TryGetProperty("towards", out var value2) ? (V3(value2) - vector) : (-Vector3.UnitZ));
		}
		return (Origin: vector, Direction: item);
	}

	private static (bool Hit, object Reply, RayHit? Data) Cast(StudioSession s, ViewportController v, Vector3 origin, Vector3 direction, float maximum, IReadOnlySet<string> ignore, bool normals, bool show, bool label, double delay)
	{
		if (!float.IsFinite(direction.LengthSquared()) || direction.LengthSquared() < 1E-12f)
		{
			throw new InvalidDataException("A ray needs a direction (or a towards point away from its origin).");
		}
		Vector3 vector = Vector3.Normalize(direction);
		(float, string)? tuple = s.RaycastGame(origin, vector, maximum, ignore);
		(float, string) valueOrDefault;
		Vector3 vector2;
		Vector3? vector4;
		if (tuple.HasValue)
		{
			valueOrDefault = tuple.GetValueOrDefault();
			vector2 = origin + vector * valueOrDefault.Item1;
			if (normals)
			{
				Vector3? vector3 = SurfaceNormal(s, origin, vector, valueOrDefault.Item1, valueOrDefault.Item2, ignore);
				if (vector3.HasValue)
				{
					Vector3 valueOrDefault2 = vector3.GetValueOrDefault();
					vector4 = valueOrDefault2;
					goto IL_0107;
				}
			}
			vector4 = null;
			goto IL_0107;
		}
		if (show)
		{
			v.Ai.Ray(origin, origin + vector * MathF.Min(maximum, 60f), hit: false, default, label ? "no hit" : null, delay);
		}
		return (Hit: false, Reply: new
		{
			hit = false
		}, Data: null);
		IL_0107:
		Vector3? normal = vector4;
		if (show)
		{
			v.Ai.Ray(origin, vector2, hit: true, normal.GetValueOrDefault(), label ? Metres(valueOrDefault.Item1) : null, delay);
		}
		float distance = R(valueOrDefault.Item1);
		float[] point = A(vector2);
		object normal2;
		if (normal.HasValue)
		{
			Vector3 valueOrDefault3 = normal.GetValueOrDefault();
			normal2 = A(valueOrDefault3);
		}
		else
		{
			normal2 = null;
		}
		return (Hit: true, Reply: new
		{
			hit = true,
			distance = distance,
			point = point,
			normal = (float[])normal2,
			id = valueOrDefault.Item2
		}, Data: new RayHit(valueOrDefault.Item1, vector2, valueOrDefault.Item2, normal));
	}

	private static Vector3? SurfaceNormal(StudioSession s, Vector3 origin, Vector3 unit, float distance, string id, IReadOnlySet<string> ignore)
	{
		Vector3 vector = Vector3.Normalize(Vector3.Cross(unit, (MathF.Abs(unit.Z) < 0.9f) ? Vector3.UnitZ : Vector3.UnitX));
		Vector3 vector2 = Vector3.Cross(unit, vector);
		float num = Math.Clamp(distance * 0.004f, 0.01f, 0.06f);
		Vector3 vector3 = origin + unit * distance;
		Vector3? vector4 = Neighbour(vector * num);
		if (vector4.HasValue)
		{
			Vector3 valueOrDefault = vector4.GetValueOrDefault();
			vector4 = Neighbour(vector2 * num);
			if (vector4.HasValue)
			{
				Vector3 valueOrDefault2 = vector4.GetValueOrDefault();
				if (Vector3.Distance(valueOrDefault, vector3) > num * 8f || Vector3.Distance(valueOrDefault2, vector3) > num * 8f)
				{
					return null;
				}
				Vector3 value = Vector3.Cross(valueOrDefault - vector3, valueOrDefault2 - vector3);
				if (value.LengthSquared() < 1E-14f)
				{
					return null;
				}
				value = Vector3.Normalize(value);
				return (Vector3.Dot(value, unit) > 0f) ? (-value) : value;
			}
		}
		return null;
		Vector3? Neighbour(Vector3 offset)
		{
			(float, string)? tuple = s.RaycastGame(origin + offset, unit, distance * 1.5f + 1f, ignore);
			if (tuple.HasValue)
			{
				(float, string) valueOrDefault3 = tuple.GetValueOrDefault();
				if (valueOrDefault3.Item2 == id)
				{
					return origin + offset + unit * valueOrDefault3.Item1;
				}
			}
			return null;
		}
	}

	private static object Ground(StudioSession s, ViewportController v, JsonElement c)
	{
		HashSet<string> ignore = Ids(c, "ignore").ToHashSet(StringComparer.Ordinal);
		float num = Float(c, "probe_above", 2f);
		float num2 = Float(c, "max_depth", 600f);
		JsonElement[] array = c.GetProperty("points").EnumerateArray().ToArray();
		bool flag = Show(c);
		bool flag2 = array.Length <= 16;
		int num3 = Math.Max(1, array.Length / 600);
		double num4 = Math.Min(1.4, (double)array.Length * 0.03);
		float z = Coordinates.ViewToGame(s.Camera.Eye).Z + 300f;
		object[] array2 = new object[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			JsonElement e = array[i];
			bool flag3 = e.GetArrayLength() >= 3;
			Vector3 vector = (flag3 ? V3(e) : new Vector3(e[0].GetSingle(), e[1].GetSingle(), z));
			(float, string)? tuple = s.GroundBelow(vector, flag3 ? num : 0f, flag3 ? num2 : 2000f, ignore);
			int num5 = i;
			object anon;
			if (tuple.HasValue)
			{
				(float, string) valueOrDefault = tuple.GetValueOrDefault();
				anon = new
				{
					x = R(vector.X),
					y = R(vector.Y),
					z = R(valueOrDefault.Item1),
					id = valueOrDefault.Item2
				};
			}
			else
			{
				anon = new
				{
					x = R(vector.X),
					y = R(vector.Y),
					z = (float?)null,
					id = (string)null
				};
			}
			array2[num5] = anon;
			if (!flag || i % num3 != 0)
			{
				continue;
			}
			double delay = ((array.Length > 1) ? (num4 * (double)i / (double)(array.Length - 1)) : 0.0);
			if (tuple.HasValue)
			{
				(float, string) valueOrDefault2 = tuple.GetValueOrDefault();
				Vector3 vector2 = vector;
				vector2.Z = valueOrDefault2.Item1;
				Vector3 vector3 = vector2;
				float z2 = MathF.Min(flag3 ? (vector.Z + num) : (valueOrDefault2.Item1 + 6f), valueOrDefault2.Item1 + 12f);
				AiPresence ai = v.Ai;
				vector2 = vector3;
				vector2.Z = z2;
				ai.Probe(vector2, vector3, hit: true, flag2 ? $"z {valueOrDefault2.Item1:0.00}" : null, delay);
			}
			else
			{
				Vector3 vector4;
				if (!flag3)
				{
					Vector3 vector2 = vector;
					vector2.Z = Coordinates.ViewToGame(s.Camera.Eye).Z;
					vector4 = vector2;
				}
				else
				{
					Vector3 vector2 = vector;
					vector2.Z = vector.Z + num;
					vector4 = vector2;
				}
				Vector3 vector5 = vector4;
				v.Ai.Probe(vector5, vector5 - new Vector3(0f, 0f, 6f), hit: false, flag2 ? "no ground" : null, delay);
			}
		}
		return new
		{
			ok = true,
			results = array2
		};
	}

	private static Vector3 PointOn(StudioSession s, JsonElement p, float lift = 0f)
	{
		if (p.ValueKind != JsonValueKind.Array || p.GetArrayLength() < 2)
		{
			throw new InvalidDataException("Expected a point [x, y, z] (or [x, y] on the ground).");
		}
		if (p.GetArrayLength() >= 3)
		{
			return V3(p);
		}
		Vector3 vector = new Vector3(p[0].GetSingle(), p[1].GetSingle(), Coordinates.ViewToGame(s.Camera.Eye).Z + 300f);
		(float, string) tuple = s.GroundBelow(vector, 0f, 2000f) ?? throw new InvalidOperationException($"No loaded surface at ({vector.X:0.##}, {vector.Y:0.##}): move the camera there first.");
		Vector3 result = vector;
		result.Z = tuple.Item1 + lift;
		return result;
	}

	private static object Measure(StudioSession s, ViewportController v, JsonElement c)
	{
		bool flag = Show(c);
		double duration = Math.Max(0f, Float(c, "duration", 20f));
		if (c.TryGetProperty("points", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			Vector3[] array = (from p in value.EnumerateArray()
				select PointOn(s, p)).ToArray();
			if (array.Length < 2)
			{
				throw new InvalidDataException("A measure needs two points at least.");
			}
			bool flag2 = Flag(c, "closed") && array.Length >= 3;
			int num = (flag2 ? array.Length : (array.Length - 1));
			object[] array2 = new object[num];
			string[] array3 = new string[num];
			float num2 = 0f;
			float num3 = 0f;
			for (int num4 = 0; num4 < num; num4++)
			{
				Vector3 vector = array[num4];
				Vector3 vector2 = array[(num4 + 1) % array.Length];
				Vector3 d = vector2 - vector;
				float num5 = d.Length();
				float num6 = new Vector2(d.X, d.Y).Length();
				num2 += num5;
				num3 += num6;
				array3[num4] = Metres(num5);
				array2[num4] = new
				{
					from = A(vector),
					to = A(vector2),
					length = R(num5),
					horizontal = R(num6),
					dz = R(d.Z),
					heading = R(Heading(d))
				};
			}
			float? value2 = null;
			if (flag2)
			{
				float num7 = 0f;
				for (int num8 = 0; num8 < array.Length; num8++)
				{
					Vector3 vector3 = array[num8];
					Vector3 vector4 = array[(num8 + 1) % array.Length];
					num7 += vector3.X * vector4.Y - vector4.X * vector3.Y;
				}
				value2 = MathF.Abs(num7) / 2f;
			}
			if (num == 1)
			{
				Vector3 d2 = array[1] - array[0];
				float num9 = new Vector2(d2.X, d2.Y).Length();
				bool flag3 = num9 > 0.05f && MathF.Abs(d2.Z) > 0.05f;
				if (flag)
				{
					v.Ai.Measure(array, (!flag3) ? new string[1] { Metres(d2.Length()) } : new string[3]
					{
						Metres(d2.Length()),
						"flat " + Metres(num9),
						"height " + Metres(MathF.Abs(d2.Z))
					}, null, flag3, closed: false, AiPresence.Cyan, duration);
				}
				return new
				{
					ok = true,
					from = A(array[0]),
					to = A(array[1]),
					distance = R(d2.Length()),
					horizontal = R(num9),
					dz = R(d2.Z),
					heading = R(Heading(d2)),
					slope_degrees = R(MathF.Atan2(d2.Z, num9) * 180f / (float)Math.PI),
					grade_percent = ((num9 > 0.0001f) ? new float?(R(d2.Z / num9 * 100f)) : ((float?)null))
				};
			}
			if (flag)
			{
				v.Ai.Measure(array, array3, flag2 ? $"perimeter {Metres(num2)}  ·  area {value2:0.0} m²" : ("total " + Metres(num2)), legs: false, flag2, AiPresence.Cyan, duration);
			}
			float length = R(num2);
			float horizontal = R(num3);
			bool closed = flag2;
			float? perimeter = (flag2 ? new float?(R(num2)) : ((float?)null));
			float? area;
			if (value2.HasValue)
			{
				float valueOrDefault = value2.GetValueOrDefault();
				area = R(valueOrDefault);
			}
			else
			{
				area = null;
			}
			return new
			{
				ok = true,
				length = length,
				horizontal = horizontal,
				closed = closed,
				perimeter = perimeter,
				area = area,
				segments = array2
			};
		}
		StudioSession s2 = s;
		if (!c.TryGetProperty("from", out var value3))
		{
			throw new InvalidDataException("Give points, or from and to (points or object ids).");
		}
		(Vector3 Point, Bounds3? Box, string? Name) tuple = Endpoint(s2, value3);
		Vector3 item = tuple.Point;
		Bounds3? item2 = tuple.Box;
		string item3 = tuple.Name;
		StudioSession s3 = s;
		if (!c.TryGetProperty("to", out var value4))
		{
			throw new InvalidDataException("Give points, or from and to (points or object ids).");
		}
		(Vector3 Point, Bounds3? Box, string? Name) tuple2 = Endpoint(s3, value4);
		Vector3 item4 = tuple2.Point;
		Bounds3? item5 = tuple2.Box;
		string item6 = tuple2.Name;
		Vector3 d3 = item4 - item;
		float num10 = new Vector2(d3.X, d3.Y).Length();
		object obj = null;
		if (item2.HasValue || item5.HasValue)
		{
			Bounds3 bounds = item2 ?? new Bounds3(item, item);
			Bounds3 bounds2 = item5 ?? new Bounds3(item4, item4);
			Vector3 vector5 = default;
			Vector3 vector6 = default;
			Vector3 vector7 = default;
			bool flag4 = true;
			for (int num11 = 0; num11 < 3; num11++)
			{
				float num12 = bounds.Min[num11];
				float num13 = bounds.Max[num11];
				float num14 = bounds2.Min[num11];
				float num15 = bounds2.Max[num11];
				if (num13 < num14)
				{
					vector5[num11] = num13;
					vector6[num11] = num14;
					vector7[num11] = num14 - num13;
					flag4 = false;
				}
				else if (num15 < num12)
				{
					vector5[num11] = num12;
					vector6[num11] = num15;
					vector7[num11] = num12 - num15;
					flag4 = false;
				}
				else
				{
					float num16 = (MathF.Max(num12, num14) + MathF.Min(num13, num15)) / 2f;
					int index = num11;
					float value5 = (vector6[num11] = num16);
					vector5[index] = value5;
				}
			}
			float num18 = vector7.Length();
			obj = new
			{
				distance = R(num18),
				x = R(vector7.X),
				y = R(vector7.Y),
				z = R(vector7.Z),
				from = A(vector5),
				to = A(vector6),
				overlapping = flag4
			};
			if (flag)
			{
				if (item2.HasValue)
				{
					Bounds3 valueOrDefault2 = item2.GetValueOrDefault();
					v.Ai.Brackets(valueOrDefault2, AiPresence.Violet, 0.0, duration);
				}
				if (item5.HasValue)
				{
					Bounds3 valueOrDefault3 = item5.GetValueOrDefault();
					v.Ai.Brackets(valueOrDefault3, AiPresence.Violet, 0.1, duration);
				}
				if (!flag4)
				{
					v.Ai.Measure(new Vector3[2] { vector5, vector6 }, new string[1] { "gap " + Metres(num18) }, null, legs: false, closed: false, AiPresence.Amber, duration);
				}
				else
				{
					v.Ai.Measure(new Vector3[2] { item, item4 }, new string[1] { "overlapping" }, null, legs: false, closed: false, AiPresence.Red, duration);
				}
			}
		}
		else if (flag)
		{
			bool flag5 = num10 > 0.05f && MathF.Abs(d3.Z) > 0.05f;
			v.Ai.Measure(new Vector3[2] { item, item4 }, (!flag5) ? new string[1] { Metres(d3.Length()) } : new string[3]
			{
				Metres(d3.Length()),
				"flat " + Metres(num10),
				"height " + Metres(MathF.Abs(d3.Z))
			}, null, flag5, closed: false, AiPresence.Cyan, duration);
		}
		return new
		{
			ok = true,
			from = new
			{
				point = A(item),
				name = item3
			},
			to = new
			{
				point = A(item4),
				name = item6
			},
			distance = R(d3.Length()),
			horizontal = R(num10),
			dz = R(d3.Z),
			heading = R(Heading(d3)),
			slope_degrees = R(MathF.Atan2(d3.Z, num10) * 180f / (float)Math.PI),
			gap = obj,
			note = ((obj == null) ? null : "distance is between the centres (of the boxes); gap is the clearance between the boxes (0 on axes where they overlap).")
		};
	}

	private static (Vector3 Point, Bounds3? Box, string? Name) Endpoint(StudioSession s, JsonElement e)
	{
		if (e.ValueKind == JsonValueKind.String)
		{
			string text = e.GetString();
			ScenePlacement scenePlacement = s.Document.TryGetObject(text) ?? throw new InvalidOperationException("No object " + text + ".");
			Bounds3? bounds = s.GameBounds(scenePlacement);
			return (Point: bounds?.Center ?? scenePlacement.Transform.Position, Box: bounds, Name: scenePlacement.Name);
		}
		return (Point: PointOn(s, e), Box: null, Name: null);
	}

	private static object MeasureSpace(StudioSession s, ViewportController v, JsonElement c)
	{
		JsonElement property = c.GetProperty("position");
		Vector3 vector = ((property.ValueKind == JsonValueKind.Array && property.GetArrayLength() == 2) ? PointOn(s, property, Float(c, "height", 1.2f)) : PointOn(s, property));
		int count = Math.Clamp(Int(c, "directions", 16), 4, 72);
		float num = Math.Clamp(Float(c, "max_distance", 40f), 1f, 500f);
		float first = Float(c, "heading", 0f);
		HashSet<string> ignore = Ids(c, "ignore").ToHashSet(StringComparer.Ordinal);
		bool flag = Show(c);
		double duration = Math.Max(0f, Float(c, "duration", 20f));
		float?[] distances = new float?[count];
		Vector3[] array = new Vector3[count];
		object[] array2 = new object[count];
		for (int i = 0; i < count; i++)
		{
			float num2 = (first + (float)i * 360f / (float)count) % 360f;
			Vector3 vector2 = Direction(num2);
			(float, string)? tuple = s.RaycastGame(vector, vector2, num, ignore);
			distances[i] = tuple?.Item1;
			array[i] = vector + vector2 * (tuple?.Item1 ?? num);
			array2[i] = new
			{
				heading = R(num2),
				distance = ((!tuple.HasValue) ? ((float?)null) : new float?(R(tuple.GetValueOrDefault().Item1))),
				point = (tuple.HasValue ? A(array[i]) : null),
				id = tuple?.Item2
			};
			if (flag)
			{
				v.Ai.Ray(vector, array[i], tuple.HasValue, default, (count <= 16 && tuple.HasValue) ? Metres(tuple.GetValueOrDefault().Item1) : null, (double)i * 0.035, duration);
			}
		}
		(float, string)? tuple2 = s.RaycastGame(vector, Vector3.UnitZ, 200f, ignore);
		(float, string)? tuple3 = s.RaycastGame(vector, -Vector3.UnitZ, 200f, ignore);
		float? num3;
		if (tuple3.HasValue)
		{
			(float, string) valueOrDefault = tuple3.GetValueOrDefault();
			num3 = vector.Z - valueOrDefault.Item1;
		}
		else
		{
			num3 = null;
		}
		float? num4 = num3;
		float? num5;
		if (tuple2.HasValue)
		{
			(float, string) valueOrDefault2 = tuple2.GetValueOrDefault();
			num5 = vector.Z + valueOrDefault2.Item1;
		}
		else
		{
			num5 = null;
		}
		float? num6 = num5;
		(float, float?)[] array3 = (from num9 in Enumerable.Range(0, count / 2)
			select (Heading: (first + (float)num9 * 360f / (float)count) % 360f, Width: Across(num9))).Where(((float Heading, float? Width) w) =>
		{
			float? item = w.Width;
			return item.HasValue;
		}).ToArray();
		(float, float?) tuple4 = ((array3.Length != 0) ? array3.MinBy(((float Heading, float? Width) w) => w.Width) : default((float, float?)));
		float? num7 = ((count % 4 == 0) ? Across(0) : ((float?)null));
		float? num8 = ((count % 4 == 0) ? Across(count / 4) : ((float?)null));
		float[] open_headings = (from num9 in Enumerable.Range(0, count).Where((int num10) =>
			{
				float? num9 = distances[num10];
				return !num9.HasValue;
			})
			select R((first + (float)num9 * 360f / (float)count) % 360f)).ToArray();
		object obj;
		if (flag)
		{
			if (num7.HasValue)
			{
				float valueOrDefault3 = num7.GetValueOrDefault();
				if (num8.HasValue)
				{
					float valueOrDefault4 = num8.GetValueOrDefault();
					obj = $"{valueOrDefault4:0.0} × {valueOrDefault3:0.0} m";
					goto IL_04e9;
				}
			}
			obj = ((array3.Length != 0) ? $"narrowest {tuple4.Item2:0.0} m" : "open space");
			goto IL_04e9;
		}
		goto IL_067a;
		IL_0552:
		string text2;
		string text = (string)text2;
		string text3;
		v.Ai.Footprint(vector, array, text3 + text, (double)count * 0.035 + 0.25, duration);
		if (num4.HasValue)
		{
			float valueOrDefault5 = num4.GetValueOrDefault();
			if (num6.HasValue)
			{
				float valueOrDefault6 = num6.GetValueOrDefault();
				AiPresence ai = v.Ai;
				Vector3[] array4 = new Vector3[2];
				Vector3 vector3 = vector;
				vector3.Z = valueOrDefault5;
				array4[0] = vector3;
				vector3 = vector;
				vector3.Z = valueOrDefault6;
				array4[1] = vector3;
				ai.Measure(array4, new string[1] { "height " + Metres(valueOrDefault6 - valueOrDefault5) }, null, legs: false, closed: false, AiPresence.Green, duration);
				goto IL_067a;
			}
		}
		if (num4.HasValue)
		{
			float valueOrDefault7 = num4.GetValueOrDefault();
			AiPresence ai2 = v.Ai;
			Vector3 top = vector;
			Vector3 vector3 = vector;
			vector3.Z = valueOrDefault7;
			ai2.Probe(top, vector3, hit: true, $"floor z {valueOrDefault7:0.00}", (double)count * 0.035, duration);
		}
		goto IL_067a;
		IL_0754:
		float? width_east_west;
		if (num8.HasValue)
		{
			float valueOrDefault8 = num8.GetValueOrDefault();
			width_east_west = R(valueOrDefault8);
		}
		else
		{
			width_east_west = null;
		}
		float? width_north_south;
		if (num7.HasValue)
		{
			float valueOrDefault9 = num7.GetValueOrDefault();
			width_north_south = R(valueOrDefault9);
		}
		else
		{
			width_north_south = null;
		}
		float[] position;
		object floor;
		object ceiling;
		float? clear_height;
		return new
		{
			ok = true,
			position = position,
			floor = (_003C_003Ef__AnonymousType18<float, float, string>)floor,
			ceiling = (_003C_003Ef__AnonymousType19<float, float, string>)ceiling,
			clear_height = clear_height,
			width_east_west = width_east_west,
			width_north_south = width_north_south,
			narrowest = ((array3.Length != 0) ? new
			{
				width = R(tuple4.Item2.Value),
				heading = R(tuple4.Item1)
			} : null),
			open_headings = open_headings,
			note = "headings: 0 = +Y (north), 90 = -X (west), counter-clockwise; widths add opposite rays; open_headings found nothing within max_distance (doorways, open air).",
			rays = array2
		};
		IL_04e9:
		text3 = (string)obj;
		if (num4.HasValue)
		{
			float valueOrDefault10 = num4.GetValueOrDefault();
			if (num6.HasValue)
			{
				float valueOrDefault11 = num6.GetValueOrDefault();
				text2 = $"  ·  height {valueOrDefault11 - valueOrDefault10:0.00} m";
				goto IL_0552;
			}
		}
		text2 = "";
		goto IL_0552;
		IL_067a:
		position = A(vector);
		if (num4.HasValue)
		{
			float valueOrDefault12 = num4.GetValueOrDefault();
			floor = new
			{
				z = R(valueOrDefault12),
				below = R(vector.Z - valueOrDefault12),
				id = tuple3?.Item2
			};
		}
		else
		{
			floor = null;
		}
		if (num6.HasValue)
		{
			float valueOrDefault13 = num6.GetValueOrDefault();
			ceiling = new
			{
				z = R(valueOrDefault13),
				above = R(valueOrDefault13 - vector.Z),
				id = tuple2?.Item2
			};
		}
		else
		{
			ceiling = null;
		}
		if (num4.HasValue)
		{
			float valueOrDefault14 = num4.GetValueOrDefault();
			if (num6.HasValue)
			{
				float valueOrDefault15 = num6.GetValueOrDefault();
				clear_height = R(valueOrDefault15 - valueOrDefault14);
				goto IL_0754;
			}
		}
		clear_height = null;
		goto IL_0754;
		float? Across(int num10)
		{
			if (count % 2 == 0)
			{
				float? num9 = distances[num10];
				if (num9.HasValue)
				{
					float valueOrDefault16 = num9.GetValueOrDefault();
					num9 = distances[(num10 + count / 2) % count];
					if (num9.HasValue)
					{
						float valueOrDefault17 = num9.GetValueOrDefault();
						return valueOrDefault16 + valueOrDefault17;
					}
				}
			}
			return null;
		}
	}

	private static object Annotate(StudioSession s, ViewportController v, JsonElement c)
	{
		int cleared = (Flag(c, "clear") ? v.Ai.ClearAnnotations() : 0);
		double num = Math.Max(0f, Float(c, "duration", 30f));
		int num2 = 0;
		if (c.TryGetProperty("items", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value.EnumerateArray().Take(300))
			{
				string text = (Str(item2, "type") ?? Str(item2, "kind") ?? "point").ToLowerInvariant();
				string text2 = Str(item2, "text") ?? Str(item2, "label");
				double duration = ((item2.TryGetProperty("duration", out var value2) && value2.ValueKind == JsonValueKind.Number) ? Math.Max(0.0, value2.GetDouble()) : num);
				JsonElement item = item2;
				bool flag = ((text == "point" || text == "pin") ? true : false);
				Vector4 color = ColorOf(item, flag ? AiPresence.Amber : AiPresence.Cyan);
				Bounds3 box;
				switch (text)
				{
				case "point":
				case "pin":
					v.Ai.Pin(PointOn(s, item2.GetProperty("position")), text2, color, duration);
					break;
				case "label":
				case "text":
					v.Ai.Tag(PointOn(s, item2.GetProperty("position")), text2 ?? "", color, duration);
					break;
				case "arrow":
					v.Ai.Arrow(PointOn(s, item2.GetProperty("from")), PointOn(s, item2.GetProperty("to")), text2, color, duration);
					break;
				case "line":
				case "path":
				{
					Vector3[] array = (from p in item2.GetProperty("points").EnumerateArray()
						select PointOn(s, p)).ToArray();
					if (array.Length < 2)
					{
						throw new InvalidDataException("A line needs two points at least.");
					}
					v.Ai.Path(array, Flag(item2, "closed"), text2, color, duration);
					break;
				}
				case "measure":
				{
					Vector3[] points = (from p in item2.GetProperty("points").EnumerateArray()
						select PointOn(s, p)).ToArray();
					if (points.Length < 2)
					{
						throw new InvalidDataException("A measure needs two points at least.");
					}
					bool flag3 = Flag(item2, "closed") && points.Length >= 3;
					int count = (flag3 ? points.Length : (points.Length - 1));
					string[] labels = (from i in Enumerable.Range(0, count)
						select Metres(Vector3.Distance(points[i], points[(i + 1) % points.Length]))).ToArray();
					v.Ai.Measured(points, labels, text2, flag3, color, duration);
					break;
				}
				case "box":
				{
					Vector3? vector = OptV3(item2, "min");
					if (vector.HasValue)
					{
						Vector3 valueOrDefault2 = vector.GetValueOrDefault();
						vector = OptV3(item2, "max");
						if (vector.HasValue)
						{
							Vector3 valueOrDefault3 = vector.GetValueOrDefault();
							box = new Bounds3(Vector3.Min(valueOrDefault2, valueOrDefault3), Vector3.Max(valueOrDefault2, valueOrDefault3));
							goto IL_0622;
						}
					}
					Vector3 vector2 = OptV3(item2, "center") ?? throw new InvalidDataException("A box needs min and max, or center and size.");
					Vector3 vector3 = Size(item2);
					box = new Bounds3(vector2 - vector3 / 2f, vector2 + vector3 / 2f);
					goto IL_0622;
				}
				case "circle":
				case "sphere":
					v.Ai.Globe(PointOn(s, item2.GetProperty("center")), Float(item2, "radius", 1f), text2, color, duration);
					break;
				case "objects":
				{
					bool flag2 = true;
					foreach (string item3 in Ids(item2, "ids").Take(200))
					{
						Bounds3? bounds = s.GroupBounds(new _003C_003Ez__ReadOnlySingleElementList<string>(item3));
						if (bounds.HasValue)
						{
							Bounds3 valueOrDefault = bounds.GetValueOrDefault();
							v.Ai.Box(valueOrDefault, flag2 ? text2 : null, color, duration);
							flag2 = false;
						}
					}
					break;
				}
				default:
					{
						throw new InvalidDataException("Unknown annotation type " + text + " (point, label, arrow, line, measure, box, sphere, objects).");
					}
					IL_0622:
					v.Ai.Box(box, text2, color, duration);
					break;
				}
				num2++;
			}
		}
		return new
		{
			ok = true,
			shown = num2,
			cleared = cleared,
			on_screen = v.Ai.Count
		};
	}

	private static Vector3 Size(JsonElement item)
	{
		if (!item.TryGetProperty("size", out var value))
		{
			return Vector3.One;
		}
		if (value.ValueKind != JsonValueKind.Number)
		{
			return V3(value);
		}
		return new Vector3(value.GetSingle());
	}

	private static Vector4 ColorOf(JsonElement item, Vector4 fallback)
	{
		if (!item.TryGetProperty("color", out var value))
		{
			return fallback;
		}
		if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() >= 3)
		{
			return new Vector4(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle(), 1f);
		}
		string text = value.GetString()?.Trim().ToLowerInvariant() ?? "";
		if (text.StartsWith('#') && text.Length == 7 && int.TryParse(text.Substring(1), NumberStyles.HexNumber, null, out var result))
		{
			return new Vector4((float)((result >> 16) & 0xFF) / 255f, (float)((result >> 8) & 0xFF) / 255f, (float)(result & 0xFF) / 255f, 1f);
		}
		switch (text)
		{
		case "blue":
		case "cyan":
			return AiPresence.Cyan;
		case "violet":
		case "purple":
			return AiPresence.Violet;
		case "yellow":
		case "orange":
		case "amber":
			return AiPresence.Amber;
		case "green":
			return AiPresence.Green;
		case "red":
			return AiPresence.Red;
		case "white":
			return AiPresence.White;
		default:
			return fallback;
		}
	}

	private static void ShowRegion(ViewportController v, StudioSession.RegionQuery q, IEnumerable<ScenePlacement> found, Vector4 color)
	{
		Vector3? min = q.Min;
		if (min.HasValue)
		{
			Vector3 valueOrDefault = min.GetValueOrDefault();
			min = q.Max;
			if (min.HasValue)
			{
				Vector3 valueOrDefault2 = min.GetValueOrDefault();
				v.Ai.Region(Vector3.Min(valueOrDefault, valueOrDefault2), Vector3.Max(valueOrDefault, valueOrDefault2), color);
				goto IL_008b;
			}
		}
		min = q.Center;
		if (min.HasValue)
		{
			Vector3 valueOrDefault3 = min.GetValueOrDefault();
			v.Ai.Sphere(valueOrDefault3, q.Radius, color);
		}
		goto IL_008b;
		IL_008b:
		int num = 0;
		foreach (ScenePlacement item in found.Take(120))
		{
			Bounds3? bounds = v.Session.GameBounds(item);
			if (bounds.HasValue)
			{
				Bounds3 valueOrDefault4 = bounds.GetValueOrDefault();
				v.Ai.Brackets(valueOrDefault4, color, 0.25 + (double)num++ * 0.012);
			}
		}
	}

	private static Bounds3[] BoundsOf(StudioSession s, IEnumerable<string> ids)
	{
		return ids.Take(300).Select((string id) =>
		{
			ScenePlacement scenePlacement = s.Document.TryGetObject(id);
			return ((object)scenePlacement == null) ? ((Bounds3?)null) : s.GameBounds(scenePlacement);
		}).OfType<Bounds3>()
			.ToArray();
	}

	private static void ShowRemoved(ViewportController v, Bounds3[] boxes)
	{
		for (int i = 0; i < boxes.Length; i++)
		{
			v.Ai.Flash(boxes[i], AiPresence.Red, removal: true, Math.Min(0.8, (double)i * 0.02));
		}
	}

	private void ShowEdit(string op, JsonElement command, string reply)
	{
		ViewportController controller = _window.Controller;
		if (controller == null || !Show(command))
		{
			return;
		}
		List<string> list = new List<string>();
		if (op == null)
		{
			return;
		}
		Vector4 color;
		string text;
		switch (op.Length)
		{
		default:
			return;
		case 16:
			switch (op[4])
			{
			default:
				return;
			case 'e':
				if (!(op == "api.elements.add"))
				{
					return;
				}
				break;
			case 'p':
				if (!(op == "api.prefab.place"))
				{
					return;
				}
				break;
			}
			goto IL_01a2;
		case 13:
		{
			char c = op[4];
			if (c != 'd')
			{
				if (c != 't' || !(op == "api.transform"))
				{
					return;
				}
				color = AiPresence.Cyan;
				list.AddRange(Ids(command, "ids"));
				if (command.TryGetProperty("items", out var value2) && value2.ValueKind == JsonValueKind.Array)
				{
					list.AddRange((from x in value2.EnumerateArray()
						select Str(x, "id")).OfType<string>());
				}
				break;
			}
			if (!(op == "api.duplicate"))
			{
				return;
			}
			goto IL_01a2;
		}
		case 18:
		{
			char c = op[15];
			if (c != 'a')
			{
				if (c == 'e')
				{
					if (!(op == "api.occlusion.mesh"))
					{
						return;
					}
					goto IL_02fb;
				}
				if (c != 'f' || !(op == "api.collisions.fit"))
				{
					return;
				}
			}
			else if (!(op == "api.collisions.add"))
			{
				return;
			}
			goto IL_01a2;
		}
		case 19:
			switch (op[15])
			{
			default:
				return;
			case 'e':
				if (!(op == "api.collisions.edit"))
				{
					return;
				}
				break;
			case 'g':
				if (!(op == "api.collisions.game"))
				{
					return;
				}
				break;
			}
			goto IL_02fb;
		case 9:
			if (!(op == "api.place"))
			{
				return;
			}
			goto IL_01a2;
		case 20:
			if (!(op == "api.occlusion.expand"))
			{
				return;
			}
			goto IL_01a2;
		case 17:
			if (!(op == "api.elements.edit"))
			{
				return;
			}
			goto IL_02fb;
		case 10:
		case 11:
		case 12:
		case 14:
		case 15:
			return;
			IL_02fb:
			color = AiPresence.Cyan;
			text = Str(command, "id");
			if (text != null)
			{
				list.Add(text);
			}
			break;
			IL_01a2:
			color = AiPresence.Green;
			using (JsonDocument jsonDocument = JsonDocument.Parse(reply))
			{
				string[] array = new string[4] { "ids", "created", "element_ids", "collision_ids" };
				foreach (string propertyName in array)
				{
					if (jsonDocument.RootElement.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Array)
					{
						list.AddRange(from x in value.EnumerateArray()
							where x.ValueKind == JsonValueKind.String
							select x.GetString());
					}
				}
			}
			break;
		}
		int num = 0;
		foreach (string item in list.Distinct(StringComparer.Ordinal).Take(300))
		{
			ScenePlacement scenePlacement = controller.Session.Document.TryGetObject(item);
			if ((object)scenePlacement != null)
			{
				Bounds3 box = controller.Session.GameBounds(scenePlacement) ?? new Bounds3(scenePlacement.Transform.Position - new Vector3(0.3f), scenePlacement.Transform.Position + new Vector3(0.3f));
				controller.Ai.Flash(box, color, removal: false, Math.Min(1.0, (double)num++ * 0.03));
			}
		}
	}

	private async Task<object> AnimApi(StudioSession s, string op, JsonElement c)
	{
		AnimWorkspace w = _window.Anim;
		bool flag = !(op == "api.anim.package") || !(Str(c, "action") == "bundle");
		if (flag)
		{
			bool flag2;
			switch (op)
			{
			case "api.anim.state":
			case "api.anim.library":
			case "api.anim.game_banks":
			case "api.anim.game_animations":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		if (flag && !w.IsOpen && (!(op == "api.anim.open") || !c.TryGetProperty("on", out var value) || value.GetBoolean()) && !_window.SetAnimationOpen(open: true))
		{
			throw new InvalidOperationException("Open the game first: the animation studio plays animations on the game's characters.");
		}
		switch (op)
		{
		case "api.anim.state":
			return AnimState(w);
		case "api.anim.open":
		{
			_window.SetAnimationOpen(!c.TryGetProperty("on", out var value20) || value20.GetBoolean());
			return AnimState(w);
		}
		case "api.anim.library":
			return new
			{
				ok = true,
				animations = s.Animations.List().Select((AnimAsset a) =>
				{
					string id3 = a.Id;
					string name4 = a.Name;
					string clipId2 = a.ClipId;
					string kind = a.Kind.ToString().ToLowerInvariant();
					return new
					{
						id = id3,
						name = name4,
						clip_id = clipId2,
						kind = kind,
						source = a.Kind switch
						{
							AnimSourceKind.File => a.SourceFile + ((a.SourceClip.Length > 0) ? (" / " + a.SourceClip) : ""), 
							AnimSourceKind.Game => a.GameResource + " / " + a.GameAnimation, 
							_ => "", 
						},
						keys = a.Keys.Length,
						loops = a.Settings.Loop,
						modified = a.Modified
					};
				}).ToArray(),
				styles = (from x in s.Animations.ListStyles()
					select new
					{
						id = x.Id,
						style_id = x.Graph.Id,
						name = x.Name,
						states = x.Graph.States.Length,
						clips = x.Graph.Clips.Select((LocomotionClip cl) => new
						{
							id = cl.Id,
							animation = cl.Animation
						}).ToArray(),
						modified = x.Modified
					}).ToArray(),
				formats = AnimationImporter.Extensions
			};
		case "api.anim.import":
		{
			string text10 = Str(c, "path") ?? throw new ArgumentException("path of an animation file (FBX, glTF/GLB, BVH, DAE...) is required.");
			if (!File.Exists(text10))
			{
				throw new FileNotFoundException("No file " + text10);
			}
			List<string> clips = ((c.TryGetProperty("clips", out var value19) && value19.ValueKind == JsonValueKind.Array) ? (from x in value19.EnumerateArray()
				select x.GetString() ?? "").ToList() : null);
			IReadOnlyList<AnimAsset> saved = await w.ImportFileAsync(text10, clips, Str(c, "name"));
			if (saved.Count == 0)
			{
				throw new InvalidDataException(s.Status);
			}
			await WaitBuilt(w, 60000);
			return new
			{
				ok = true,
				imported = saved.Select((AnimAsset a) => new
				{
					id = a.Id,
					name = a.Name,
					clip = a.SourceClip,
					clip_id = a.ClipId
				}).ToArray(),
				state = AnimState(w)
			};
		}
		case "api.anim.game_banks":
		{
			IReadOnlyList<string> readOnlyList = GameAnimations.Banks(s.Index ?? throw new InvalidOperationException("Open the game first."), Str(c, "query"));
			return new
			{
				ok = true,
				total = readOnlyList.Count,
				banks = readOnlyList.Take(Math.Clamp(Int(c, "limit", 100), 1, 2000)).ToArray()
			};
		}
		case "api.anim.game_animations":
		{
			GameArchiveIndex? index = s.Index ?? throw new InvalidOperationException("Open the game first.");
			string bank = Str(c, "bank") ?? throw new ArgumentException("bank (a .anims path, from game_banks) is required.");
			IReadOnlyList<GameAnimations.Entry> source = GameAnimations.Animations(index, bank);
			return new
			{
				ok = true,
				bank = bank,
				rig = source.FirstOrDefault()?.Rig,
				animations = source.Select((GameAnimations.Entry e) => new
				{
					name = e.Name,
					seconds = Math.Round(e.Duration, 3)
				}).ToArray()
			};
		}
		case "api.anim.from_game":
		{
			string bank2 = Str(c, "bank") ?? throw new ArgumentException("bank is required.");
			string animation = Str(c, "animation") ?? throw new ArgumentException("animation is required.");
			w.OpenGame(bank2, animation);
			await WaitBuilt(w, 60000);
			return AnimState(w);
		}
		case "api.anim.new":
			if ((Str(c, "kind") ?? "animation") == "style")
			{
				w.NewStyle(Str(c, "name") ?? "Custom walk style", Str(c, "style_id"));
			}
			else
			{
				w.NewEmpty(Str(c, "name") ?? "New animation", Float(c, "seconds", 2f));
			}
			return AnimState(w);
		case "api.anim.load":
		{
			string text4 = Str(c, "id") ?? Str(c, "name") ?? throw new ArgumentException("id (or name) is required.");
			if (Str(c, "kind") == "style")
			{
				w.OpenStyle(s.Animations.GetStyle(text4) ?? throw new KeyNotFoundException("No style " + text4 + " (library lists them)."));
			}
			else
			{
				w.OpenAnimation(s.Animations.Find(text4) ?? throw new KeyNotFoundException("No animation " + text4 + " (library lists them)."));
			}
			await WaitBuilt(w, 60000);
			return AnimState(w);
		}
		case "api.anim.get":
			return w.EditingStyle ? ((object)new
			{
				ok = true,
				kind = "style",
				style = JsonNode.Parse(w.Style.ToJson())
			}) : ((object)new
			{
				ok = true,
				kind = "animation",
				animation = JsonNode.Parse(w.Animation.ToJson())
			});
		case "api.anim.put":
		{
			if (c.TryGetProperty("style", out var value13))
			{
				LocomotionStyle style = LocomotionStyle.FromJson(value13.GetRawText()) with
				{
					Id = w.Style.Id
				};
				w.PutStyle(style);
			}
			else
			{
				if (!c.TryGetProperty("animation", out var value14))
				{
					throw new ArgumentException("animation or style (a whole document, as get returns it) is required.");
				}
				AnimAsset animAsset5 = AnimAsset.FromJson(value14.GetRawText());
				animAsset5.Id = w.Animation.Id;
				w.PutAnimation(animAsset5);
				await WaitBuilt(w, 60000);
			}
			return AnimState(w);
		}
		case "api.anim.set":
		{
			bool quiet = c.TryGetProperty("quiet", out var value10) && value10.GetBoolean();
			w.EditAnimation((AnimAsset a) =>
			{
				JsonObject jsonObject = JsonNode.Parse(a.ToJson()).AsObject();
				if (c.TryGetProperty("set", out var value21))
				{
					Merge(jsonObject, value21);
				}
				else
				{
					Merge(jsonObject, c);
				}
				AnimAsset animAsset6 = AnimAsset.FromJson(jsonObject.ToJsonString());
				animAsset6.Id = a.Id;
				return animAsset6;
			}, quiet);
			await WaitBuilt(w, 60000);
			return AnimState(w);
		}
		case "api.anim.key":
		{
			string action = Str(c, "action") ?? "add";
			string bone = Str(c, "bone") ?? w.SelectedJoint ?? throw new ArgumentException("bone (a joint of the game rig: Hips, Spine1, LeftArm...) is required.");
			if (!CyberpunkRig.Load(w.Body).Names.ContainsKey(bone))
			{
				throw new ArgumentException("No joint " + bone + " on the game rig (state lists the joints).");
			}
			float time = Float(c, "time", w.Time);
			w.SelectJoint(bone);
			w.EditAnimation((AnimAsset a) =>
			{
				List<AnimKey> list3 = a.Keys.ToList();
				int num2 = list3.FindIndex((AnimKey k) => k.Bone == bone && MathF.Abs(k.Time - time) < 0.001f);
				string text13 = action;
				if (!(text13 == "remove"))
				{
					if (text13 == "clear")
					{
						list3.RemoveAll((AnimKey k) => k.Bone == bone);
					}
					else
					{
						AnimKey animKey2 = new AnimKey(bone, time, V("rotation", (num2 >= 0) ? list3[num2].Rotation : Vector3.Zero), V("move", (num2 >= 0) ? list3[num2].Move : Vector3.Zero));
						if (num2 >= 0)
						{
							list3[num2] = animKey2;
						}
						else
						{
							list3.Add(animKey2);
						}
					}
				}
				else if (num2 >= 0)
				{
					list3.RemoveAt(num2);
				}
				return a with
				{
					Keys = list3.ToArray()
				};
			});
			await WaitBuilt(w, 60000);
			return AnimState(w);
		}
		case "api.anim.select":
		{
			w.SelectJoint(Str(c, "joint"));
			string text12 = Str(c, "graph");
			if (text12 != null)
			{
				w.SelectGraph(text12);
			}
			return AnimState(w);
		}
		case "api.anim.mapping":
		{
			AnimSource source2 = w.Source;
			if ((object)source2 == null)
			{
				throw new InvalidOperationException((w.SourceError.Length > 0) ? w.SourceError : "The animation open has no source skeleton (or it is still being read).");
			}
			Dictionary<string, string> mapping = AnimBuild.Mapping(w.Animation, source2.Skeleton);
			return new
			{
				ok = true,
				convention = BoneMapping.Convention(source2.Skeleton),
				game_rig = AnimRetarget.IsGameRig(source2.Skeleton),
				source_bones = source2.Skeleton.Bones.Select((SourceBone b) => new
				{
					name = b.Name,
					parent = ((b.Parent >= 0) ? source2.Skeleton.Bones[b.Parent].Name : null)
				}).ToArray(),
				mapping = mapping,
				missing = BoneMapping.Missing(mapping, source2.Skeleton),
				required = BoneMapping.Required,
				notes = source2.Notes,
				clips = source2.Clips.Select((SourceClip cl) => new
				{
					name = cl.Name,
					frames = cl.Frames,
					fps = cl.Fps,
					seconds = Math.Round(cl.Duration, 3)
				}).ToArray()
			};
		}
		case "api.anim.style":
		{
			if (!w.EditingStyle)
			{
				w.ShowStyleMode(style: true);
			}
			string text11 = Str(c, "action") ?? "set";
			object made = null;
			switch (text11)
			{
			case "add_clip":
			{
				AnimAsset asset2 = s.Animations.Find(Str(c, "animation") ?? throw new ArgumentException("animation (id or name of the library) is required.")) ?? throw new KeyNotFoundException("No such animation in the library.");
				made = w.AddClipToStyle(asset2);
				string clipId = Str(c, "clip_id");
				if (clipId == null)
				{
					break;
				}
				string id2 = made as string;
				if (id2 == null || !(id2 != clipId))
				{
					break;
				}
				w.EditStyle((LocomotionGraph gr) => gr with
				{
					Clips = gr.Clips.Select((LocomotionClip x) => (!(x.Id == id2)) ? x : (x with
					{
						Id = clipId
					})).ToArray()
				});
				break;
			}
			case "add_state":
				made = w.AddState(Str(c, "name"), Str(c, "clip"));
				break;
			case "add_transition":
				made = w.AddTransition(Str(c, "from"), Str(c, "to"));
				break;
			default:
				w.EditStyle((LocomotionGraph gr) =>
				{
					JsonObject jsonObject = JsonNode.Parse(gr.ToJson()).AsObject();
					Merge(jsonObject, c.TryGetProperty("set", out var value21) ? value21 : c);
					return LocomotionGraph.FromJson(jsonObject.ToJsonString());
				});
				break;
			}
			await WaitStyle(w, 60000);
			return new
			{
				ok = true,
				made = made,
				state = AnimState(w)
			};
		}
		case "api.anim.package":
			switch (Str(c, "action") ?? "list")
			{
			case "bundle":
			{
				if (!c.TryGetProperty("packages", out var value15) || value15.ValueKind != JsonValueKind.Array)
				{
					throw new ArgumentException("packages is an array of saved package ids/names or absolute exported resource paths.");
				}
				LocomotionCollectionResult locomotionCollectionResult = await s.ExportLocomotionCollectionAsync(Str(c, "id") ?? throw new ArgumentException("A collection id is required."), Str(c, "name") ?? Str(c, "id"), (from jsonElement in value15.EnumerateArray()
					select jsonElement.GetString() ?? "").ToArray(), Path.GetFullPath(Str(c, "path") ?? throw new ArgumentException("An output folder path is required.")));
				if ((object)locomotionCollectionResult == null)
				{
					throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Collection export failed.");
				}
				return new
				{
					ok = true,
					resource = locomotionCollectionResult.ResourceName,
					directory = locomotionCollectionResult.ResourceDirectory,
					zip = locomotionCollectionResult.ZipPath,
					styles = locomotionCollectionResult.Styles,
					clips = locomotionCollectionResult.Clips,
					archives = locomotionCollectionResult.Archives,
					hint = "Each style keeps its id and transitions. After resource startup, read exports[resource]:catalogue(), then select its id with Open77.locomotion.set. Stop the original resources before loading this collection."
				};
			}
			case "create":
			{
				List<AnimAsset> list2 = new List<AnimAsset>();
				if (c.TryGetProperty("animations", out var value18) && value18.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement item in value18.EnumerateArray())
					{
						list2.Add(s.Animations.Find(item.GetString() ?? "") ?? throw new KeyNotFoundException("No animation " + item.GetString() + " in the library."));
					}
				}
				string name3 = Str(c, "name") ?? "My animations";
				if ((Str(c, "kind") ?? "clips") == "style")
				{
					w.NewStyle(name3, Str(c, "style_id"));
					foreach (AnimAsset item2 in list2)
					{
						w.AddClipToStyle(item2);
					}
					w.SaveStyle();
					return new
					{
						ok = true,
						package = Describe(s.Animations.GetStyle(w.Style.Id))
					};
				}
				LocomotionStyle p2 = w.NewClipPackage(name3, list2) ?? throw new InvalidOperationException("Not made.");
				return new
				{
					ok = true,
					package = Describe(p2)
				};
			}
			case "add":
			{
				LocomotionStyle locomotionStyle2 = Package();
				AnimAsset asset = s.Animations.Find(Str(c, "animation") ?? throw new ArgumentException("animation is required.")) ?? throw new KeyNotFoundException("No such animation.");
				if (w.Style.Id != locomotionStyle2.Id)
				{
					w.OpenStyle(locomotionStyle2);
				}
				w.AddClipToStyle(asset);
				w.SaveStyle();
				return new
				{
					ok = true,
					package = Describe(s.Animations.GetStyle(locomotionStyle2.Id))
				};
			}
			case "target":
			{
				LocomotionStyle locomotionStyle3 = Package();
				Open77Target open77Target = locomotionStyle3.Open77;
				string text9 = Str(c, "folder");
				if (text9 != null)
				{
					open77Target = open77Target with
					{
						ExportFolder = Path.GetFullPath(text9)
					};
				}
				if (c.TryGetProperty("auto", out var value16))
				{
					open77Target = open77Target with
					{
						AutoExport = value16.GetBoolean()
					};
				}
				if (c.TryGetProperty("example", out var value17))
				{
					open77Target = open77Target with
					{
						WriteExample = value17.GetBoolean()
					};
				}
				LocomotionStyle locomotionStyle4 = s.Animations.SaveStyle(locomotionStyle3 with
				{
					Open77 = open77Target
				});
				if (w.Style.Id == locomotionStyle4.Id)
				{
					w.OpenStyle(locomotionStyle4);
				}
				return new
				{
					ok = true,
					package = Describe(locomotionStyle4)
				};
			}
			case "export":
			{
				LocomotionStyle p = Package();
				if (w.EditingStyle && w.Style.Id == p.Id && w.StyleDirty)
				{
					w.SaveStyle();
				}
				string text8 = Str(c, "path");
				StudioSession.PackageExport packageExport = ((text8 == null) ? (await w.ExportPackage(p.Id, chooseFolder: false)) : (await s.ExportPackageAsync(p.Id, Path.GetFullPath(text8))));
				StudioSession.PackageExport packageExport2 = packageExport;
				if ((object)packageExport2 == null)
				{
					throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Export failed.");
				}
				return new
				{
					ok = true,
					resource = packageExport2.Result.ResourceName,
					directory = packageExport2.Result.ResourceDirectory,
					example = packageExport2.ExampleDirectory,
					package = Describe(s.Animations.GetStyle(p.Id))
				};
			}
			default:
				return new
				{
					ok = true,
					packages = s.Animations.ListStyles().Select(Describe).ToArray()
				};
			}
		case "api.anim.drive":
		{
			if (c.TryGetProperty("inputs", out var value8) && value8.ValueKind == JsonValueKind.Object)
			{
				foreach (JsonProperty item3 in value8.EnumerateObject())
				{
					AnimWorkspace animWorkspace = w;
					string name2 = item3.Name;
					double value9;
					if (item3.Value.ValueKind == JsonValueKind.True)
					{
						value9 = 1.0;
					}
					else
					{
						value9 = ((item3.Value.ValueKind == JsonValueKind.False) ? 0.0 : item3.Value.GetDouble());
					}
					animWorkspace.SetInput(name2, value9);
				}
			}
			string text2 = Str(c, "trigger");
			if (text2 != null)
			{
				w.Fire(text2);
			}
			if (!w.Playing)
			{
				w.SetPlaying(playing: true);
			}
			await Task.Delay(Math.Clamp(Int(c, "settle_ms", 600), 0, 10000));
			return AnimState(w);
		}
		case "api.anim.play":
		{
			string text = Str(c, "body");
			if (text != null)
			{
				w.SetBody((text.StartsWith("f", StringComparison.OrdinalIgnoreCase) || text.StartsWith("w", StringComparison.OrdinalIgnoreCase)) ? AnimBody.Female : AnimBody.Male);
			}
			if (c.TryGetProperty("restart", out var value2) && value2.GetBoolean())
			{
				w.Restart();
			}
			if (c.TryGetProperty("playing", out var value3))
			{
				w.SetPlaying(value3.GetBoolean());
			}
			if (c.TryGetProperty("speed", out var value4))
			{
				w.SetPlaybackSpeed(value4.GetSingle());
			}
			if (c.TryGetProperty("loop", out var value5))
			{
				w.SetLoopPlayback(value5.GetBoolean());
			}
			if (c.TryGetProperty("seek", out var value6))
			{
				w.Seek(value6.GetSingle());
			}
			if (c.TryGetProperty("style", out var value7))
			{
				w.ShowStyleMode(value7.GetBoolean());
			}
			await WaitBuilt(w, 60000);
			return AnimState(w);
		}
		case "api.anim.view":
		{
			AnimViewport animViewport = w.Scene3D ?? throw new InvalidOperationException("The animation scene is not ready.");
			SetAnimView(animViewport, c);
			return new
			{
				ok = true,
				view = new
				{
					yaw = animViewport.View.Yaw,
					pitch = animViewport.View.Pitch,
					distance = animViewport.View.Distance
				},
				grid = animViewport.ShowGrid,
				skeleton = animViewport.ShowSkeleton,
				character = animViewport.ShowCharacter,
				source = animViewport.ShowSource,
				follow = animViewport.Follow,
				root_motion = animViewport.RootMotion
			};
		}
		case "api.anim.screenshot":
		{
			AnimViewport v = w.Scene3D ?? throw new InvalidOperationException("The animation scene is not ready.");
			SetAnimView(v, c);
			if (c.TryGetProperty("time", out var value11))
			{
				w.Seek(value11.GetSingle());
			}
			await WaitBuilt(w, 60000);
			await Task.Delay(Math.Clamp(Int(c, "settle_ms", 400), 50, 10000));
			(byte[], int, int) tuple = v.Capture() ?? throw new InvalidOperationException("The animation scene could not be captured.");
			string fullPath = Path.GetFullPath(Str(c, "path") ?? Path.Combine(Path.GetTempPath(), "ncwe-anim.png"));
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
			File.WriteAllBytes(fullPath, VfxImages.Png(tuple.Item1, tuple.Item2, tuple.Item3, Math.Clamp(Int(c, "max_width", 1100), 160, 3840)));
			return new
			{
				ok = true,
				path = fullPath,
				time = w.Time,
				model = v.ModelStatus,
				failed = v.Failed
			};
		}
		case "api.anim.undo":
			w.Undo(Math.Clamp(Int(c, "steps", 1), 1, 200));
			return AnimState(w);
		case "api.anim.redo":
			w.Redo(Math.Clamp(Int(c, "steps", 1), 1, 200));
			return AnimState(w);
		case "api.anim.save":
		{
			if (w.EditingStyle)
			{
				LocomotionStyle locomotionStyle = w.SaveStyle() ?? throw new InvalidOperationException("Not saved.");
				return new
				{
					ok = true,
					kind = "style",
					id = locomotionStyle.Id,
					style_id = locomotionStyle.Graph.Id,
					name = locomotionStyle.Name
				};
			}
			string name = Str(c, "name");
			if (name != null && name.Length > 0)
			{
				w.EditAnimation((AnimAsset a) => a with
				{
					Name = name
				});
			}
			AnimAsset animAsset = w.SaveAnimation() ?? throw new InvalidOperationException("Not saved.");
			return new
			{
				ok = true,
				kind = "animation",
				id = animAsset.Id,
				name = animAsset.Name,
				clip_id = animAsset.ClipId
			};
		}
		case "api.anim.export":
		{
			string folder = Str(c, "path") ?? throw new ArgumentException("path (a folder outside the game) is required.");
			string text5 = Str(c, "kind") ?? "clips";
			if (text5 == "anims")
			{
				IReadOnlyList<string> files = (await s.ExportAnimsAsync(w.Animation, new _003C_003Ez__ReadOnlyArray<AnimBody>(new AnimBody[2]
				{
					AnimBody.Male,
					AnimBody.Female
				}), folder)) ?? throw new InvalidOperationException(s.Error);
				return new
				{
					ok = true,
					files = files
				};
			}
			LocomotionPackageResult locomotionPackageResult;
			if (text5 == "style")
			{
				string text6 = Str(c, "id");
				LocomotionGraph graph = ((text6 != null) ? (s.Animations.GetStyle(text6) ?? throw new KeyNotFoundException("No style " + text6)).Graph : w.Style.Graph);
				if (Str(c, "id") == null && w.EditingStyle)
				{
					w.SaveStyle();
				}
				locomotionPackageResult = await s.ExportLocomotionAsync(graph, folder);
			}
			else
			{
				List<AnimAsset> list = new List<AnimAsset>();
				string[] array = new string[2] { "ids", "names" };
				foreach (string propertyName in array)
				{
					if (!c.TryGetProperty(propertyName, out var value12) || value12.ValueKind != JsonValueKind.Array)
					{
						continue;
					}
					foreach (JsonElement item4 in value12.EnumerateArray())
					{
						list.Add(s.Animations.Find(item4.GetString() ?? "") ?? throw new KeyNotFoundException("No animation " + item4.GetString() + " in the library."));
					}
				}
				if (list.Count == 0 && !w.EditingStyle)
				{
					if (w.AnimationDirty || w.Animation.Id.Length == 0)
					{
						w.SaveAnimation();
					}
					AnimAsset animAsset4 = s.Animations.Get(w.Animation.Id);
					if ((object)animAsset4 != null)
					{
						list.Add(animAsset4);
					}
				}
				string text7 = Str(c, "id") ?? "my_clips";
				locomotionPackageResult = await s.ExportClipPackageAsync(text7, Str(c, "name") ?? text7, list, folder);
			}
			if ((object)locomotionPackageResult == null)
			{
				throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Export failed.");
			}
			return new
			{
				ok = true,
				resource = locomotionPackageResult.ResourceName,
				directory = locomotionPackageResult.ResourceDirectory,
				revision = locomotionPackageResult.Revision,
				zip = locomotionPackageResult.ZipPath,
				archive_sha256 = locomotionPackageResult.ArchiveSha256,
				clips = locomotionPackageResult.Clips,
				variants = locomotionPackageResult.Variants,
				hint = "Copy the resource folder into the server's resources and ensure it; a gameplay resource depends on it, calls Open77.locomotion.set(playerId, '<style id>') then playClip(playerId, '<clip id>'). Clients restart the game once to read the new archive."
			};
		}
		case "api.anim.rename":
		{
			string text3 = Str(c, "id") ?? throw new ArgumentException("id is required.");
			AnimAsset animAsset3 = s.Animations.Rename(text3, Str(c, "name") ?? throw new ArgumentException("name is required.")) ?? throw new KeyNotFoundException("No animation " + text3);
			return new
			{
				ok = true,
				id = animAsset3.Id,
				name = animAsset3.Name
			};
		}
		case "api.anim.duplicate":
		{
			AnimAsset animAsset2 = s.Animations.Duplicate(Str(c, "id") ?? w.Animation.Id) ?? throw new KeyNotFoundException("No such animation.");
			return new
			{
				ok = true,
				id = animAsset2.Id,
				name = animAsset2.Name
			};
		}
		case "api.anim.delete":
		{
			string id = Str(c, "id") ?? throw new ArgumentException("id is required.");
			return new
			{
				ok = ((Str(c, "kind") == "style") ? s.Animations.DeleteStyle(id) : s.Animations.Delete(id))
			};
		}
		default:
			throw new ArgumentException("Unknown command " + op);
		}
		object Describe(LocomotionStyle locomotionStyle5)
		{
			return new
			{
				id = locomotionStyle5.Id,
				style_id = locomotionStyle5.Graph.Id,
				name = locomotionStyle5.Name,
				kind = (locomotionStyle5.IsClipPackage ? "clips" : "style"),
				resource = locomotionStyle5.ResourceName,
				clips = locomotionStyle5.Graph.Clips.Select((LocomotionClip x) => new
				{
					id = x.Id,
					animation = x.Animation,
					name = x.Name
				}).ToArray(),
				folder = locomotionStyle5.Open77.ExportFolder,
				auto_export = locomotionStyle5.Open77.AutoExport,
				write_example = locomotionStyle5.Open77.WriteExample,
				last_export = locomotionStyle5.Open77.LastExport,
				up_to_date = (locomotionStyle5.Open77.LastExport.HasValue && locomotionStyle5.Open77.LastStamp == locomotionStyle5.Stamp(s.Animations.Get))
			};
		}
		LocomotionStyle Package()
		{
			string text13 = Str(c, "package");
			return ((text13 != null) ? s.Animations.GetStyle(text13) : ((w.EditingStyle && w.Style.Id.Length > 0) ? s.Animations.GetStyle(w.Style.Id) : null)) ?? throw new KeyNotFoundException("package (id or name of a package of the library) is required.");
		}
		Vector3 V(string key, Vector3 fallback)
		{
			if (!c.TryGetProperty(key, out var value21) || value21.ValueKind != JsonValueKind.Array)
			{
				return fallback;
			}
			return new Vector3(value21[0].GetSingle(), value21[1].GetSingle(), value21[2].GetSingle());
		}
	}

	private static void SetAnimView(AnimViewport v, JsonElement c)
	{
		if (c.TryGetProperty("yaw", out var value) || c.TryGetProperty("pitch", out value) || c.TryGetProperty("distance", out value))
		{
			(float, float, float) view = v.View;
			v.SetView(Float(c, "yaw", view.Item1), Float(c, "pitch", view.Item2), Float(c, "distance", view.Item3));
		}
		if (c.TryGetProperty("frame", out var value2) && value2.GetBoolean())
		{
			v.Frame3D();
		}
		if (c.TryGetProperty("grid", out var value3))
		{
			v.ShowGrid = value3.GetBoolean();
		}
		if (c.TryGetProperty("skeleton", out var value4))
		{
			v.ShowSkeleton = value4.GetBoolean();
		}
		if (c.TryGetProperty("character", out var value5))
		{
			v.ShowCharacter = value5.GetBoolean();
		}
		if (c.TryGetProperty("source", out var value6))
		{
			v.ShowSource = value6.GetBoolean();
		}
		if (c.TryGetProperty("follow", out var value7))
		{
			v.Follow = value7.GetBoolean();
		}
		if (c.TryGetProperty("root_motion", out var value8))
		{
			v.RootMotion = value8.GetBoolean();
		}
		if (c.TryGetProperty("background", out var value9) && value9.ValueKind == JsonValueKind.Array)
		{
			v.Background = new Vector3(value9[0].GetSingle(), value9[1].GetSingle(), value9[2].GetSingle());
		}
	}

	private static async Task WaitBuilt(AnimWorkspace w, int timeoutMs)
	{
		long until = Environment.TickCount64 + timeoutMs;
		await Task.Delay(120);
		while (Environment.TickCount64 < until)
		{
			if (!w.Building)
			{
				AnimViewport scene3D = w.Scene3D;
				if (scene3D == null)
				{
					break;
				}
				string modelStatus = scene3D.ModelStatus;
				if (modelStatus == null || modelStatus.Length <= 0 || scene3D.Failed || !(scene3D.ModelStatus == Loc.T("Loading the character…")))
				{
					break;
				}
			}
			await Task.Delay(100);
		}
	}

	private static async Task WaitStyle(AnimWorkspace w, int timeoutMs)
	{
		long until = Environment.TickCount64 + timeoutMs;
		await Task.Delay(120);
		while (Environment.TickCount64 < until && w.BuildingStyle)
		{
			await Task.Delay(100);
		}
	}

	private static void Merge(JsonObject into, JsonElement set)
	{
		if (set.ValueKind != JsonValueKind.Object)
		{
			throw new ArgumentException("set must be an object.");
		}
		foreach (JsonProperty p in set.EnumerateObject())
		{
			string name = p.Name;
			if ((!(name == "action") && !(name == "path")) || 1 == 0)
			{
				string propertyName = into.Select((KeyValuePair<string, JsonNode> kv) => kv.Key).FirstOrDefault((string k) => Norm(k) == Norm(p.Name)) ?? p.Name;
				if (p.Value.ValueKind == JsonValueKind.Object && into[propertyName] is JsonObject jsonObject)
				{
					Merge(jsonObject, p.Value);
				}
				else
				{
					into[propertyName] = JsonNode.Parse(p.Value.GetRawText());
				}
			}
		}
		static string Norm(string k)
		{
			return k.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();
		}
	}

	private static object AnimState(AnimWorkspace w)
	{
		AnimViewport scene3D = w.Scene3D;
		RigAnimation built = w.Built;
		object scene = ((scene3D == null) ? null : new
		{
			time = Math.Round(w.Time, 3),
			playing = w.Playing,
			body = w.Body.ToString().ToLowerInvariant(),
			fps = Math.Round(scene3D.Fps),
			worst_frame_ms = Math.Round(scene3D.WorstFrameMs, 1),
			gc0 = scene3D.Collections.Gen0,
			gc2 = scene3D.Collections.Gen2,
			failed = scene3D.Failed,
			model = scene3D.ModelStatus,
			view = new
			{
				yaw = scene3D.View.Yaw,
				pitch = scene3D.View.Pitch,
				distance = scene3D.View.Distance
			}
		});
		if (w.EditingStyle)
		{
			LocomotionStyle style = w.Style;
			LocomotionSnapshot snapshot = w.Snapshot;
			return new
			{
				ok = true,
				open = w.IsOpen,
				kind = "style",
				id = style.Id,
				style_id = style.Graph.Id,
				name = style.Name,
				dirty = w.StyleDirty,
				errors = style.Graph.Validate(),
				states = style.Graph.States.Select((LocomotionState x) => new
				{
					id = x.Id,
					name = x.Name,
					motion = x.Motion.Type,
					clip = x.Motion.Clip,
					points = x.Motion.Points.Length
				}).ToArray(),
				transitions = style.Graph.Transitions.Select((LocomotionTransition t) => new
				{
					id = t.Id,
					from = t.From,
					to = t.To,
					conditions = t.Conditions.Select((LocomotionCondition k) => $"{k.Parameter} {k.Operator} {k.Value}").ToArray()
				}).ToArray(),
				clips = style.Graph.Clips.Select((LocomotionClip cl) => new
				{
					id = cl.Id,
					animation = cl.Animation,
					error = w.StyleClipErrors.GetValueOrDefault(cl.Id)
				}).ToArray(),
				building = w.BuildingStyle,
				preview = (((object)snapshot == null) ? null : new
				{
					state = snapshot.State,
					phase = Math.Round(snapshot.Phase, 3),
					transition = snapshot.Transition,
					samples = snapshot.Samples.Select((LocomotionSample x) => new
					{
						clip = x.Clip,
						weight = Math.Round(x.Weight, 3)
					}).ToArray(),
					native_weight = Math.Round(snapshot.NativeWeight, 3),
					parameters = snapshot.Parameters
				}),
				scene = scene
			};
		}
		AnimAsset animation = w.Animation;
		return new
		{
			ok = true,
			open = w.IsOpen,
			kind = "animation",
			id = animation.Id,
			name = animation.Name,
			clip_id = animation.ClipId,
			dirty = w.AnimationDirty,
			source = animation.Kind.ToString().ToLowerInvariant(),
			settings = JsonNode.Parse(JsonSerializer.Serialize(animation.Settings, AnimAsset.Json)),
			keys = animation.Keys.Length,
			selected_joint = w.SelectedJoint,
			building = w.Building,
			error = ((w.BuildError.Length > 0) ? w.BuildError : null),
			built = ((built == null) ? null : new
			{
				frames = built.Frames,
				fps = built.Fps,
				seconds = Math.Round(built.Duration, 3),
				rig = built.Rig.Id,
				hip_scale = Math.Round(built.HipScale, 4),
				ground_offset = Math.Round(built.GroundOffset, 4),
				loop_seam = (animation.Settings.Loop ? new
				{
					degrees = Math.Round(built.LoopSeam().Degrees, 2),
					metres = Math.Round(built.LoopSeam().Metres, 4)
				} : null),
				notes = built.Notes
			}),
			source_clips = w.Source?.Clips.Select((SourceClip cl) => cl.Name).ToArray(),
			scene = scene
		};
	}

	private async Task<object> ExecuteApi(string op, JsonElement c, ViewportController v)
	{
		StudioSession s = v.Session;
		if (op == "api.puppet.preview")
		{
			return ExecutePuppet(c, s);
		}
		if (op.StartsWith("api.population.", StringComparison.Ordinal))
		{
			return ExecutePopulation(op, c, s);
		}
		if (op.StartsWith("api.nif.", StringComparison.Ordinal) || op == "api.node_ref")
		{
			return ExecuteNif(op, c, s);
		}
		switch (op)
		{
		case "api.status":
			return Status(s, v);
		case "api.camera":
		{
			(Vector3, float, float) tuple4 = (s.Camera.Eye, s.Camera.Yaw, s.Camera.Pitch);
			ApplyCamera(s, c);
			if (Vector3.Distance(tuple4.Item1, s.Camera.Eye) > 0.5f || MathF.Abs(tuple4.Item2 - s.Camera.Yaw) > 0.03f || MathF.Abs(tuple4.Item3 - s.Camera.Pitch) > 0.03f)
			{
				v.Ai.CameraMoved();
			}
			if (c.TryGetProperty("wait", out var value12) && value12.GetBoolean())
			{
				await WaitIdle(v, Int(c, "timeout_ms", 20000));
			}
			return new
			{
				ok = true,
				camera = CameraInfo(s)
			};
		}
		case "api.wait":
			return new
			{
				ok = true,
				idle = await WaitIdle(v, Int(c, "timeout_ms", 20000)),
				streaming = Streaming(s, v)
			};
		case "api.screenshot":
			return await Screenshot(s, v, c);
		case "api.pick":
		{
			(string, Vector3)? tuple2 = PickPixel(s, v, new Vector2(Float(c, "x"), Float(c, "y")), new Vector2(Float(c, "image_width", v.ViewportPixels.X), Float(c, "image_height", v.ViewportPixels.Y)));
			if (tuple2.HasValue)
			{
				(string, Vector3) valueOrDefault5 = tuple2.GetValueOrDefault();
				if (Show(c))
				{
					AiPresence ai = v.Ai;
					Vector3 item = valueOrDefault5.Item2;
					string text21 = s.Document.TryGetObject(valueOrDefault5.Item1)?.Name;
					ai.Reticle(item, (text21 != null && text21.Length > 0) ? text21 : "here");
				}
			}
			_003C_003Ef__AnonymousType64<bool, bool, string, float[], object> result;
			if (tuple2.HasValue)
			{
				(string, Vector3) valueOrDefault6 = tuple2.GetValueOrDefault();
				string item2 = valueOrDefault6.Item1;
				float[] point = A(valueOrDefault6.Item2);
				ScenePlacement scenePlacement = s.Document.TryGetObject(valueOrDefault6.Item1);
				result = new
				{
					ok = true,
					hit = true,
					id = item2,
					point = point,
					@object = (((object)scenePlacement != null) ? Info(s, scenePlacement, detail: false) : null)
				};
			}
			else
			{
				result = new
				{
					ok = true,
					hit = false,
					id = (string)null,
					point = (float[])null,
					@object = (object)null
				};
			}
			return result;
		}
		case "api.raycast":
			return Raycast(s, v, c);
		case "api.ground":
			return Ground(s, v, c);
		case "api.measure":
			return Measure(s, v, c);
		case "api.measure.space":
			return MeasureSpace(s, v, c);
		case "api.annotate":
			return Annotate(s, v, c);
		case "api.control":
			return Control(v, c);
		case "api.text.create":
		{
			Vector3 position = (c.TryGetProperty("position", out var value30) ? V3(value30) : Coordinates.ViewToGame(s.Camera.Eye + s.Camera.Forward * 6f));
			PlacementTransform origin = new PlacementTransform(position, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, OptFloat(c, "yaw").GetValueOrDefault() * (float)Math.PI / 180f), Vector3.One);
			IReadOnlyList<string> ids3 = (await s.CreateTextAsync(new LetterTextOptions(c.GetProperty("text").GetString())
			{
				Height = (OptFloat(c, "height") ?? 1f),
				Spacing = (OptFloat(c, "spacing") ?? 0.1f),
				LineSpacing = (OptFloat(c, "line_spacing") ?? 1.4f),
				Alignment = Enum.Parse<LetterTextAlignment>(Str(c, "alignment") ?? "Left", ignoreCase: true),
				Appearance = (Str(c, "appearance") ?? "default")
			}, origin)) ?? throw new InvalidOperationException(s.Error);
			return new
			{
				ok = true,
				ids = ids3
			};
		}
		case "api.say":
			return Say(c);
		case "api.query":
		{
			StudioSession.RegionQuery q = Region(s, c);
			int limit = Math.Clamp(Int(c, "limit", 100), 1, 2000);
			var (total, list3) = s.QueryRegion(q, limit);
			if (Show(c))
			{
				ShowRegion(v, q, list3, AiPresence.Cyan);
			}
			return new
			{
				ok = true,
				total = total,
				returned = list3.Count,
				objects = list3.Select((ScenePlacement o) => Info(s, o, detail: false)).ToArray()
			};
		}
		case "api.object":
		{
			IEnumerable<string> first = Ids(c, "ids");
			IEnumerable<string> second;
			if (!c.TryGetProperty("id", out var value8))
			{
				IEnumerable<string> enumerable = Array.Empty<string>();
				second = enumerable;
			}
			else
			{
				IEnumerable<string> enumerable = new _003C_003Ez__ReadOnlySingleElementList<string>(value8.GetString());
				second = enumerable;
			}
			string[] source2 = first.Concat(second).ToArray();
			return new
			{
				ok = true,
				objects = source2.Select((string id5) =>
				{
					ScenePlacement scenePlacement3 = s.Document.TryGetObject(id5);
					return ((object)scenePlacement3 == null) ? new
					{
						id = id5,
						missing = true
					} : Info(s, scenePlacement3, detail: true);
				}).ToArray()
			};
		}
		case "api.select":
		{
			string[] source = Ids(c, "ids").ToArray();
			s.SelectMany(source.Where((string id5) => (object)s.Document.TryGetObject(id5) != null));
			if (c.TryGetProperty("frame", out var value6) && value6.GetBoolean())
			{
				s.FrameSelection();
			}
			return new
			{
				ok = true,
				selection = s.SelectedIds
			};
		}
		case "api.selection":
			return new
			{
				ok = true,
				selection = (from o in s.SelectedObjects()
					select Info(s, o, detail: false)).ToArray()
			};
		case "api.restore":
			s.RestoreOriginal(Ids(c, "ids"));
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error,
				selection = s.SelectedIds
			};
		case "api.undo":
		case "api.redo":
		{
			int num5 = Math.Clamp(Int(c, "steps", 1), 1, 100);
			int num6;
			for (num6 = 0; num6 < num5; num6++)
			{
				if (!((op == "api.undo") ? s.Document.CanUndo : s.Document.CanRedo))
				{
					break;
				}
				if (op == "api.undo")
				{
					s.Undo();
				}
				else
				{
					s.Redo();
				}
			}
			return new
			{
				ok = true,
				steps = num6,
				next_undo = s.Document.UndoName,
				can_undo = s.Document.CanUndo,
				can_redo = s.Document.CanRedo
			};
		}
		case "api.assets.search":
			return await SearchAssets(s, c);
		case "api.assets.info":
		{
			IEnumerable<string> first2 = Ids(c, "paths");
			IEnumerable<string> second2;
			if (!c.TryGetProperty("path", out var value13))
			{
				IEnumerable<string> enumerable = Array.Empty<string>();
				second2 = enumerable;
			}
			else
			{
				IEnumerable<string> enumerable = new _003C_003Ez__ReadOnlySingleElementList<string>(value13.GetString());
				second2 = enumerable;
			}
			string[] array4 = first2.Concat(second2).Distinct(StringComparer.OrdinalIgnoreCase).Take(64)
				.ToArray();
			string look = Str(c, "appearance") ?? "";
			List<object> results = new List<object>();
			string[] array5 = array4;
			foreach (string path3 in array5)
			{
				try
				{
					List<object> list2 = results;
					list2.Add(Facts(await s.AssetFactsAsync(path3, look)));
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					results.Add(new
					{
						path = path3,
						error = ex.Message
					});
				}
			}
			return new
			{
				ok = true,
				assets = results
			};
		}
		case "api.assets.preview":
			return await Preview(s, c);
		case "api.assets.folder":
		{
			string[] array = await s.AllAssetPaths();
			string text15 = (Str(c, "folder") ?? "").Trim().TrimEnd('\\').Replace('/', '\\');
			string prefix = ((text15.Length == 0) ? "" : (text15 + "\\"));
			string text16 = Str(c, "extension");
			int num = Math.Clamp(Int(c, "limit", 200), 1, 2000);
			SortedDictionary<string, int> sortedDictionary = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			List<string> list = new List<string>();
			int num2 = 0;
			for (int num3 = ((prefix.Length != 0) ? LowerBound(array, prefix) : 0); num3 < array.Length && array[num3].StartsWith(prefix, StringComparison.OrdinalIgnoreCase); num3++)
			{
				string text17 = array[num3].Substring(prefix.Length);
				int num4 = text17.IndexOf('\\');
				if (num4 >= 0)
				{
					string key = text17.Substring(0, num4);
					sortedDictionary[key] = sortedDictionary.GetValueOrDefault(key) + 1;
				}
				else if (text16 == null || text17.EndsWith(text16, StringComparison.OrdinalIgnoreCase))
				{
					num2++;
					if (list.Count < num)
					{
						list.Add(array[num3]);
					}
				}
			}
			return new
			{
				ok = true,
				folder = text15,
				subfolders = sortedDictionary.Select((KeyValuePair<string, int> f) => new
				{
					name = f.Key,
					path = prefix + f.Key,
					resources = f.Value
				}).ToArray(),
				files = list,
				file_count = num2
			};
		}
		case "api.assets.sounds":
			return new
			{
				ok = true,
				note = "Sound emitters are copied from the ones loaded around the camera; place them with add_elements kind sound and this name.",
				sounds = (from t in s.SoundTemplates()
					select t.Name).ToArray()
			};
		case "api.place":
			return await Place(s, c);
		case "api.elements.add":
			return AddElements(s, c);
		case "api.elements.edit":
		{
			string text19 = c.GetProperty("id").GetString();
			ElementProperties p = (s.Document.TryGetObject(text19) ?? throw new InvalidOperationException("No such object: " + text19)).ElementProperties ?? throw new InvalidOperationException("Not an element (light, effect, sound, decal, door, entity, occluder): " + text19);
			p = ElementFromJson(c.TryGetProperty("properties", out var value7) ? value7 : c, p);
			s.Select(text19);
			bool flag2 = s.UpdateSelectedElement(p);
			if (flag2)
			{
				string text20 = Str(c, "name");
				if (text20 != null)
				{
					s.RenameSelectedElement(text20);
				}
			}
			string error = s.Error;
			string? selectedId = s.SelectedId;
			bool replaced = s.SelectedId != text19;
			ScenePlacement selected = s.Selected;
			return new
			{
				ok = flag2,
				error = error,
				id = selectedId,
				replaced = replaced,
				@object = (((object)selected != null) ? Info(s, selected, detail: true) : null)
			};
		}
		case "api.collisions.add":
			return AddCollisions(s, c);
		case "api.collisions.edit":
			return EditCollision(s, c);
		case "api.collisions.fit":
		{
			string[] ids2 = Ids(c, "ids").ToArray();
			s.SelectMany(ids2);
			int num7 = s.FitCollisionToSelection();
			if (num7 > 0)
			{
				string preset = Str(c, "preset");
				if (preset != null)
				{
					string[] array2 = s.SelectedIds.ToArray();
					foreach (string key2 in array2)
					{
						AuthoredCollision valueOrDefault4 = s.Document.Project.Changes.Collisions.GetValueOrDefault(key2);
						if ((object)valueOrDefault4 != null)
						{
							s.UpdateCollision(valueOrDefault4 with
							{
								Shapes = valueOrDefault4.Shapes.Select((CollisionShape x) => x with
								{
									Preset = preset
								}).ToImmutableArray()
							}, "Collision preset");
						}
					}
				}
			}
			return new
			{
				ok = (num7 > 0),
				created = s.SelectedIds,
				status = s.Status,
				error = s.Error
			};
		}
		case "api.occlusion.mesh":
		{
			string id = c.GetProperty("id").GetString();
			MeshOccluder occluder = new MeshOccluder(Str(c, "type") ?? "Default", Int(c, "autohide", 255));
			string created2 = null;
			return new
			{
				ok = s.ApplyDocument(() =>
				{
					created2 = s.Document.SetOccluder(id, occluder);
				}),
				id = created2,
				replaced = (created2 != id),
				error = s.Error
			};
		}
		case "api.streaming":
		{
			string[] ids = Ids(c, "ids").ToArray();
			float? distance = ((c.TryGetProperty("distance", out var value2) && value2.ValueKind == JsonValueKind.Number) ? new float?(value2.GetSingle()) : ((float?)null));
			int changed = 0;
			bool flag = s.ApplyDocument(() =>
			{
				changed = s.Document.SetStreamingDistance(ids, distance);
			});
			return new
			{
				ok = flag,
				changed = changed,
				distance = (flag ? EditorDocument.ValidStreamingDistance(distance) : ((float?)null)),
				error = s.Error,
				objects = (from o in ids.Select(s.Document.TryGetObject).OfType<ScenePlacement>()
					select Info(s, o, detail: true)).ToArray()
			};
		}
		case "api.occlusion.expand":
			return new
			{
				ok = (s.ExpandInstancedOccluder(c.GetProperty("id").GetString()) > 0),
				created = s.SelectedIds,
				error = s.Error
			};
		case "api.transform":
			return Transform(s, c);
		case "api.delete":
		{
			string[] array3 = Ids(c, "ids").ToArray();
			Bounds3[] boxes = (Show(c) ? BoundsOf(s, array3) : Array.Empty<Bounds3>());
			bool flag3 = s.DeleteBatch(array3);
			if (flag3)
			{
				ShowRemoved(v, boxes);
			}
			return new
			{
				ok = flag3,
				deleted = (flag3 ? array3.Length : 0),
				error = s.Error,
				note = "Collision and occluders placed exactly at deleted meshes go with them; game objects are hidden by the exported mod, project objects are removed."
			};
		}
		case "api.clear_area":
		{
			StudioSession.RegionQuery q2 = Region(s, c) with
			{
				EditableOnly = true
			};
			(int Total, List<ScenePlacement> Items) tuple6 = s.QueryRegion(q2, 20000);
			int item3 = tuple6.Total;
			List<ScenePlacement> item4 = tuple6.Items;
			bool flag4 = c.TryGetProperty("dry_run", out var value31) && value31.GetBoolean();
			if (Show(c))
			{
				ShowRegion(v, q2, flag4 ? item4 : new List<ScenePlacement>(), flag4 ? AiPresence.Amber : AiPresence.Red);
			}
			if (flag4)
			{
				return new
				{
					ok = true,
					dry_run = true,
					would_delete = item3,
					sample = (from o in item4.Take(40)
						select new
						{
							Id = o.Id,
							Name = o.Name,
							kind = StudioSession.KindOf(o),
							asset = (o.Mesh?.Path ?? o.ElementProperties?.Resource)
						}).ToArray()
				};
			}
			Bounds3[] boxes2 = (Show(c) ? BoundsOf(s, item4.Select((ScenePlacement o) => o.Id)) : Array.Empty<Bounds3>());
			bool flag5 = s.DeleteBatch(item4.Select((ScenePlacement o) => o.Id));
			if (flag5)
			{
				ShowRemoved(v, boxes2);
			}
			return new
			{
				ok = flag5,
				deleted = (flag5 ? item3 : 0),
				error = s.Error
			};
		}
		case "api.duplicate":
		{
			IReadOnlyList<string> readOnlyList2 = s.DuplicateBatch(Ids(c, "ids")) ?? throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Nothing to duplicate.");
			Vector3? centre = OptV3(c, "offset");
			if (centre.HasValue)
			{
				Vector3 offset = centre.GetValueOrDefault();
				if (offset != Vector3.Zero)
				{
					s.TransformBatch(readOnlyList2.Select(s.Document.TryGetObject).OfType<ScenePlacement>().ToDictionary((ScenePlacement o) => o.Id, (ScenePlacement o) => o.Transform with
					{
						Position = o.Transform.Position + offset
					}));
				}
			}
			s.SelectMany(readOnlyList2);
			return new
			{
				ok = true,
				created = readOnlyList2,
				error = s.Error
			};
		}
		case "api.prefab.capture":
			var (prefab2, skipped2) = s.CapturePrefab(Ids(c, "ids"), Str(c, "name") ?? "Prefab", OptV3(c, "pivot"));
			return new
			{
				ok = true,
				prefab = prefab2,
				skipped = skipped2
			};
		case "api.prefab.place":
		{
			StudioSession.Prefab prefab = c.GetProperty("prefab").Deserialize<StudioSession.Prefab>(Options) ?? throw new InvalidDataException("Empty prefab.");
			PlacementTransform placementTransform = new PlacementTransform(V3(c.GetProperty("position")), Rotation(c) ?? Quaternion.Identity, Vector3.One);
			if (c.TryGetProperty("ground", out var value5) && value5.GetBoolean())
			{
				(float, string)? tuple = s.GroundBelow(placementTransform.Position, 2f, 60f);
				if (tuple.HasValue)
				{
					(float, string) valueOrDefault3 = tuple.GetValueOrDefault();
					PlacementTransform placementTransform2 = placementTransform;
					Vector3 vector2 = placementTransform.Position;
					vector2.Z = valueOrDefault3.Item1;
					placementTransform2.Position = vector2;
					placementTransform = placementTransform2;
				}
			}
			IReadOnlyList<string> created = s.PlacePrefab(prefab, placementTransform) ?? throw new InvalidOperationException(s.Error);
			return new
			{
				ok = true,
				created = created,
				position = A(placementTransform.Position)
			};
		}
		case "api.roads.types":
		{
			if (s_roadTypes == null)
			{
				s_roadTypes = await Task.Run(() => RoadCatalog.Build(s.Index ?? throw new InvalidOperationException("Open the game first.")));
			}
			string[] terms = (Str(c, "query") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
			bool exportable = !c.TryGetProperty("include_preview_only", out var value29) || !value29.GetBoolean();
			var types = (from t in (from t in s_roadTypes
					where (!exportable || t.Textured) && terms.All((string term) => t.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || t.Detail.Contains(term, StringComparison.OrdinalIgnoreCase))
					orderby t.Rank
					select t).Take(Math.Clamp(Int(c, "limit", 40), 1, 400))
				select new
				{
					path = t.Resource.Path,
					name = t.Name,
					family = t.Family,
					detail = t.Detail,
					exportable = t.Textured
				}).ToArray();
			return new
			{
				ok = true,
				types = types
			};
		}
		case "api.roads.list":
			return new
			{
				ok = true,
				roads = Roads(s)
			};
		case "api.roads.create":
		{
			string text22 = c.GetProperty("type").GetString();
			ArchiveResource archiveResource = s.Index?.Find(FNV1A64HashAlgorithm.HashString(text22)) ?? throw new FileNotFoundException("Unknown road type " + text22 + " (use road_types).");
			s.RoadTemplate = new MeshReference(archiveResource.Hash, archiveResource.Path);
			JsonElement value9 = c.GetProperty("points");
			Vector3[] points = value9.EnumerateArray().Select(V3).ToArray();
			string id2 = s.CreateRoad(points, Str(c, "name"), RoadGroundOption(c), !c.TryGetProperty("terrain", out value9)) ?? throw new InvalidOperationException(s.Error);
			if (c.TryGetProperty("overpass", out var value10) && value10.GetBoolean())
			{
				s.EditRoad(id2, (RoadDefinition r) => r with
				{
					Overpass = true
				}, "Make the road an overpass");
			}
			float bank = Float(c, "banking", 0f);
			if (bank != 0f)
			{
				s.EditRoad(id2, (RoadDefinition r) => r with
				{
					Banking = Math.Clamp(bank, -45f, 45f)
				}, "Bank road");
			}
			if (c.TryGetProperty("snap_to_ground", out var value11) && value11.GetBoolean())
			{
				s.SelectRoad(id2);
				s.SnapRoadToGround();
			}
			return new
			{
				ok = (s.Error.Length == 0),
				id = id2,
				error = s.Error,
				roads = (from r in Roads(s)
					where r.id == id2
					select r).ToArray()
			};
		}
		case "api.roads.edit":
		{
			JsonElement value9 = c.GetProperty("id");
			string id4 = value9.GetString();
			if (c.TryGetProperty("points", out var value26))
			{
				ImmutableArray<Vector3> points2 = value26.EnumerateArray().Select(V3).ToImmutableArray();
				s.EditRoad(id4, (RoadDefinition r) => r with
				{
					Points = points2
				}, "Edit road points");
			}
			if (c.TryGetProperty("banking", out var bk))
			{
				s.EditRoad(id4, (RoadDefinition r) => r with
				{
					Banking = Math.Clamp(bk.GetSingle(), -45f, 45f)
				}, "Bank road");
			}
			string name2 = Str(c, "name");
			if (name2 != null)
			{
				s.EditRoad(id4, (RoadDefinition r) => r with
				{
					Name = name2
				}, "Rename road");
			}
			string text30 = Str(c, "type");
			if (text30 != null)
			{
				ArchiveResource resource = s.Index?.Find(FNV1A64HashAlgorithm.HashString(text30)) ?? throw new FileNotFoundException("Unknown road type " + text30);
				s.EditRoad(id4, (RoadDefinition r) => r with
				{
					Template = new MeshReference(resource.Hash, resource.Path)
				}, "Change road type");
			}
			if (c.TryGetProperty("terrain", out value9))
			{
				RoadGround ground = RoadGroundOption(c);
				s.EditRoad(id4, (RoadDefinition r) => r with
				{
					Ground = ground
				}, ((object)ground == null) ? "Leave the terrain under the road" : "Shape the terrain under the road");
			}
			if (c.TryGetProperty("overpass", out var value27))
			{
				bool value28 = value27.GetBoolean();
				s.EditRoad(id4, (RoadDefinition r) => r with
				{
					Overpass = value28
				}, value28 ? "Make the road an overpass" : "Let the road meet others at junctions");
			}
			switch (Str(c, "action"))
			{
			case "reverse":
				s.SelectRoad(id4);
				s.ReverseRoad();
				break;
			case "snap_to_ground":
				s.SelectRoad(id4);
				s.SnapRoadToGround();
				break;
			case "smooth_profile":
				s.SelectRoad(id4);
				s.SmoothRoadProfile();
				break;
			case "even_grade":
				s.SelectRoad(id4);
				s.EvenRoadGrade();
				break;
			case "rebuild_game_roads":
				s.SelectRoad(id4);
				await _window.RebuildGameRoadsAtJunctions();
				break;
			case "delete":
				s.SelectRoad(id4);
				s.DeleteSelectedRoad();
				break;
			default:
				throw new ArgumentException("Unknown road action (reverse, snap_to_ground, smooth_profile, even_grade, rebuild_game_roads, delete).");
			case null:
				break;
			}
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error,
				roads = (from r in Roads(s)
					where r.id == id4
					select r).ToArray()
			};
		}
		case "api.roads.rebuild":
			s.Select(c.GetProperty("id").GetString());
			s.RebuildSelectedAsRoad();
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error,
				road = s.SelectedRoadId,
				roads = (from r in Roads(s)
					where r.id == s.SelectedRoadId
					select r).ToArray()
			};
		case "api.elevators.types":
		{
			string text23 = Str(c, "type");
			if (text23 != null)
			{
				ElevatorType type2 = ElevatorTypes.Find(text23) ?? throw new ArgumentException("Unknown elevator type " + text23 + " (use elevator_types).");
				StudioSession.AssetFacts assetFacts = await s.AssetFactsAsync(type2.Template);
				return new
				{
					ok = true,
					type = type2.Key,
					@default = ((type2.DefaultAppearance.Length > 0) ? type2.DefaultAppearance : assetFacts.DefaultAppearance),
					appearances = assetFacts.Appearances.Select((string a) => new
					{
						appearance = a,
						label = ElevatorTypes.AppearanceLabel(a)
					}).ToArray()
				};
			}
			return new
			{
				ok = true,
				min_floor_gap = 2.5f,
				max_floors = 40,
				types = ElevatorTypes.Offered.Select((ElevatorType t) => new
				{
					key = t.Key,
					name = t.Name,
					description = t.Description,
					landing_doors = t.HasLandingDoor,
					enclosed = t.Enclosed,
					footprint = new float[2]
					{
						R(t.Max.X - t.Min.X),
						R(t.Max.Y - t.Min.Y)
					},
					door_width = t.DoorWidth,
					default_appearance = t.DefaultAppearance
				}).ToArray()
			};
		}
		case "api.elevators.list":
			return new
			{
				ok = true,
				elevators = Elevators(s)
			};
		case "api.elevators.create":
		{
			ElevatorType type = ElevatorTypes.Find(Str(c, "type") ?? "common") ?? throw new ArgumentException("Unknown elevator type (use elevator_types).");
			Vector3 vector = V3(c.GetProperty("position"));
			if (c.TryGetProperty("ground", out var value3) && value3.GetBoolean())
			{
				(float, string)? tuple = s.GroundBelow(vector, 2f, 60f);
				if (tuple.HasValue)
				{
					(float, string) valueOrDefault2 = tuple.GetValueOrDefault();
					Vector3 vector2 = vector;
					vector2.Z = valueOrDefault2.Item1;
					vector = vector2;
				}
			}
			string text18 = s.CreateElevator(vector, type, Str(c, "appearance") ?? "", c.TryGetProperty("yaw", out var value4) ? new float?(value4.GetSingle()) : ((float?)null), ElevatorFloors(c), Str(c, "name")) ?? throw new InvalidOperationException(s.Error);
			EditElevatorSettings(s, c);
			return new
			{
				ok = (s.Error.Length == 0),
				id = text18,
				error = s.Error,
				elevators = Elevators(s, text18)
			};
		}
		case "api.elevators.edit":
		{
			string text31 = c.GetProperty("id").GetString();
			if (!s.Elevators.ContainsKey(text31))
			{
				throw new ArgumentException("Unknown elevator " + text31 + " (use list_elevators).");
			}
			s.SelectElevator(text31);
			IReadOnlyList<ElevatorFloor> readOnlyList3 = ElevatorFloors(c);
			if (readOnlyList3 != null)
			{
				s.ReplaceElevatorFloors(readOnlyList3);
			}
			if (c.TryGetProperty("add_floors_at", out var value32))
			{
				foreach (JsonElement item5 in value32.EnumerateArray())
				{
					s.AddElevatorFloorAt(item5.GetSingle());
				}
			}
			if (c.TryGetProperty("floor", out var value33))
			{
				s.SetElevatorFloor(Int(value33, "index", -1), value33.TryGetProperty("height", out var value34) ? new float?(value34.GetSingle()) : ((float?)null), Str(value33, "name"), value33.TryGetProperty("door", out var value35) ? new bool?(value35.GetBoolean()) : ((bool?)null));
			}
			if (c.TryGetProperty("remove_floor", out var value36))
			{
				s.RemoveElevatorFloor(value36.GetInt32());
			}
			EditElevatorSettings(s, c);
			switch (Str(c, "action"))
			{
			case "snap_to_ground":
				s.SnapElevatorToGround();
				break;
			case "duplicate":
			{
				string text32 = s.DuplicateSelectedElevator();
				return new
				{
					ok = (text32 != null),
					id = text32,
					error = s.Error,
					elevators = Elevators(s, text32)
				};
			}
			case "delete":
				s.DeleteSelectedElevator();
				return new
				{
					ok = (s.Error.Length == 0),
					error = s.Error,
					deleted = text31
				};
			default:
				throw new ArgumentException("Unknown elevator action (snap_to_ground, duplicate, delete).");
			case null:
				break;
			}
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error,
				status = s.Status,
				elevators = Elevators(s, text31)
			};
		}
		case "api.collisions.game":
		{
			string id3 = c.GetProperty("id").GetString();
			switch (c.GetProperty("action").GetString())
			{
			case "disable_shape":
				s.SetCollisionShapeEnabled(id3, Int(c, "shape", 0), enabled: false);
				break;
			case "enable_shape":
				s.SetCollisionShapeEnabled(id3, Int(c, "shape", 0), enabled: true);
				break;
			case "make_editable":
			{
				string text25 = s.MakeCollisionEditable(id3);
				return new
				{
					ok = (text25 != null),
					id = text25,
					error = s.Error
				};
			}
			default:
				throw new ArgumentException("Unknown action (disable_shape, enable_shape, make_editable).");
			}
			bool ok = s.Error.Length == 0;
			string error2 = s.Error;
			ScenePlacement scenePlacement2 = s.Document.TryGetObject(id3);
			return new
			{
				ok = ok,
				error = error2,
				@object = (((object)scenePlacement2 != null) ? Info(s, scenePlacement2, detail: true) : null)
			};
		}
		case "api.view":
		{
			string text27 = Str(c, "layer");
			if (text27 != null)
			{
				MainWindow window = _window;
				string value14;
				if (text27.Equals("interiors", StringComparison.OrdinalIgnoreCase))
				{
					value14 = "Interior";
				}
				else
				{
					value14 = (text27.Equals("zones", StringComparison.OrdinalIgnoreCase) ? "Zone" : text27);
				}
				window.SetLayer(Enum.Parse<StudioSession.EditLayer>(value14, ignoreCase: true));
			}
			if (c.TryGetProperty("zones", out var value15))
			{
				s.ShowZones = value15.GetBoolean();
			}
			if (c.TryGetProperty("game_zones", out var value16) && value16.ValueKind == JsonValueKind.Array)
			{
				HashSet<string> hashSet = (from x in value16.EnumerateArray()
					select (x.GetString() ?? "").ToLowerInvariant()).ToHashSet();
				s.ShowGameRuleZones = hashSet.Contains("rules");
				s.ShowGameSecurityZones = hashSet.Contains("security");
				s.ShowGameOtherZones = hashSet.Contains("other");
			}
			float? num10 = OptFloat(c, "zone_range");
			if (num10.HasValue)
			{
				float valueOrDefault7 = num10.GetValueOrDefault();
				s.ZoneRange = Math.Clamp(valueOrDefault7, 20f, 2000f);
			}
			if (c.TryGetProperty("collision_range", out var value17))
			{
				_window.SetCollisionRange(value17.GetSingle());
			}
			if (c.TryGetProperty("show_collision", out var value18))
			{
				s.ShowCollision = value18.GetBoolean();
			}
			if (c.TryGetProperty("show_occluders", out var value19))
			{
				s.ShowOccluders = value19.GetBoolean();
			}
			string text28 = Str(c, "shading");
			if (text28 != null)
			{
				v.Renderer.Shading = Enum.Parse<SceneShading>(text28, ignoreCase: true);
			}
			if (c.TryGetProperty("night", out var value20))
			{
				v.Renderer.NightPreview = value20.GetBoolean();
			}
			if (c.TryGetProperty("game_faces", out var value21))
			{
				v.Renderer.GameFaces = value21.GetBoolean();
			}
			if (c.TryGetProperty("decals", out var value22))
			{
				v.Renderer.ShowDecals = value22.GetBoolean();
			}
			if (c.TryGetProperty("distant_city", out var value23))
			{
				s.DistantCity = value23.GetBoolean();
			}
			if (c.TryGetProperty("icons", out var value24))
			{
				s.ShowMarkers = value24.GetBoolean();
			}
			if (c.TryGetProperty("variants", out var value25))
			{
				StudioSession studioSession = s;
				VariantSelection variants;
				if (value25.ValueKind == JsonValueKind.Array)
				{
					variants = VariantSelection.Of(all: false, from n in value25.EnumerateArray()
						select n.GetString());
				}
				else
				{
					string text29 = value25.GetString();
					VariantSelection variantSelection;
					switch (text29)
					{
					default:
						if (text29.Length != 0)
						{
							goto case null;
						}
						goto case "default";
					case null:
						if (text29 != null)
						{
							variantSelection = VariantSelection.Of(all: false, new _003C_003Ez__ReadOnlySingleElementList<string>(text29));
							break;
						}
						goto case "default";
					case "all":
						variantSelection = VariantSelection.Of(all: true, Array.Empty<string>());
						break;
					case "default":
						variantSelection = VariantSelection.Default;
						break;
					}
					variants = variantSelection;
				}
				studioSession.SetVariants(variants);
			}
			return new
			{
				ok = true,
				layer = s.Layer.ToString(),
				shading = v.Renderer.Shading.ToString(),
				night = v.Renderer.NightPreview,
				game_faces = v.Renderer.GameFaces,
				decals = v.Renderer.ShowDecals,
				show_collision = s.ShowCollision,
				show_occluders = s.ShowOccluders,
				shadings = Enum.GetNames<SceneShading>(),
				variants = new
				{
					all = s.Variants.All,
					shown = s.Variants.Names.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
					hidden_here = (from n in (from n in s.NearbyVariants()
							where !s.Variants.Shows(n.Name)
							select n).Take(60)
						select new
						{
							name = n.Name,
							objects = n.Objects,
							distance = R(n.Distance)
						}).ToArray()
				}
			};
		}
		case "api.bookmarks":
			return new
			{
				ok = true,
				bookmarks = s.Settings.Bookmarks.Select((CameraBookmark b) => new
				{
					name = b.Name,
					position = A(new Vector3(b.X, b.Y, b.Z)),
					heading = R(b.Yaw * 180f / (float)Math.PI),
					pitch = R((0f - b.Pitch) * 180f / (float)Math.PI)
				}).ToArray()
			};
		case "api.project":
			return new
			{
				ok = true,
				project = Summary(s, Int(c, "limit", 200))
			};
		case "api.project.new":
		{
			s.NewProject();
			string text26 = Str(c, "name");
			if (text26 != null)
			{
				s.Document.Rename(text26);
			}
			return new
			{
				ok = true,
				project = Summary(s, 20)
			};
		}
		case "api.project.open":
			await s.OpenProjectAsync(c.GetProperty("path").GetString());
			if (s.Error.Length > 0)
			{
				throw new InvalidOperationException(s.Error);
			}
			return new
			{
				ok = true,
				project = Summary(s, 50)
			};
		case "api.project.save":
		{
			string path2 = Str(c, "path") ?? s.ProjectPath ?? throw new InvalidOperationException("This project has never been saved: give a path (…\\name.ncwe).");
			string text24 = Str(c, "name");
			if (text24 != null)
			{
				s.Document.Rename(text24);
			}
			s.SaveProject(path2);
			return new
			{
				ok = true,
				path = s.ProjectPath
			};
		}
		case "api.outliner":
			return Outliner(s, c);
		default:
		{
			if (op.StartsWith("api.custom.", StringComparison.Ordinal))
			{
				return await Custom(s, op, c);
			}
			string text = op;
			if (text.StartsWith("api.sounds.", StringComparison.Ordinal))
			{
				return await Sounds(s, text, c);
			}
			string text2 = op;
			if (text2.StartsWith("api.gamesounds.", StringComparison.Ordinal))
			{
				return await GameSoundsApi(s, text2, c);
			}
			string text3 = op;
			if (text3.StartsWith("api.fx.", StringComparison.Ordinal))
			{
				return await FxApi(s, text3, c);
			}
			string text4 = op;
			if (text4.StartsWith("api.vfx.", StringComparison.Ordinal))
			{
				return await VfxApi(s, text4, c);
			}
			string text5 = op;
			if (text5.StartsWith("api.anim.", StringComparison.Ordinal))
			{
				return await AnimApi(s, text5, c);
			}
			string text6 = op;
			if (text6.StartsWith("api.decals.", StringComparison.Ordinal))
			{
				return await Decals(s, text6, c);
			}
			string text7 = op;
			if (text7.StartsWith("api.traffic.", StringComparison.Ordinal))
			{
				return await TrafficOp(s, text7, c);
			}
			string text8 = op;
			if (text8.StartsWith("api.terrain.", StringComparison.Ordinal))
			{
				return await TerrainOp(s, v, text8, c);
			}
			string text9 = op;
			if (text9.StartsWith("api.nav.", StringComparison.Ordinal))
			{
				return await NavigationOp(s, text9, c);
			}
			string text10 = op;
			if (text10.StartsWith("api.materials.", StringComparison.Ordinal))
			{
				return await Materials(s, text10, c);
			}
			string text11 = op;
			if (text11.StartsWith("api.notes.", StringComparison.Ordinal))
			{
				return Notes(s, text11, c);
			}
			string text12 = op;
			if (text12.StartsWith("api.meshedit.", StringComparison.Ordinal))
			{
				return await MeshEdit(s, v, text12, c);
			}
			string text13 = op;
			if (!text13.StartsWith("api.uv.", StringComparison.Ordinal))
			{
				switch (op)
				{
				case "api.project.rename":
					s.Document.Rename(c.GetProperty("name").GetString());
					return new
					{
						ok = true,
						project = Summary(s, 0)
					};
				case "api.project.validate":
				{
					IReadOnlyList<string> readOnlyList = await s.ValidateAsync();
					return new
					{
						ok = true,
						valid = (readOnlyList.Count == 0),
						errors = readOnlyList
					};
				}
				case "api.project.import":
				{
					string path = c.GetProperty("path").GetString();
					ImportReport importReport = (await s.ImportWorldAsync(path, !c.TryGetProperty("select", out var value) || value.GetBoolean())) ?? throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Import failed.");
					string format = importReport.Format;
					string name = importReport.Name;
					int added = importReport.Added;
					var objects = new
					{
						meshes = importReport.Meshes,
						entities = importReport.Entities,
						lights = importReport.Lights,
						decals = importReport.Decals,
						effects = importReport.Effects,
						collisions = importReport.Collisions,
						occluders = importReport.Occluders
					};
					var game_nodes = new
					{
						deleted = importReport.Deleted,
						moved = importReport.Moved,
						left_out = importReport.EditsLeftOut
					};
					var missing_resources = importReport.MissingResources.Select((KeyValuePair<string, int> m) => new
					{
						resource = m.Key,
						objects = m.Value
					}).Take(60).ToArray();
					int leftOut = importReport.LeftOut;
					var skipped = importReport.Skipped.Select((KeyValuePair<string, int> k) => new
					{
						kind = k.Key,
						count = k.Value
					}).ToArray();
					string[] notes = importReport.Notes.ToArray();
					Vector3? centre = importReport.Centre;
					object centre2;
					if (centre.HasValue)
					{
						Vector3 valueOrDefault = centre.GetValueOrDefault();
						centre2 = A(valueOrDefault);
					}
					else
					{
						centre2 = null;
					}
					return new
					{
						ok = true,
						format = format,
						name = name,
						added = added,
						objects = objects,
						game_nodes = game_nodes,
						missing_resources = missing_resources,
						left_out_objects = leftOut,
						skipped = skipped,
						notes = notes,
						centre = (float[])centre2,
						ids = importReport.Created.Take(Int(c, "limit", 200)).ToArray(),
						undo = s.Document.UndoName
					};
				}
				case "api.project.export":
				{
					string look = (Str(c, "format") ?? "archivexl").ToLowerInvariant();
					string text14 = c.GetProperty("path").GetString();
					switch (look)
					{
					case "archivexl":
					{
						ExportResult exportResult = (await s.ExportAsync(text14)) ?? throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Export failed.");
						return new
						{
							ok = true,
							format = look,
							directory = exportResult.Directory,
							manifest = exportResult.ManifestPath,
							install = "Copy the exported archive and bin folders, when present, into the game folder. The Open77 build of ArchiveXL 1.28.0 (v1.28.0-open77.1 or later, https://github.com/Open2077/archive-xl/releases) is required; NIF interactions also require Native Interactions Framework and its dependencies."
						};
					}
					case "open77":
					{
						Open77ResourceReport report2 = (await s.ExportOpen77Async(text14)) ?? throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Open77 export failed.");
						return new
						{
							ok = true,
							format = look,
							report = report2
						};
					}
					case "worldbuilder":
					{
						WorldBuilderReport report = s.ExportWorldBuilder(text14) ?? throw new InvalidOperationException(s.Error);
						return new
						{
							ok = true,
							format = look,
							report = report
						};
					}
					default:
						throw new ArgumentException("format: archivexl, open77 or worldbuilder.");
					}
				}
				default:
					throw new ArgumentException("Unknown command " + op);
				}
			}
			return await Uv(s, v, text13, c);
		}
		}
	}

	private static float R(float v)
	{
		return MathF.Round(v, 3);
	}

	private static float[] A(Vector3 v)
	{
		return new float[3]
		{
			R(v.X),
			R(v.Y),
			R(v.Z)
		};
	}

	private static object Euler(Quaternion q)
	{
		EulerAngles eulerAngles = EulerAngles.FromQuaternion(q);
		return new
		{
			yaw = MathF.Round(eulerAngles.Yaw, 2),
			pitch = MathF.Round(eulerAngles.Pitch, 2),
			roll = MathF.Round(eulerAngles.Roll, 2)
		};
	}

	private object Status(StudioSession s, ViewportController v)
	{
		return new
		{
			ok = true,
			game = s.Index?.GameDirectory,
			indexed = (s.Index != null),
			busy = s.Busy,
			status = s.Status,
			error = s.Error,
			project = new
			{
				id = s.Document.Project.Id,
				name = s.Document.Project.Name,
				path = s.ProjectPath,
				dirty = s.Document.IsDirty,
				undo = s.Document.UndoName,
				can_undo = s.Document.CanUndo,
				can_redo = s.Document.CanRedo
			},
			camera = CameraInfo(s),
			selection = s.SelectedIds.Take(50).ToArray(),
			selection_count = s.SelectedIds.Count,
			layer = s.Layer.ToString(),
			streaming = Streaming(s, v),
			viewport = new
			{
				width = (int)v.ViewportPixels.X,
				height = (int)v.ViewportPixels.Y,
				fps = Math.Round(v.FramesPerSecond, 1)
			},
			control = v.Ai.State()
		};
	}

	private static object CameraInfo(StudioSession s)
	{
		var (v, x, x2, v2) = s.CameraGame();
		return new
		{
			position = A(v),
			heading = MathF.Round(x, 2),
			pitch = MathF.Round(x2, 2),
			forward = A(v2),
			fov = MathF.Round(s.Camera.FieldOfView, 1)
		};
	}

	private static object Streaming(StudioSession s, ViewportController v)
	{
		StreamingMetrics streamMetrics = s.StreamMetrics;
		return new
		{
			idle = IsIdle(s, v),
			resident_sectors = (streamMetrics?.ResidentSectors ?? 0),
			pending_sectors = (streamMetrics?.PendingSectors ?? 0),
			pending_meshes = (streamMetrics?.PendingMeshes ?? 0),
			uploads = v.Renderer.PendingWorldUploads
		};
	}

	private static bool IsIdle(StudioSession s, ViewportController v)
	{
		StreamingMetrics streamMetrics = s.StreamMetrics;
		if ((object)streamMetrics != null && streamMetrics.PendingSectors == 0 && streamMetrics.PendingMeshes == 0 && streamMetrics.ActiveWorkers == 0)
		{
			return v.Renderer.PendingWorldUploads == 0;
		}
		return false;
	}

	private static async Task<bool> WaitIdle(ViewportController v, int timeoutMs)
	{
		Stopwatch timer = Stopwatch.StartNew();
		int quiet = 0;
		await Task.Delay(150);
		while (timer.ElapsedMilliseconds < timeoutMs)
		{
			if (IsIdle(v.Session, v))
			{
				int num = quiet + 1;
				quiet = num;
				if (num >= 3)
				{
					return true;
				}
			}
			else
			{
				quiet = 0;
			}
			await Task.Delay(100);
		}
		return false;
	}

	private object Info(StudioSession s, ScenePlacement o, bool detail)
	{
		Bounds3? bounds = s.GameBounds(o);
		ElementProperties elementProperties = o.ElementProperties;
		string id = o.Id;
		string name = o.Name;
		string kind = StudioSession.KindOf(o);
		string source = (((object)o.Original == null) ? "project" : "game");
		string node = o.Original?.Source.NodeType;
		object obj = o.Mesh?.Path;
		if (obj == null)
		{
			string text = elementProperties?.Resource;
			obj = ((text != null && text.Length > 0) ? text : null) ?? o.Original?.Entity?.Template;
		}
		object obj2 = o.Mesh?.Appearance;
		if (obj2 == null)
		{
			string text2 = elementProperties?.Appearance;
			obj2 = ((text2 != null && text2.Length > 0) ? text2 : null) ?? o.Original?.Entity?.Appearance;
		}
		float[] position = A(o.Transform.Position);
		object rotation = Euler(o.Transform.Rotation);
		float[] scale = A(o.Transform.Scale);
		object bounds2;
		if (bounds.HasValue)
		{
			Bounds3 valueOrDefault = bounds.GetValueOrDefault();
			bounds2 = new
			{
				min = A(valueOrDefault.Min),
				max = A(valueOrDefault.Max),
				size = A(valueOrDefault.Size)
			};
		}
		else
		{
			bounds2 = null;
		}
		bool canEdit = o.CanEdit;
		bool? deleted = (o.Deleted ? new bool?(true) : ((bool?)null));
		string? note = ((!o.CanEdit | detail) ? o.Diagnostic : null);
		float? hide_near;
		if (detail)
		{
			SourcePlacement original = o.Original;
			if ((object)original != null && original.NearHideDistance > 0f)
			{
				hide_near = original.NearHideDistance;
				goto IL_0259;
			}
		}
		hide_near = null;
		goto IL_0259;
		IL_043d:
		object properties;
		object shapes;
		object attached_to;
		object occlusion;
		object streaming;
		object linked;
		ImmutableArray<string>? replaces;
		return new
		{
			id = id,
			name = name,
			kind = kind,
			source = source,
			node = node,
			asset = (string)obj,
			appearance = (string)obj2,
			position = position,
			rotation = rotation,
			scale = scale,
			bounds = (_003C_003Ef__AnonymousType126<float[], float[], float[]>)bounds2,
			editable = canEdit,
			deleted = deleted,
			note = note,
			hide_near = hide_near,
			properties = properties,
			shapes = (object[])shapes,
			attached_to = (string)attached_to,
			occlusion = (MeshOccluder)occlusion,
			streaming = (_003C_003Ef__AnonymousType127<float?, float?>)streaming,
			linked = (_003C_003Ef__AnonymousType128<IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>, IReadOnlyList<string>>)linked,
			replaces = replaces
		};
		IL_033b:
		linked = (detail ? new
		{
			collision = s.Document.CollisionOf(o.Id),
			occluders = s.Document.OccludersOf(o.Id),
			attached_collisions = s.Document.AttachedCollisions(o.Id),
			moves_with = s.Document.LinkedTo(o.Id)
		} : null);
		AuthoredElement? element = o.Element;
		ImmutableArray<string>? immutableArray;
		if ((object)element == null)
		{
			AuthoredPlacement? added = o.Added;
			immutableArray = (((object)added != null) ? new ImmutableArray<string>?(added.Replaces) : o.AuthoredCollision?.Replaces);
		}
		else
		{
			immutableArray = element.Replaces;
		}
		ImmutableArray<string>? immutableArray2 = immutableArray;
		if (immutableArray2.HasValue)
		{
			ImmutableArray<string> valueOrDefault2 = immutableArray2.GetValueOrDefault();
			if (!valueOrDefault2.IsDefaultOrEmpty)
			{
				replaces = valueOrDefault2;
				goto IL_043d;
			}
		}
		replaces = null;
		goto IL_043d;
		IL_0259:
		properties = ((detail && (object)elementProperties != null) ? ElementJson(elementProperties) : null);
		shapes = ((detail && o.IsCollision) ? o.CollisionShapes.Select((CollisionShape x, int i) => ShapeJson(x, i, s.Document.Project.Changes.Modified.GetValueOrDefault(o.Id)?.DisabledShapes)).ToArray() : null);
		attached_to = o.AuthoredCollision?.AttachedTo;
		occlusion = (detail ? o.Occluder : null);
		if (detail)
		{
			AuthoredPlacement added2 = o.Added;
			if ((object)added2 != null)
			{
				float? streamingDistance = added2.StreamingDistance;
				float? automatic;
				if (bounds.HasValue)
				{
					Bounds3 valueOrDefault3 = bounds.GetValueOrDefault();
					automatic = R(WorldResourceWriter.StreamingRange(valueOrDefault3, o.Transform.Position, null));
				}
				else
				{
					automatic = null;
				}
				streaming = new
				{
					distance = streamingDistance,
					automatic = automatic
				};
				goto IL_033b;
			}
		}
		streaming = null;
		goto IL_033b;
	}

	private static object ElementJson(ElementProperties p)
	{
		string kind = p.Kind.ToString().ToLowerInvariant();
		string light_type = ((p.Kind == ElementKind.Light) ? p.LightType.ToString().ToLowerInvariant() : null);
		ElementKind kind2 = p.Kind;
		bool flag = ((kind2 == ElementKind.Light || kind2 == ElementKind.Decal) ? true : false);
		float[] color = ((!flag) ? null : new float[3]
		{
			R(p.Color.X),
			R(p.Color.Y),
			R(p.Color.Z)
		});
		float? temperature = ((p.Kind == ElementKind.Light) ? new float?(p.Temperature) : ((float?)null));
		float? intensity = ((p.Kind == ElementKind.Light) ? new float?(p.Intensity) : ((float?)null));
		ElementKind kind3 = p.Kind;
		bool flag2 = ((kind3 == ElementKind.Light || kind3 == ElementKind.Sound || kind3 == ElementKind.CustomSound) ? true : false);
		float? radius = (flag2 ? new float?(p.Radius) : ((float?)null));
		SoundSettings audio = p.Audio;
		var audio2 = (((object)audio != null) ? new
		{
			sound = audio.Sound,
			volume = audio.Volume,
			min_distance = audio.MinDistance,
			playback = audio.Playback.ToString().ToLowerInvariant(),
			pause = new float[2] { audio.IntervalMin, audio.IntervalMax },
			synced = audio.Synced
		} : null);
		float? inner_angle = ((p.Kind == ElementKind.Light && p.LightType == LightKind.Spot) ? new float?(p.InnerAngle) : ((float?)null));
		float? outer_angle = ((p.Kind == ElementKind.Light && p.LightType == LightKind.Spot) ? new float?(p.OuterAngle) : ((float?)null));
		bool? shadows = ((p.Kind == ElementKind.Light) ? new bool?(p.Shadows) : ((bool?)null));
		string resource = ((p.Resource.Length > 0) ? p.Resource : null);
		string appearance = ((p.Appearance.Length > 0) ? p.Appearance : null);
		NpcSpawnSettings npc = p.Npc;
		WorkspotSettings workspot = p.Workspot;
		CommunitySettings community = p.Community;
		CrowdExclusionSettings crowdExclusion = p.CrowdExclusion;
		ReflectionProbeSettings probe = p.Probe;
		var probe2 = (((object)probe != null) ? new
		{
			edge_scale = new float[3]
			{
				probe.EdgeScale.X,
				probe.EdgeScale.Y,
				probe.EdgeScale.Z
			},
			ambient_mode = probe.AmbientMode,
			neighbor_mode = probe.NeighborMode,
			emissive_scale = probe.EmissiveScale,
			streaming_distance = probe.StreamingDistance,
			priority = probe.Priority,
			all_in_shadow = probe.AllInShadow,
			light_channels = probe.LightChannels,
			volume_channels = probe.VolumeChannels
		} : null);
		float? alpha = ((p.Kind == ElementKind.Decal) ? new float?(p.Alpha) : ((float?)null));
		string occluder_type = ((p.Kind == ElementKind.Occluder) ? p.OccluderType : null);
		int? autohide = ((p.Kind == ElementKind.Occluder) ? new int?(p.AutohideScale) : ((int?)null));
		DoorSettings door = p.Door;
		var door2 = (((object)door != null) ? new
		{
			type = door.DoorType,
			state = door.InitialState,
			opening = door.Opening,
			close_delay = door.CloseDelay,
			auto_close = door.ClosesAutomatically,
			speed = door.OpeningSpeed,
			player_can_toggle_lock = door.PlayerCanToggleLock
		} : null);
		InteriorSettings interior = p.Interior;
		var interior2 = (((object)interior != null) ? new
		{
			sound = interior.Sound,
			preset = interior.Preset,
			room_tone = interior.RoomTone,
			reverb = interior.Reverb,
			isolation = interior.Isolation,
			priority = interior.Priority,
			air = interior.Air,
			fog_density = interior.FogDensity,
			interior = interior.Interior,
			heard = (interior.Sound ? new
			{
				room_tone = InteriorNodes.Heard(interior).RoomTone,
				reverb = InteriorNodes.Heard(interior).Reverb
			} : null)
		} : null);
		ZoneSettings zone = p.Zone;
		_003C_003Ef__AnonymousType135<string, string[], bool?, bool?, _003C_003Ef__AnonymousType136<float, bool, bool, bool>, string, string, string, string, bool, bool, float[][], float?, bool> zone2;
		if ((object)zone != null)
		{
			string kind4 = ((zone.Kind == ZoneKind.PoliceFree) ? "police_free" : zone.Kind.ToString().ToLowerInvariant());
			string[] restrictions = ((zone.Kind == ZoneKind.Rules) ? zone.Restrictions.ToArray() : null);
			bool? force_walk = ((zone.Kind == ZoneKind.Rules) ? new bool?(zone.ForceWalk) : ((bool?)null));
			bool? interior3 = ((zone.Kind == ZoneKind.Rules) ? new bool?(zone.Interior) : ((bool?)null));
			ZoneVehicles vehicles = zone.Vehicles;
			var vehicles2 = (((object)vehicles != null) ? new
			{
				speed_limit = vehicles.SpeedLimit,
				dismount = vehicles.Dismount,
				summoning = vehicles.Summoning,
				no_traffic = vehicles.NoTraffic
			} : null);
			string police = ((zone.Kind == ZoneKind.Rules) ? zone.Police.ToString().ToLowerInvariant() : null);
			string police_when = ((zone.Police == ZonePolice.None) ? null : (zone.PoliceWhen switch
			{
				ZonePoliceWhen.OnFoot => "on_foot", 
				ZonePoliceWhen.InVehicle => "in_vehicle", 
				_ => "always", 
			}));
			zone2 = new
			{
				kind = kind4,
				restrictions = restrictions,
				force_walk = force_walk,
				interior = interior3,
				vehicles = vehicles2,
				police = police,
				police_when = police_when,
				security = ((zone.Kind == ZoneKind.Security) ? zone.Security.ToString().ToLowerInvariant() : null),
				access_level = ((zone.Kind == ZoneKind.Security) ? ZoneSettings.AccessLevels[zone.AccessLevel] : null),
				enabled = zone.Enabled,
				box = zone.IsBox,
				outline = (zone.IsBox ? null : zone.Outline.Select((Vector3 o) => new float[3]
				{
					R(o.X),
					R(o.Y),
					R(o.Z)
				}).ToArray()),
				height = (zone.IsBox ? ((float?)null) : new float?(R(zone.Height))),
				restricts_player = StudioSession.RestrictsPlayer(zone)
			};
		}
		else
		{
			zone2 = null;
		}
		return new
		{
			kind = kind,
			light_type = light_type,
			color = color,
			temperature = temperature,
			intensity = intensity,
			radius = radius,
			audio = audio2,
			inner_angle = inner_angle,
			outer_angle = outer_angle,
			shadows = shadows,
			resource = resource,
			appearance = appearance,
			npc = npc,
			workspot = workspot,
			community = community,
			crowdExclusion = crowdExclusion,
			probe = probe2,
			alpha = alpha,
			occluder_type = occluder_type,
			autohide = autohide,
			door = door2,
			interior = interior2,
			zone = zone2
		};
	}

	private static object ShapeJson(CollisionShape x, int index, ImmutableArray<int>? disabled)
	{
		string kind = x.Kind.ToString().ToLowerInvariant();
		float[] size = ((x.Kind == CollisionShapeKind.Box) ? A(x.Size * 2f) : null);
		CollisionShapeKind kind2 = x.Kind;
		bool flag = (uint)(kind2 - 1) <= 1u;
		float? radius = (flag ? new float?(R(x.Size.X)) : ((float?)null));
		float? length = ((x.Kind == CollisionShapeKind.Capsule) ? new float?(R(x.Size.Y * 2f)) : ((float?)null));
		float[] offset = A(x.Position);
		object rotation = Euler(x.Rotation);
		string preset = x.Preset;
		string material = x.Material;
		bool? disabled2;
		if (disabled.HasValue)
		{
			ImmutableArray<int> valueOrDefault = disabled.GetValueOrDefault();
			if (!valueOrDefault.IsDefaultOrEmpty && valueOrDefault.Contains(index))
			{
				disabled2 = true;
				goto IL_0105;
			}
		}
		disabled2 = null;
		goto IL_0105;
		IL_0105:
		return new
		{
			index = index,
			kind = kind,
			size = size,
			radius = radius,
			length = length,
			offset = offset,
			rotation = rotation,
			preset = preset,
			material = material,
			disabled = disabled2
		};
	}

	private static object Facts(StudioSession.AssetFacts f)
	{
		string path = f.Path;
		string kind = f.Kind;
		float[] min = A(f.Min);
		float[] max = A(f.Max);
		float[] size = A(f.Max - f.Min);
		float[] center = A((f.Min + f.Max) / 2f);
		string[] appearances = f.Appearances.Take(40).ToArray();
		string defaultAppearance = f.DefaultAppearance;
		int parts = f.Parts;
		int triangles = f.Triangles;
		string entity_class = ((f.EntityClass.Length > 0) ? f.EntityClass : null);
		DoorSettings door = f.Door;
		return new
		{
			path = path,
			kind = kind,
			min = min,
			max = max,
			size = size,
			center = center,
			appearances = appearances,
			default_appearance = defaultAppearance,
			parts = parts,
			triangles = triangles,
			entity_class = entity_class,
			door = (((object)door != null) ? new
			{
				type = door.DoorType,
				state = door.InitialState,
				opening = door.Opening
			} : null)
		};
	}

	private object Summary(StudioSession s, int limit)
	{
		ChangeSet changes = s.Document.Project.Changes;
		return new
		{
			id = s.Document.Project.Id,
			name = s.Document.Project.Name,
			path = s.ProjectPath,
			dirty = s.Document.IsDirty,
			counts = new
			{
				added_meshes = changes.Added.Count,
				elements = changes.Elements.Count,
				collisions = changes.Collisions.Count,
				roads = changes.Roads.Count,
				game_moved = changes.Modified.Values.Count((PlacementEdit m) => !m.Deleted && m.Transform.HasValue),
				game_deleted = changes.Modified.Values.Count((PlacementEdit m) => m.Deleted)
			},
			added = (from a in changes.Added.Values.Take(limit)
				select new
				{
					id = a.Id,
					name = a.Name,
					asset = a.Mesh.Path,
					position = A(a.Transform.Position)
				}).ToArray(),
			elements = (from e in changes.Elements.Values.Take(limit)
				select new
				{
					id = e.Id,
					name = e.Name,
					kind = e.Properties.Kind.ToString().ToLowerInvariant(),
					position = A(e.Transform.Position)
				}).ToArray(),
			collisions = (from x in changes.Collisions.Values.Take(limit)
				select new
				{
					id = x.Id,
					name = x.Name,
					shapes = x.Shapes.Length,
					position = A(x.Transform.Position),
					attached_to = x.AttachedTo
				}).ToArray(),
			roads = Roads(s).Take(limit).ToArray()
		};
	}

	private static IReadOnlyList<ElevatorFloor>? ElevatorFloors(JsonElement c)
	{
		if (!c.TryGetProperty("floors", out var value))
		{
			return null;
		}
		return (from f in value.EnumerateArray()
			select (f.ValueKind != JsonValueKind.Number) ? new ElevatorFloor(f.GetProperty("height").GetSingle(), Str(f, "name") ?? "Floor 1")
			{
				Door = (!f.TryGetProperty("door", out var value2) || value2.GetBoolean())
			} : new ElevatorFloor(f.GetSingle(), "Floor 1")).ToList();
	}

	private static void EditElevatorSettings(StudioSession s, JsonElement c)
	{
		string text = Str(c, "type");
		if (text != null && c.TryGetProperty("id", out var value))
		{
			s.SetElevatorType(text);
		}
		string text2 = Str(c, "appearance");
		if (text2 != null && c.TryGetProperty("id", out value))
		{
			s.SetElevatorAppearance(text2);
		}
		if (c.TryGetProperty("yaw", out var value2) && c.TryGetProperty("id", out value))
		{
			s.SetElevatorYaw(value2.GetSingle());
		}
		if (c.TryGetProperty("position", out var value3) && c.TryGetProperty("id", out value))
		{
			s.SetElevatorPosition(V3(value3));
		}
		string text3 = Str(c, "name");
		if (text3 != null && c.TryGetProperty("id", out value))
		{
			s.RenameElevator(text3);
		}
		if (c.TryGetProperty("speed", out var value4))
		{
			s.SetElevatorSpeed(value4.GetSingle());
		}
		if (c.TryGetProperty("start_floor", out var value5))
		{
			s.SetElevatorStartFloor(value5.GetInt32());
		}
		if (c.TryGetProperty("panel_on_left", out var value6))
		{
			s.SetElevatorPanelSide(value6.GetBoolean());
		}
		if (c.TryGetProperty("shaft", out var value7))
		{
			s.SetElevatorShaft(value7.GetBoolean());
		}
	}

	private static object[] Elevators(StudioSession s, string? only = null)
	{
		return s.Elevators.Values.Where((ElevatorDefinition e) => only == null || e.Id == only).Select((Func<ElevatorDefinition, object>)((ElevatorDefinition e) => new
		{
			id = e.Id,
			name = e.Name,
			type = e.Type,
			appearance = e.CabinAppearance,
			position = A(e.Position),
			yaw = R(e.Yaw),
			doors_face = A(ElevatorLayout.World(e, new Vector3(0f, -1f, 0f)) - e.Position),
			speed = e.Speed,
			start_floor = e.StartFloor,
			panel_on_left = e.PanelOnLeft,
			shaft = e.Shaft,
			floors = e.Floors.Select((ElevatorFloor f, int i) => new
			{
				index = i,
				height = R(f.Height),
				z = R(e.Position.Z + f.Height),
				name = f.Name,
				door = (f.Door && e.TypeInfo.HasLandingDoor)
			}).ToArray(),
			box = new
			{
				min = A(ElevatorLayout.Bounds(e).Min),
				max = A(ElevatorLayout.Bounds(e).Max)
			}
		})).ToArray();
	}

	private static IEnumerable<RoadInfo> Roads(StudioSession s)
	{
		return s.Roads.Values.Select((RoadDefinition r) => new RoadInfo(r.Id, r.Name, r.Template.Path, r.Banking, s.RoadSegmentCount(r.Id), r.Points.Select(A).ToArray(), r.Ground, r.Overpass, s.Junctions.Junctions.Count((Junction j) => j.Arms.Any((JunctionArm a) => a.RoadId == r.Id))));
	}

	private static RoadGround? RoadGroundOption(JsonElement c)
	{
		if (!c.TryGetProperty("terrain", out var value) || value.ValueKind == JsonValueKind.True)
		{
			return new RoadGround();
		}
		JsonValueKind valueKind = value.ValueKind;
		if (valueKind - 6 <= JsonValueKind.Object)
		{
			return null;
		}
		if (value.ValueKind != JsonValueKind.Object)
		{
			throw new ArgumentException("terrain: true, false or {slope, margin, clear_plants}");
		}
		JsonElement value2;
		return new RoadGround(OptFloat(value, "slope") ?? 33f, OptFloat(value, "margin") ?? 1.5f, !value.TryGetProperty("clear_plants", out value2) || value2.GetBoolean()).Validated();
	}

	private static Vector3 V3(JsonElement e)
	{
		if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() < 2)
		{
			throw new InvalidDataException("Expected [x, y, z] in metres.");
		}
		return new Vector3(e[0].GetSingle(), e[1].GetSingle(), (e.GetArrayLength() > 2) ? e[2].GetSingle() : 0f);
	}

	private static Vector3? OptV3(JsonElement c, string key)
	{
		if (!c.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return null;
		}
		return V3(value);
	}

	private static float Float(JsonElement c, string key, float fallback = float.NaN)
	{
		if (!c.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			if (!float.IsNaN(fallback))
			{
				return fallback;
			}
			throw new InvalidDataException("Missing number: " + key);
		}
		return value.GetSingle();
	}

	private static float? OptFloat(JsonElement c, string key)
	{
		if (!c.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return null;
		}
		return value.GetSingle();
	}

	private static int Int(JsonElement c, string key, int fallback)
	{
		if (!c.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Number)
		{
			return fallback;
		}
		return value.GetInt32();
	}

	private static object Outliner(StudioSession s, JsonElement c)
	{
		string text = Str(c, "action") ?? "list";
		List<string> list = Ids(c, "ids").ToList();
		List<string> folders = list.Where((string id) => id.StartsWith("f:", StringComparison.Ordinal)).ToList();
		List<string> objects = list.Where((string id) => !id.StartsWith("f:", StringComparison.Ordinal)).ToList();
		string text2 = Str(c, "folder");
		string folder = ((text2 != null && text2.Length > 0) ? text2 : null);
		if (folder != null && !folder.StartsWith("f:", StringComparison.Ordinal))
		{
			folder = s.Outliner.Folders.Values.FirstOrDefault((OutlinerFolder x) => string.Equals(s.Outliner.PathOf(x.Id).Replace(" / ", "/"), folder.Trim('/'), StringComparison.OrdinalIgnoreCase))?.Id ?? throw new InvalidOperationException("No folder " + folder + ".");
		}
		bool flag = true;
		string text3 = null;
		switch (text)
		{
		case "new_folder":
			text3 = s.NewFolder(Str(c, "name") ?? "Folder", folder, objects, folders);
			flag = text3 != null;
			if (flag)
			{
				string text4 = Str(c, "color");
				if (text4 != null)
				{
					flag = s.SetColor(Array.Empty<string>(), new _003C_003Ez__ReadOnlySingleElementList<string>(text3), text4);
				}
			}
			break;
		case "move":
			flag = s.MoveInto(objects, folders, folder, Str(c, "before"));
			break;
		case "rename":
			flag = list.Count == 1 && s.Rename(list[0], Str(c, "name") ?? "");
			break;
		case "color":
			flag = s.SetColor(objects, folders, Str(c, "color"));
			break;
		case "delete_folder":
		{
			flag = list.Count == 1 && s.DeleteFolder(list[0], c.TryGetProperty("with_contents", out var value) && value.ValueKind == JsonValueKind.True);
			break;
		}
		case "active":
			s.ActiveFolder = folder;
			s.OutlinerVersion++;
			break;
		default:
			throw new ArgumentException("Unknown outliner action " + text);
		case "list":
			break;
		}
		if (!flag)
		{
			throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "The outliner change failed.");
		}
		ProjectOutliner outliner = s.Outliner;
		int count = ((c.TryGetProperty("limit", out var value2) && value2.ValueKind == JsonValueKind.Number) ? value2.GetInt32() : 500);
		IReadOnlyList<StudioSession.OutlinerItem> readOnlyList = s.OutlinerItems();
		return new
		{
			ok = true,
			created = text3,
			active = s.ActiveFolder,
			folders = (from x in outliner.Folders.Values.OrderBy((OutlinerFolder x) => outliner.PathOf(x.Id), StringComparer.OrdinalIgnoreCase)
				select new
				{
					id = x.Id,
					name = x.Name,
					path = outliner.PathOf(x.Id),
					parent = x.Parent,
					color = x.Color,
					objects = s.ObjectsIn(x.Id).Count
				}).ToArray(),
			total = readOnlyList.Count,
			objects = (from i in readOnlyList.Take(count)
				select new
				{
					id = i.Id,
					name = i.Name,
					kind = i.Kind.ToString(),
					folder = outliner.FolderOf(i.Id),
					color = outliner.EntryOf(i.Id).Color,
					hidden = (outliner.EntryOf(i.Id).Hidden ? new bool?(true) : ((bool?)null))
				}).ToArray()
		};
	}

	private static string? Str(JsonElement c, string key)
	{
		if (!c.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static IEnumerable<string> Ids(JsonElement c, string key)
	{
		if (!c.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<string>();
		}
		return from x in value.EnumerateArray()
			select x.GetString() into x
			where x != null
			select x;
	}

	private static Quaternion? Rotation(JsonElement c, string key = "rotation")
	{
		if (!c.TryGetProperty(key, out var value))
		{
			float? num = OptFloat(c, "yaw");
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				return new EulerAngles(valueOrDefault, 0f, 0f).ToQuaternion();
			}
			return null;
		}
		switch (value.ValueKind)
		{
		case JsonValueKind.Number:
			return new EulerAngles(value.GetSingle(), 0f, 0f).ToQuaternion();
		case JsonValueKind.Array:
			if (value.GetArrayLength() == 4)
			{
				return Quaternion.Normalize(new Quaternion(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle(), value[3].GetSingle()));
			}
			if (value.GetArrayLength() == 3)
			{
				return new EulerAngles(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle()).ToQuaternion();
			}
			break;
		case JsonValueKind.Object:
			return new EulerAngles(OptFloat(value, "yaw").GetValueOrDefault(), OptFloat(value, "pitch").GetValueOrDefault(), OptFloat(value, "roll").GetValueOrDefault()).ToQuaternion();
		}
		return null;
	}

	private static Vector3? Scale(JsonElement c)
	{
		if (!c.TryGetProperty("scale", out var value))
		{
			return null;
		}
		return (value.ValueKind == JsonValueKind.Number) ? new Vector3(value.GetSingle()) : V3(value);
	}

	private static StudioSession.RegionQuery Region(StudioSession s, JsonElement c)
	{
		HashSet<string> hashSet = (from k in Ids(c, "kinds")
			select k.ToLowerInvariant()).ToHashSet();
		string[] array = (Str(c, "text") ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
		string text = Str(c, "source") ?? "all";
		Vector3? center = OptV3(c, "center");
		float radius = Float(c, "radius", 30f);
		Vector3? min = OptV3(c, "min");
		Vector3? max = OptV3(c, "max");
		IReadOnlySet<string> kinds = ((hashSet.Count == 0) ? null : hashSet);
		string[] terms = array;
		bool flag = ((text == "all" || text == "game") ? true : false);
		bool game = flag;
		bool project = ((text == "all" || text == "project") ? true : false);
		JsonElement value;
		return new StudioSession.RegionQuery(center, radius, min, max, kinds, terms, game, project, c.TryGetProperty("include_deleted", out value) && value.GetBoolean(), EditableOnly: false);
	}

	private static int LowerBound(string[] sorted, string prefix)
	{
		int num = 0;
		int num2 = sorted.Length;
		while (num < num2)
		{
			int num3 = (num + num2) / 2;
			if (string.Compare(sorted[num3], prefix, StringComparison.OrdinalIgnoreCase) < 0)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3;
			}
		}
		return num;
	}

	private static void ApplyCamera(StudioSession s, JsonElement c)
	{
		(Vector3 Eye, float Heading, float Pitch, Vector3 Forward) tuple = s.CameraGame();
		Vector3 item = tuple.Eye;
		float item2 = tuple.Heading;
		float item3 = tuple.Pitch;
		float? num = OptFloat(c, "fov");
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			s.Camera.FieldOfView = valueOrDefault;
		}
		Vector3? vector = OptV3(c, "position");
		float? num2 = OptFloat(c, "heading");
		float? num3 = OptFloat(c, "pitch");
		float num4 = Float(c, "distance", 12f);
		Vector3? vector2 = OptV3(c, "look_at");
		if (c.TryGetProperty("frame_ids", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			Bounds3[] array = (from o in (from jsonElement in value.EnumerateArray()
					select s.Document.TryGetObject(jsonElement.GetString())).OfType<ScenePlacement>()
				select s.GameBounds(o) ?? new Bounds3(o.Transform.Position - new Vector3(1f), o.Transform.Position + new Vector3(1f))).ToArray();
			if (array.Length != 0)
			{
				Bounds3 bounds = new Bounds3(array.Select((Bounds3 b) => b.Min).Aggregate(Vector3.Min), array.Select((Bounds3 b) => b.Max).Aggregate(Vector3.Max));
				vector2 = bounds.Center;
				num4 = Math.Max(3f, bounds.Radius * 2.4f * MathF.Tan((float)Math.PI / 8f) / MathF.Tan(s.Camera.FieldOfView * (float)Math.PI / 360f));
			}
		}
		if (vector2.HasValue)
		{
			Vector3 valueOrDefault2 = vector2.GetValueOrDefault();
			if (!vector.HasValue)
			{
				float x = (num2 ?? item2) * (float)Math.PI / 180f;
				float x2 = (num3 ?? Math.Min(item3, -15f)) * (float)Math.PI / 180f;
				Vector3 vector3 = new Vector3((0f - MathF.Sin(x)) * MathF.Cos(x2), MathF.Cos(x) * MathF.Cos(x2), MathF.Sin(x2));
				vector = valueOrDefault2 - vector3 * num4;
			}
			(float, float) tuple2 = StudioSession.HeadingTowards(vector.Value, valueOrDefault2);
			num = tuple2.Item1;
			float? num5 = tuple2.Item2;
			num2 = num;
			num3 = num5;
		}
		if (vector.HasValue || num2.HasValue || num3.HasValue)
		{
			s.SetCameraGame(vector ?? item, num2 ?? item2, num3 ?? item3);
		}
	}

	private async Task<object> Screenshot(StudioSession s, ViewportController v, JsonElement c)
	{
		(Vector3, float, float) tuple = (s.Camera.Eye, s.Camera.Yaw, s.Camera.Pitch);
		ApplyCamera(s, c);
		if (Vector3.Distance(tuple.Item1, s.Camera.Eye) > 0.5f || MathF.Abs(tuple.Item2 - s.Camera.Yaw) > 0.03f || MathF.Abs(tuple.Item3 - s.Camera.Pitch) > 0.03f)
		{
			v.Ai.CameraMoved();
		}
		string[] selection = ((!c.TryGetProperty("show_selection", out var value) || !value.GetBoolean()) ? s.SelectedIds.ToArray() : Array.Empty<string>());
		if (selection.Length != 0)
		{
			s.Select(null);
		}
		bool idle;
		(byte[], int, int) tuple2;
		try
		{
			bool flag = ((c.TryGetProperty("wait", out var value2) && !value2.GetBoolean()) ? IsIdle(s, v) : (await WaitIdle(v, Int(c, "timeout_ms", 20000))));
			idle = flag;
			await Task.Delay(120);
			tuple2 = v.Renderer.Capture(sceneOnly: true);
			v.Ai.Shutter();
		}
		finally
		{
			if (selection.Length != 0)
			{
				s.SelectMany(selection);
			}
		}
		(byte[], int, int) tuple3 = tuple2;
		byte[] item = tuple3.Item1;
		int item2 = tuple3.Item2;
		int item3 = tuple3.Item3;
		string fullPath = Path.GetFullPath(c.GetProperty("path").GetString());
		int num = Math.Clamp(Int(c, "max_width", 1280), 160, 3840);
		List<Label> list = new List<Label>();
		List<string> list2;
		if (c.TryGetProperty("label_ids", out var _))
		{
			list2 = Ids(c, "label_ids").ToList();
		}
		else
		{
			list2 = ((c.TryGetProperty("labels", out var value4) && value4.GetBoolean()) ? (from o in s.QueryRegion(new StudioSession.RegionQuery(Coordinates.ViewToGame(s.Camera.Eye), 150f, null, null, null, Array.Empty<string>(), Game: true, Project: true, IncludeDeleted: false, EditableOnly: false), 4000).Items
				where (object)o.Original == null && layerKinds(o)
				select o.Id).ToList() : new List<string>());
		}
		CameraFrame? renderedWorldCamera = v.Renderer.RenderedWorldCamera;
		using (Bitmap bitmap = new Bitmap(item2, item3, PixelFormat.Format32bppRgb))
		{
			BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, item2, item3), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
			try
			{
				for (int num2 = 0; num2 < item3; num2++)
				{
					Marshal.Copy(item, num2 * item2 * 4, bitmapData.Scan0 + num2 * bitmapData.Stride, item2 * 4);
				}
			}
			finally
			{
				bitmap.UnlockBits(bitmapData);
			}
			float num3 = Math.Min(1f, (float)num / (float)item2);
			int num4 = Math.Max(1, (int)((float)item2 * num3));
			int num5 = Math.Max(1, (int)((float)item3 * num3));
			using Bitmap bitmap2 = new Bitmap(num4, num5, PixelFormat.Format24bppRgb);
			using (Graphics graphics = Graphics.FromImage(bitmap2))
			{
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics.DrawImage(bitmap, 0, 0, num4, num5);
				if (renderedWorldCamera.HasValue)
				{
					CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
					if (list2.Count > 0)
					{
						Matrix4x4 matrix = valueOrDefault.View * valueOrDefault.Projection;
						using Font font = new Font("Segoe UI", 9f, FontStyle.Bold);
						using SolidBrush brush = new SolidBrush(Color.FromArgb(200, 20, 24, 32));
						using SolidBrush brush2 = new SolidBrush(Color.FromArgb(255, 255, 214, 64));
						foreach (string item4 in list2)
						{
							if (list.Count >= 60)
							{
								break;
							}
							ScenePlacement scenePlacement = s.Document.TryGetObject(item4);
							if ((object)scenePlacement == null || scenePlacement.Deleted)
							{
								continue;
							}
							Vector4 vector = Vector4.Transform(new Vector4(Coordinates.GameToView(s.GameBounds(scenePlacement)?.Center ?? scenePlacement.Transform.Position) - valueOrDefault.Origin, 1f), matrix);
							if (!(vector.W <= 0.05f))
							{
								float num6 = (vector.X / vector.W + 1f) / 2f * (float)num4;
								float num7 = (1f - vector.Y / vector.W) / 2f * (float)num5;
								if (!(num6 < 0f) && !(num7 < 0f) && !(num6 >= (float)num4) && !(num7 >= (float)num5))
								{
									int label = list.Count + 1;
									string text = label.ToString();
									SizeF sizeF = graphics.MeasureString(text, font);
									graphics.FillEllipse(brush, num6 - sizeF.Width / 2f - 3f, num7 - sizeF.Height / 2f - 1f, sizeF.Width + 6f, sizeF.Height + 2f);
									graphics.DrawString(text, font, brush2, num6 - sizeF.Width / 2f, num7 - sizeF.Height / 2f);
									list.Add(new Label(label, item4, scenePlacement.Name, (int)num6, (int)num7));
								}
							}
						}
					}
				}
			}
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
			if (fullPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			{
				bitmap2.Save(fullPath, ImageFormat.Png);
			}
			else
			{
				ImageCodecInfo encoder = ImageCodecInfo.GetImageEncoders().First((ImageCodecInfo e) => e.FormatID == ImageFormat.Jpeg.Guid);
				using EncoderParameters encoderParameters = new EncoderParameters(1);
				encoderParameters.Param[0] = new EncoderParameter(Encoder.Quality, Math.Clamp(Int(c, "quality", 85), 30, 100));
				bitmap2.Save(fullPath, encoder, encoderParameters);
			}
			return new
			{
				ok = true,
				path = fullPath,
				width = num4,
				height = num5,
				viewport = new
				{
					width = item2,
					height = item3
				},
				streamed = idle,
				camera = CameraInfo(s),
				labels = list
			};
		}
		bool layerKinds(ScenePlacement o)
		{
			switch (StudioSession.KindOf(o))
			{
			case "collision":
				return s.Layer == StudioSession.EditLayer.Collision;
			case "occluder":
			case "occluder_instanced":
				return s.Layer == StudioSession.EditLayer.Occlusion;
			default:
				return true;
			}
		}
	}

	private static (string Id, Vector3 Point)? PickPixel(StudioSession s, ViewportController v, Vector2 pixel, Vector2 image)
	{
		CameraFrame? renderedWorldCamera = v.Renderer.RenderedWorldCamera;
		if (renderedWorldCamera.HasValue)
		{
			CameraFrame valueOrDefault = renderedWorldCamera.GetValueOrDefault();
			Vector2 viewportPixels = v.ViewportPixels;
			Ray3 ray = ScenePicking.ViewRay(new Vector2(pixel.X * viewportPixels.X / image.X, pixel.Y * viewportPixels.Y / image.Y), viewportPixels, valueOrDefault.View, valueOrDefault.Projection);
			if (v.Renderer.EditDistantProxies)
			{
				(DrawnPlacement, float)? tuple = s.NearestDrawn(ray, valueOrDefault);
				if (tuple.HasValue)
				{
					(DrawnPlacement, float) valueOrDefault2 = tuple.GetValueOrDefault();
					return (valueOrDefault2.Item1.Id, Coordinates.ViewToGame(ray.Origin + valueOrDefault.Origin + ray.Direction * valueOrDefault2.Item2));
				}
				return null;
			}
			Vector3 vector = Coordinates.ViewToGame(ray.Origin + valueOrDefault.Origin);
			Vector3 vector2 = Coordinates.ViewToGame(ray.Direction);
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			for (int i = 0; i < 16; i++)
			{
				(float, string)? tuple2 = s.RaycastGame(vector, vector2, 2000f, hashSet, s.PickFronts);
				if (tuple2.HasValue)
				{
					(float, string) valueOrDefault3 = tuple2.GetValueOrDefault();
					SourcePlacement sourcePlacement = s.Document.TryGetObject(valueOrDefault3.Item2)?.Original;
					SourcePlacement sourcePlacement2 = (((object)sourcePlacement != null && sourcePlacement.NearHideDistance > 0f) ? sourcePlacement : null);
					if ((object)sourcePlacement2 == null || valueOrDefault3.Item1 > sourcePlacement2.NearHideDistance)
					{
						return (valueOrDefault3.Item2, vector + Vector3.Normalize(vector2) * valueOrDefault3.Item1);
					}
					hashSet.Add(valueOrDefault3.Item2);
					continue;
				}
				return null;
			}
			return null;
		}
		return null;
	}

	private async Task<object> Preview(StudioSession s, JsonElement c)
	{
		GameArchiveIndex gameArchiveIndex = s.Index ?? throw new InvalidOperationException("Open the game first.");
		string text = c.GetProperty("asset").GetString();
		ulong num = FNV1A64HashAlgorithm.HashString(text);
		if ((object)gameArchiveIndex.Find(num) == null)
		{
			throw new FileNotFoundException("Not in the game archives: " + text);
		}
		string text2 = Str(c, "appearance") ?? "";
		MeshAsset meshAsset = ((!text.EndsWith(".ent", StringComparison.OrdinalIgnoreCase)) ? (await gameArchiveIndex.ReadSurfacedMeshAsync(num, 512, default, (text2.Length > 0) ? text2 : "default")) : (await gameArchiveIndex.ReadEntityMeshAsync(num, text2, surfaced: true)));
		MeshAsset meshAsset2 = meshAsset;
		if (meshAsset2.Parts.Length == 0)
		{
			return new
			{
				ok = false,
				error = "This asset has nothing to draw."
			};
		}
		int num2 = Math.Clamp(Int(c, "width", 512), 64, 1024);
		int num3 = Math.Clamp(Int(c, "height", 384), 64, 1024);
		if (_previewRenderer == null)
		{
			_previewRenderer = D3DRenderer.ForComposition(num2, num3);
		}
		_previewRenderer.ResizeScene(num2, num3);
		_previewRenderer.SetMesh(meshAsset2);
		SceneCamera sceneCamera = new SceneCamera
		{
			Yaw = Float(c, "view_yaw", 35f) * (float)Math.PI / 180f,
			Pitch = Float(c, "view_pitch", 22f) * (float)Math.PI / 180f
		};
		sceneCamera.Fit(meshAsset2.Bounds, (float)num2 / (float)num3, anyYaw: false, 1.08f);
		_previewRenderer.RenderScene(sceneCamera, meshAsset2.LodMasks.FirstOrDefault(1u), Array.Empty<bool>());
		var (source, num4, num5) = _previewRenderer.Capture(sceneOnly: true);
		_previewRenderer.SetMesh(null);
		string fullPath = Path.GetFullPath(c.GetProperty("path").GetString());
		using Bitmap bitmap = new Bitmap(num4, num5, PixelFormat.Format32bppRgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, num4, num5), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
		try
		{
			for (int i = 0; i < num5; i++)
			{
				Marshal.Copy(source, i * num4 * 4, bitmapData.Scan0 + i * bitmapData.Stride, num4 * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
		bitmap.Save(fullPath, fullPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? ImageFormat.Png : ImageFormat.Jpeg);
		return new
		{
			ok = true,
			path = fullPath,
			width = num4,
			height = num5,
			size = A(StudioSession.GameBox(meshAsset2.Bounds).Size)
		};
	}

	private async Task<object> SearchAssets(StudioSession s, JsonElement c)
	{
		GameArchiveIndex index = s.Index ?? throw new InvalidOperationException("Open the game first.");
		string query = Str(c, "query") ?? "";
		string kind = (Str(c, "kind") ?? "any").ToLowerInvariant();
		int limit = Math.Clamp(Int(c, "limit", 30), 1, 300);
		string folder = Str(c, "folder")?.Replace('/', '\\');
		string category = Str(c, "category");
		string text;
		switch (kind)
		{
		case "particle":
			text = ".particle";
			break;
		case "effect":
			text = ".effect";
			break;
		case "material":
		case "decal":
			text = ".mi";
			break;
		case "mlsetup":
			text = ".mlsetup";
			break;
		case "envprobe":
		case "probe":
		case "reflectionprobe":
			text = ".envprobe";
			break;
		default:
			text = null;
			break;
		}
		string extension = text;
		if (extension != null)
		{
			if (!_resourcesByExtension.TryGetValue(extension, out IReadOnlyList<ArchiveResource> value))
			{
				Dictionary<string, IReadOnlyList<ArchiveResource>> resourcesByExtension = _resourcesByExtension;
				string key = extension;
				value = (resourcesByExtension[key] = await Task.Run(() => index.ResourcesWithExtension(extension)));
			}
			string[] terms = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
			var array = (from r in (from r in value
					where (folder == null || r.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) && terms.All((string t) => r.Path.Contains(t, StringComparison.OrdinalIgnoreCase))
					orderby (terms.Length != 0) ? (terms.Count((string t) => Path.GetFileName(r.Path).Contains(t, StringComparison.OrdinalIgnoreCase)) * -1) : 0, r.Path.Length
					select r).Take(limit)
				select new
				{
					path = r.Path,
					name = Path.GetFileNameWithoutExtension(r.Path),
					kind = kind
				}).ToArray();
			return new
			{
				ok = true,
				count = array.Length,
				assets = array
			};
		}
		IEnumerable<LibraryItem> source = await s.AssetCatalog();
		text = kind;
		if ((text == "mesh" || text == "prop") ? true : false)
		{
			source = source.Where((LibraryItem i) => !i.IsEntity);
		}
		else if (kind == "entity")
		{
			source = source.Where((LibraryItem i) => i.IsEntity);
		}
		else if (kind == "door")
		{
			source = source.Where((LibraryItem i) => i.IsEntity && i.Category == "Doors");
		}
		if (category != null)
		{
			source = source.Where((LibraryItem i) => i.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
		}
		if (folder != null)
		{
			source = source.Where((LibraryItem i) => i.Resource.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase));
		}
		if (c.TryGetProperty("favorites", out var value2) && value2.GetBoolean())
		{
			HashSet<string> favorites = LibraryStore.Load().Favorites.Select((LibraryFavorite f) => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
			source = source.Where((LibraryItem i) => favorites.Contains(i.Resource.Path));
		}
		List<LibraryItem> list = LibraryCatalog.Search(source, query, limit);
		return new
		{
			ok = true,
			count = list.Count,
			categories = LibraryCatalog.Categories.Select(((string Name, string Glyph) x) => x.Name).ToArray(),
			assets = list.Select((LibraryItem i) => new
			{
				path = i.Resource.Path,
				name = i.Name,
				kind = ((!i.IsEntity) ? "mesh" : ((i.Category == "Doors") ? "door" : "entity")),
				category = i.Category
			}).ToArray()
		};
	}

	private async Task<object> Place(StudioSession s, JsonElement c)
	{
		GameArchiveIndex index = s.Index ?? throw new InvalidOperationException("Open the game first.");
		JsonElement[] array = (c.TryGetProperty("items", out var value) ? value.EnumerateArray().ToArray() : Array.Empty<JsonElement>());
		int num = (c.TryGetProperty("elements", out var value2) ? value2.GetArrayLength() : 0) + (c.TryGetProperty("collisions", out var value3) ? value3.GetArrayLength() : 0);
		if (array.Length + num == 0 || array.Length + num > 2000)
		{
			throw new InvalidDataException($"Place 1 to {2000} items per call.");
		}
		List<AuthoredPlacement> objects = new List<AuthoredPlacement>();
		List<AuthoredElement> elements = new List<AuthoredElement>();
		List<AuthoredCollision> collisions = new List<AuthoredCollision>();
		List<string> order = new List<string>();
		List<string> notes = new List<string>();
		HashSet<string> placedIds = new HashSet<string>(StringComparer.Ordinal);
		JsonElement[] array2 = array;
		for (int i = 0; i < array2.Length; i++)
		{
			JsonElement item = array2[i];
			string asset = item.GetProperty("asset").GetString().Replace('/', '\\');
			ulong hash = FNV1A64HashAlgorithm.HashString(asset);
			ArchiveResource resource = index.Find(hash) ?? throw new FileNotFoundException("Not in the game archives: " + asset + " (search_assets gives valid paths).");
			JsonElement positionElement = item.GetProperty("position");
			Vector3 position = V3(positionElement);
			Quaternion rotation = Rotation(item) ?? Quaternion.Identity;
			Vector3 scale = Scale(item) ?? Vector3.One;
			string ground = (Str(item, "ground") ?? ((positionElement.GetArrayLength() < 3) ? "bottom" : "none")).ToLowerInvariant();
			bool entity = asset.EndsWith(".ent", StringComparison.OrdinalIgnoreCase);
			string appearance = Str(item, "appearance") ?? "";
			string text = ((!item.TryGetProperty("collision", out var value4)) ? "none" : (value4.ValueKind switch
			{
				JsonValueKind.True => "box", 
				JsonValueKind.String => value4.GetString().ToLowerInvariant(), 
				_ => "none", 
			}));
			string collision = text;
			StudioSession.AssetFacts facts = null;
			if (ground != "none" || (entity && appearance.Length == 0) || collision != "none")
			{
				try
				{
					facts = await s.AssetFactsAsync(resource.Path, appearance);
				}
				catch (Exception ex) when (!(ex is OperationCanceledException))
				{
					notes.Add(asset + ": " + ex.Message);
				}
			}
			if (ground != "none")
			{
				Vector3 point = ((positionElement.GetArrayLength() < 3) ? new Vector3(position.X, position.Y, Coordinates.ViewToGame(s.Camera.Eye).Z + 300f) : position);
				(float, string)? tuple = s.GroundBelow(point, (positionElement.GetArrayLength() < 3) ? 0f : Float(item, "probe_above", 1.5f), 2000f, placedIds);
				if (tuple.HasValue)
				{
					(float, string) valueOrDefault = tuple.GetValueOrDefault();
					float num2;
					if (ground == "bottom" && (object)facts != null)
					{
						StudioSession.AssetFacts assetFacts = facts;
						num2 = LowestPoint(assetFacts.Min, assetFacts.Max, rotation, scale);
					}
					else
					{
						num2 = 0f;
					}
					float num3 = num2;
					Vector3 vector = position;
					vector.Z = valueOrDefault.Item1 - num3;
					position = vector;
				}
				else
				{
					notes.Add($"{Path.GetFileName(asset)} at ({position.X:0.#}, {position.Y:0.#}): no loaded surface below, kept z = {position.Z:0.##}.");
				}
			}
			PlacementTransform transform = new PlacementTransform(position, rotation, scale);
			string text2 = Str(item, "name") ?? s.CustomMeshes.ByHash(resource.Hash)?.Name ?? Path.GetFileNameWithoutExtension(resource.Path);
			if (entity && (object)ElevatorTypes.FindByTemplate(resource.Path) != null)
			{
				throw new InvalidDataException(Path.GetFileName(resource.Path) + " is an elevator cabin: use create_elevator, which builds its floors, call panels and landing doors.");
			}
			if (entity)
			{
				bool flag = (object)facts?.Door != null || resource.Path.Contains("\\devices\\doors\\", StringComparison.OrdinalIgnoreCase);
				int kind = (flag ? 5 : 6);
				ElementProperties elementProperties = ElementProperties.Preset((ElementKind)kind) with
				{
					Resource = resource.Path,
					Appearance = ((appearance.Length > 0) ? appearance : (facts?.DefaultAppearance ?? "")),
					Door = ((!flag) ? null : (facts?.Door ?? new DoorSettings()))
				};
				if (item.TryGetProperty("door", out var _))
				{
					elementProperties = ElementFromJson(item, elementProperties);
				}
				AuthoredElement authoredElement = new AuthoredElement(AuthoredElement.NewId(), text2, elementProperties, transform);
				elements.Add(authoredElement);
				order.Add(authoredElement.Id);
				continue;
			}
			if (!resource.Path.EndsWith(".mesh", StringComparison.OrdinalIgnoreCase) && !resource.Path.EndsWith(".w2mesh", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException(asset + " is not a mesh or an entity template (.mesh, .ent).");
			}
			MeshReference mesh = new MeshReference(resource.Hash, resource.Path, (appearance.Length > 0) ? appearance : "default");
			AuthoredPlacement authoredPlacement = new AuthoredPlacement(EditorDocument.NewObjectId(), text2, mesh, transform);
			string text3 = Str(item, "occluder_type");
			if (text3 != null)
			{
				authoredPlacement = authoredPlacement with
				{
					Occluder = new MeshOccluder(text3, Int(item, "autohide", 255))
				};
			}
			float? num4 = OptFloat(item, "streaming_distance");
			if (num4.HasValue)
			{
				float valueOrDefault2 = num4.GetValueOrDefault();
				authoredPlacement = authoredPlacement with
				{
					StreamingDistance = valueOrDefault2
				};
			}
			objects.Add(authoredPlacement);
			order.Add(authoredPlacement.Id);
			if (collision == "box" && (object)facts != null)
			{
				StudioSession.AssetFacts assetFacts2 = facts;
				if (assetFacts2.Max.X > assetFacts2.Min.X)
				{
					Vector3 halfExtents = Vector3.Max((assetFacts2.Max - assetFacts2.Min) / 2f, new Vector3(0.02f));
					collisions.Add(new AuthoredCollision(AuthoredCollision.NewId(), text2 + " collision", transform, ImmutableCollectionsMarshal.AsImmutableArray(new CollisionShape[1] { CollisionShape.Box(halfExtents, (assetFacts2.Min + assetFacts2.Max) / 2f) with
					{
						Preset = (Str(item, "collision_preset") ?? "World Static")
					} }))
					{
						AttachedTo = authoredPlacement.Id
					});
				}
			}
		}
		List<AuthoredElement> list = (c.TryGetProperty("elements", out var value6) ? BuildElements(s, value6.EnumerateArray().ToArray()) : new List<AuthoredElement>());
		List<AuthoredCollision> collection = (c.TryGetProperty("collisions", out var value7) ? BuildCollisions(value7.EnumerateArray().ToArray()) : new List<AuthoredCollision>());
		elements.AddRange(list);
		collisions.AddRange(collection);
		int num5 = objects.Count + elements.Count + collisions.Count;
		if (s.AddBatch(objects, elements, collisions, Str(c, "undo_name") ?? ((num5 == 1) ? "Place object" : $"Place {num5} objects"), !c.TryGetProperty("select", out var value8) || value8.GetBoolean()) == null)
		{
			throw new InvalidOperationException(s.Error);
		}
		return new
		{
			ok = true,
			ids = order,
			element_ids = list.Select((AuthoredElement e) => e.Id).ToArray(),
			collision_ids = collisions.Select((AuthoredCollision x) => x.Id).ToArray(),
			notes = notes,
			objects = (from o in order.Take(40).Select(s.Document.TryGetObject).OfType<ScenePlacement>()
				select new
				{
					id = o.Id,
					name = o.Name,
					position = A(o.Transform.Position)
				}).ToArray()
		};
	}

	private static float LowestPoint(Vector3 min, Vector3 max, Quaternion rotation, Vector3 scale)
	{
		float num = float.PositiveInfinity;
		for (int i = 0; i < 8; i++)
		{
			Vector3 value = new Vector3(((i & 1) == 0) ? min.X : max.X, ((i & 2) == 0) ? min.Y : max.Y, ((i & 4) == 0) ? min.Z : max.Z) * scale;
			num = Math.Min(num, Vector3.Transform(value, rotation).Z);
		}
		if (!float.IsFinite(num))
		{
			return 0f;
		}
		return num;
	}

	private object AddElements(StudioSession s, JsonElement c)
	{
		JsonElement[] array = c.GetProperty("items").EnumerateArray().ToArray();
		if (array.Length == 0 || array.Length > 2000)
		{
			throw new InvalidDataException($"Add 1 to {2000} elements per call.");
		}
		List<AuthoredElement> elements = BuildElements(s, array);
		IReadOnlyList<string> ids = s.AddBatch(Array.Empty<AuthoredPlacement>(), elements, Array.Empty<AuthoredCollision>(), (array.Length == 1) ? "Add element" : $"Add {array.Length} elements", !c.TryGetProperty("select", out var value) || value.GetBoolean()) ?? throw new InvalidOperationException(s.Error);
		return new
		{
			ok = true,
			ids = ids
		};
	}

	private static List<AuthoredElement> BuildElements(StudioSession s, JsonElement[] items)
	{
		List<AuthoredElement> list = new List<AuthoredElement>();
		IReadOnlyList<(string Name, SourcePlacement Placement)> readOnlyList2;
		if (!items.Any((JsonElement i) => (Str(i, "kind") ?? "").Equals("sound", StringComparison.OrdinalIgnoreCase)))
		{
			IReadOnlyList<(string, SourcePlacement)> readOnlyList = Array.Empty<(string, SourcePlacement)>();
			readOnlyList2 = readOnlyList;
		}
		else
		{
			readOnlyList2 = s.SoundTemplates();
		}
		IReadOnlyList<(string, SourcePlacement)> source = readOnlyList2;
		for (int num = 0; num < items.Length; num++)
		{
			JsonElement jsonElement = items[num];
			ElementKind elementKind = Enum.Parse<ElementKind>(jsonElement.GetProperty("kind").GetString(), ignoreCase: true);
			string text = Str(jsonElement, "light_type");
			LightKind light = ((text != null) ? Enum.Parse<LightKind>(text, ignoreCase: true) : LightKind.Point);
			ElementProperties elementProperties = ElementProperties.Preset(elementKind, light);
			SourceAnchor template = null;
			if (elementKind == ElementKind.Sound)
			{
				string wanted = Str(jsonElement, "sound") ?? throw new InvalidDataException("A sound needs \"sound\": the name of an emitter loaded around the camera (list_sounds).");
				(string, SourcePlacement) tuple = source.FirstOrDefault(((string Name, SourcePlacement Placement) x) => x.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase));
				if ((object)tuple.Item2 == null)
				{
					tuple = source.FirstOrDefault(((string Name, SourcePlacement Placement) x) => x.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase));
				}
				if ((object)tuple.Item2 == null)
				{
					throw new InvalidDataException("No loaded sound emitter named " + wanted + " (list_sounds).");
				}
				elementProperties = tuple.Item2.Element;
				template = tuple.Item2.Source;
			}
			if (elementKind == ElementKind.CustomSound)
			{
				string wanted2 = Str(jsonElement, "sound") ?? throw new InvalidDataException("A custom sound needs \"sound\": the id or name of a sound in the custom sound library (custom_sounds).");
				elementProperties = StudioSession.SoundStamp(s.CustomSounds.Get(wanted2) ?? s.CustomSounds.List().FirstOrDefault((CustomSoundInfo x) => x.Name.Equals(wanted2, StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("No custom sound " + wanted2 + " in the library (custom_sounds).")).Properties;
			}
			if (elementKind == ElementKind.Occluder && jsonElement.TryGetProperty("plane", out var value) && value.GetBoolean())
			{
				elementProperties = elementProperties with
				{
					Resource = ElementProperties.PlaneOccluder
				};
			}
			if (elementKind == ElementKind.Decal)
			{
				string text2 = Str(jsonElement, "decal");
				if (text2 != null)
				{
					CustomDecalInfo customDecalInfo = s.CustomDecals.Resolve(text2) ?? throw new InvalidDataException("No custom decal " + text2 + " in the bank (custom_decals).");
					elementProperties = elementProperties with
					{
						Resource = customDecalInfo.MaterialPath
					};
				}
			}
			elementProperties = ElementFromJson(jsonElement.TryGetProperty("properties", out var value2) ? value2 : jsonElement, elementProperties);
			if (elementKind == ElementKind.Decal && CustomDecalPaths.IsCustom(elementProperties.Resource) && (object)s.CustomDecals.ByMaterialPath(elementProperties.Resource) == null)
			{
				throw new InvalidDataException("No custom decal at " + elementProperties.Resource + " (custom_decals lists the bank).");
			}
			Vector3 position = V3(jsonElement.GetProperty("position"));
			Quaternion rotation = Rotation(jsonElement) ?? ((elementKind == ElementKind.Light && elementProperties.LightType == LightKind.Spot) ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, -(float)Math.PI / 2f) : Quaternion.Identity);
			Vector3 scale = Scale(jsonElement) ?? ((elementKind != ElementKind.Decal) ? Vector3.One : (s.CustomDecals.ByMaterialPath(elementProperties.Resource)?.PlacedScale ?? new Vector3(1f, 1f, 0.2f)));
			if (elementKind == ElementKind.ReflectionProbe)
			{
				scale = Scale(jsonElement) ?? new Vector3(5f);
			}
			if (elementKind == ElementKind.Interior)
			{
				scale = (jsonElement.TryGetProperty("size", out var value3) ? V3(value3) : (Scale(jsonElement) ?? StudioSession.DefaultInteriorSize));
			}
			if (elementKind == ElementKind.Zone)
			{
				ZoneSettings zone = elementProperties.Zone;
				if ((object)zone == null || zone.IsBox)
				{
					scale = (jsonElement.TryGetProperty("size", out var value4) ? V3(value4) : (Scale(jsonElement) ?? StudioSession.DefaultZoneSize));
				}
				else
				{
					scale = Scale(jsonElement) ?? Vector3.One;
				}
			}
			string text3 = Str(jsonElement, "name");
			if (text3 == null)
			{
				string text4;
				if (elementKind == ElementKind.Light)
				{
					text4 = $"{elementProperties.LightType} light";
				}
				else
				{
					string text5;
					if (elementKind == ElementKind.Interior)
					{
						text5 = "Interior zone";
					}
					else
					{
						string text6 = ((elementKind != ElementKind.Zone) ? elementKind.ToString() : (elementProperties.Zone?.Kind switch
						{
							ZoneKind.Security => "Security area", 
							ZoneKind.PoliceFree => "Police-free area", 
							_ => "Zone", 
						}));
						text5 = text6;
					}
					text4 = text5;
				}
				text3 = text4;
			}
			string name = text3;
			list.Add(new AuthoredElement(AuthoredElement.NewId(), name, elementProperties, new PlacementTransform(position, rotation, scale))
			{
				Template = template
			});
		}
		return list;
	}

	private static string InteriorPresetId(string text)
	{
		string t = text.Trim().ToLowerInvariant().Replace(' ', '_');
		string text2 = t;
		if (((text2 != null && text2.Length == 0) || text2 == "none") ? true : false)
		{
			return "";
		}
		if (InteriorSettings.Presets.Any(((string Id, string Label) p) => p.Id == t))
		{
			return t;
		}
		text2 = InteriorSettings.Presets.Select(((string Id, string Label) p) => p.Id).FirstOrDefault((string id) => id == "amb_area_int_default_" + t);
		if (text2 == null)
		{
			string text3;
			switch (t)
			{
			case "room":
				text3 = "amb_area_int_default_room_medium";
				break;
			case "office":
				text3 = "amb_area_int_default_office_medium";
				break;
			case "corridor":
				text3 = "amb_area_int_default_corridors";
				break;
			case "stairs":
			case "stairwell":
				text3 = "amb_area_int_default_staircase";
				break;
			case "lift":
				text3 = "amb_area_int_default_elevator";
				break;
			default:
				text3 = null;
				break;
			}
			text2 = text3;
		}
		return text2 ?? t;
	}

	private static ElementProperties ElementFromJson(JsonElement j, ElementProperties p)
	{
		if (PopulationRules.IsPopulation(p.Kind))
		{
			p = PopulationFromJson(j, p);
		}
		float? num;
		if (p.Kind == ElementKind.ReflectionProbe)
		{
			JsonElement c = (j.TryGetProperty("probe", out var value) ? value : j);
			ReflectionProbeSettings reflectionProbeSettings = p.Probe ?? new ReflectionProbeSettings();
			if (c.TryGetProperty("edge_scale", out var value2))
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					EdgeScale = V3(value2)
				};
			}
			string text = Str(c, "ambient_mode");
			if (text != null)
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					AmbientMode = text
				};
			}
			string text2 = Str(c, "neighbor_mode");
			if (text2 != null)
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					NeighborMode = text2
				};
			}
			num = OptFloat(c, "emissive_scale");
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				reflectionProbeSettings = reflectionProbeSettings with
				{
					EmissiveScale = valueOrDefault
				};
			}
			num = OptFloat(c, "streaming_distance");
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				reflectionProbeSettings = reflectionProbeSettings with
				{
					StreamingDistance = valueOrDefault2
				};
			}
			if (c.TryGetProperty("priority", out var value3))
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					Priority = value3.GetInt32()
				};
			}
			if (c.TryGetProperty("all_in_shadow", out var value4))
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					AllInShadow = value4.GetBoolean()
				};
			}
			if (c.TryGetProperty("light_channels", out var value5))
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					LightChannels = value5.GetUInt32()
				};
			}
			if (c.TryGetProperty("volume_channels", out var value6))
			{
				reflectionProbeSettings = reflectionProbeSettings with
				{
					VolumeChannels = value6.GetUInt32()
				};
			}
			p = p with
			{
				Probe = reflectionProbeSettings
			};
		}
		string text3 = Str(j, "light_type");
		if (text3 != null)
		{
			p = p with
			{
				LightType = Enum.Parse<LightKind>(text3, ignoreCase: true)
			};
		}
		if (j.TryGetProperty("color", out var value7) && value7.ValueKind == JsonValueKind.Array)
		{
			p = p with
			{
				Color = V3(value7),
				Temperature = (j.TryGetProperty("temperature", out var _) ? p.Temperature : (-1f))
			};
		}
		num = OptFloat(j, "temperature");
		if (num.HasValue)
		{
			float valueOrDefault3 = num.GetValueOrDefault();
			p = p with
			{
				Temperature = valueOrDefault3
			};
		}
		num = OptFloat(j, "intensity");
		if (num.HasValue)
		{
			float valueOrDefault4 = num.GetValueOrDefault();
			p = p with
			{
				Intensity = valueOrDefault4
			};
		}
		num = OptFloat(j, "radius");
		if (num.HasValue)
		{
			float valueOrDefault5 = num.GetValueOrDefault();
			p = p with
			{
				Radius = valueOrDefault5
			};
		}
		num = OptFloat(j, "inner_angle");
		if (num.HasValue)
		{
			float valueOrDefault6 = num.GetValueOrDefault();
			p = p with
			{
				InnerAngle = valueOrDefault6
			};
		}
		num = OptFloat(j, "outer_angle");
		if (num.HasValue)
		{
			float valueOrDefault7 = num.GetValueOrDefault();
			p = p with
			{
				OuterAngle = valueOrDefault7
			};
		}
		bool flag = j.TryGetProperty("shadows", out var value9);
		if (flag)
		{
			JsonValueKind valueKind = value9.ValueKind;
			bool flag2 = valueKind - 5 <= JsonValueKind.Object;
			flag = flag2;
		}
		if (flag)
		{
			p = p with
			{
				Shadows = value9.GetBoolean()
			};
		}
		string text4 = Str(j, "resource");
		if (text4 != null)
		{
			p = p with
			{
				Resource = text4.Replace('/', '\\')
			};
		}
		string text5 = Str(j, "appearance");
		if (text5 != null)
		{
			p = p with
			{
				Appearance = text5
			};
		}
		num = OptFloat(j, "alpha");
		if (num.HasValue)
		{
			float valueOrDefault8 = num.GetValueOrDefault();
			p = p with
			{
				Alpha = valueOrDefault8
			};
		}
		string text6 = Str(j, "occluder_type");
		if (text6 != null)
		{
			p = p with
			{
				OccluderType = text6
			};
		}
		if (j.TryGetProperty("autohide", out var value10) && value10.ValueKind == JsonValueKind.Number)
		{
			p = p with
			{
				AutohideScale = value10.GetInt32()
			};
		}
		if (j.TryGetProperty("door", out var value11) && value11.ValueKind == JsonValueKind.Object)
		{
			DoorSettings doorSettings = p.Door ?? new DoorSettings();
			string text7 = Str(value11, "type");
			if (text7 != null)
			{
				doorSettings = doorSettings with
				{
					DoorType = text7
				};
			}
			string text8 = Str(value11, "state");
			if (text8 != null)
			{
				doorSettings = doorSettings with
				{
					InitialState = text8
				};
			}
			string text9 = Str(value11, "opening");
			if (text9 != null)
			{
				doorSettings = doorSettings with
				{
					Opening = text9
				};
			}
			num = OptFloat(value11, "close_delay");
			if (num.HasValue)
			{
				float valueOrDefault9 = num.GetValueOrDefault();
				doorSettings = doorSettings with
				{
					CloseDelay = valueOrDefault9
				};
			}
			flag = value11.TryGetProperty("auto_close", out var value12);
			if (flag)
			{
				JsonValueKind valueKind = value12.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (flag)
			{
				doorSettings = doorSettings with
				{
					ClosesAutomatically = value12.GetBoolean()
				};
			}
			num = OptFloat(value11, "speed");
			if (num.HasValue)
			{
				float valueOrDefault10 = num.GetValueOrDefault();
				doorSettings = doorSettings with
				{
					OpeningSpeed = valueOrDefault10
				};
			}
			flag = value11.TryGetProperty("player_can_toggle_lock", out var value13);
			if (flag)
			{
				JsonValueKind valueKind = value13.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (flag)
			{
				doorSettings = doorSettings with
				{
					PlayerCanToggleLock = value13.GetBoolean()
				};
			}
			p = p with
			{
				Door = doorSettings
			};
		}
		if (p.Kind == ElementKind.Interior)
		{
			InteriorSettings interiorSettings = p.Interior ?? new InteriorSettings();
			JsonElement jsonElement = ((j.TryGetProperty("interior", out var value14) && value14.ValueKind == JsonValueKind.Object) ? value14 : j);
			bool? flag3 = Flag(jsonElement, "sound");
			if (flag3.HasValue)
			{
				bool valueOrDefault11 = flag3 == true;
				interiorSettings = interiorSettings with
				{
					Sound = valueOrDefault11
				};
			}
			string text10 = Str(jsonElement, "preset");
			if (text10 != null)
			{
				interiorSettings = interiorSettings with
				{
					Preset = InteriorPresetId(text10)
				};
			}
			string text11 = Str(jsonElement, "room_tone");
			if (text11 != null)
			{
				interiorSettings = interiorSettings with
				{
					RoomTone = text11.Trim()
				};
			}
			string text12 = Str(jsonElement, "reverb");
			if (text12 != null)
			{
				interiorSettings = interiorSettings with
				{
					Reverb = text12.Trim()
				};
			}
			num = OptFloat(jsonElement, "isolation");
			if (num.HasValue)
			{
				float valueOrDefault12 = num.GetValueOrDefault();
				interiorSettings = interiorSettings with
				{
					Isolation = valueOrDefault12
				};
			}
			if (jsonElement.TryGetProperty("priority", out var value15) && value15.ValueKind == JsonValueKind.Number)
			{
				interiorSettings = interiorSettings with
				{
					Priority = value15.GetInt32()
				};
			}
			flag3 = Flag(jsonElement, "air");
			if (flag3.HasValue)
			{
				bool valueOrDefault13 = flag3 == true;
				interiorSettings = interiorSettings with
				{
					Air = valueOrDefault13
				};
			}
			num = OptFloat(jsonElement, "fog_density");
			if (num.HasValue)
			{
				float valueOrDefault14 = num.GetValueOrDefault();
				interiorSettings = interiorSettings with
				{
					FogDensity = valueOrDefault14
				};
			}
			flag3 = Flag(jsonElement, "interior");
			if (flag3.HasValue)
			{
				bool valueOrDefault15 = flag3 == true;
				interiorSettings = interiorSettings with
				{
					Interior = valueOrDefault15
				};
			}
			else
			{
				flag3 = Flag(jsonElement, "interior_flag");
				if (flag3.HasValue)
				{
					bool valueOrDefault16 = flag3 == true;
					interiorSettings = interiorSettings with
					{
						Interior = valueOrDefault16
					};
				}
			}
			p = p with
			{
				Interior = interiorSettings
			};
		}
		if (p.Kind == ElementKind.Zone)
		{
			p = p with
			{
				Zone = ZoneFromJson((j.TryGetProperty("zone", out var value16) && value16.ValueKind == JsonValueKind.Object) ? value16 : j, p.Zone ?? new ZoneSettings())
			};
		}
		SoundSettings soundSettings = p.Audio;
		if ((object)soundSettings != null)
		{
			num = OptFloat(j, "volume");
			if (num.HasValue)
			{
				float valueOrDefault17 = num.GetValueOrDefault();
				soundSettings = soundSettings with
				{
					Volume = valueOrDefault17
				};
			}
			num = OptFloat(j, "min_distance");
			if (num.HasValue)
			{
				float valueOrDefault18 = num.GetValueOrDefault();
				soundSettings = soundSettings with
				{
					MinDistance = valueOrDefault18
				};
			}
			string text13 = Str(j, "playback");
			if (text13 != null)
			{
				SoundSettings soundSettings2 = soundSettings with { };
				SoundSettings soundSettings3 = soundSettings2;
				string text14 = text13.ToLowerInvariant();
				flag = ((text14 == "interval" || text14 == "repeat") ? true : false);
				soundSettings3.Playback = (flag ? SoundPlayback.Interval : SoundPlayback.Loop);
				soundSettings = soundSettings2;
			}
			if (j.TryGetProperty("pause", out var value17) && value17.ValueKind == JsonValueKind.Array && value17.GetArrayLength() == 2)
			{
				soundSettings = soundSettings with
				{
					IntervalMin = value17[0].GetSingle(),
					IntervalMax = value17[1].GetSingle(),
					Playback = SoundPlayback.Interval
				};
			}
			flag = j.TryGetProperty("synced", out var value18);
			if (flag)
			{
				JsonValueKind valueKind = value18.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			if (flag)
			{
				soundSettings = soundSettings with
				{
					Synced = value18.GetBoolean()
				};
			}
			p = p with
			{
				Audio = soundSettings
			};
		}
		return p;
		static bool? Flag(JsonElement e, string name)
		{
			bool flag4 = e.TryGetProperty(name, out var value19);
			if (flag4)
			{
				JsonValueKind valueKind2 = value19.ValueKind;
				bool flag5 = valueKind2 - 5 <= JsonValueKind.Object;
				flag4 = flag5;
			}
			if (!flag4)
			{
				return null;
			}
			return value19.GetBoolean();
		}
	}

	private static ZoneSettings ZoneFromJson(JsonElement j, ZoneSettings z)
	{
		object obj = Str(j, "zone_kind");
		if (obj == null)
		{
			string text = Str(j, "kind");
			obj = ((text != null && !text.Equals("zone", StringComparison.OrdinalIgnoreCase)) ? text : null);
		}
		string text2 = (string)obj;
		if (text2 != null)
		{
			ZoneSettings zoneSettings = z with { };
			ZoneSettings zoneSettings2 = zoneSettings;
			ZoneKind kind;
			switch (text2.ToLowerInvariant().Replace("-", "_"))
			{
			case "security":
				kind = ZoneKind.Security;
				break;
			case "police_free":
			case "policefree":
				kind = ZoneKind.PoliceFree;
				break;
			case "rules":
				kind = ZoneKind.Rules;
				break;
			default:
				throw new InvalidDataException("A zone's kind is rules, security or police_free.");
			}
			zoneSettings2.Kind = kind;
			z = zoneSettings;
		}
		if (j.TryGetProperty("restrictions", out var value) && value.ValueKind == JsonValueKind.Array)
		{
			z = z with
			{
				Restrictions = ImmutableCollectionsMarshal.AsImmutableArray((from x in value.EnumerateArray()
					select ZoneSettings.RestrictionId(x.GetString() ?? "") into x
					where x.Length > "GameplayRestriction.".Length || x.Contains('.')
					select x).ToArray())
			};
		}
		bool? flag = Flag(j, "force_walk");
		if (flag.HasValue)
		{
			bool valueOrDefault = flag == true;
			z = z with
			{
				ForceWalk = valueOrDefault
			};
		}
		flag = Flag(j, "interior");
		if (flag.HasValue)
		{
			bool valueOrDefault2 = flag == true;
			z = z with
			{
				Interior = valueOrDefault2
			};
		}
		if (j.TryGetProperty("vehicles", out var value2))
		{
			JsonValueKind valueKind = value2.ValueKind;
			if (valueKind - 6 <= JsonValueKind.Object)
			{
				z = z with
				{
					Vehicles = null
				};
			}
			else
			{
				ZoneVehicles zoneVehicles = z.Vehicles ?? new ZoneVehicles();
				if (value2.ValueKind == JsonValueKind.Object)
				{
					float? num = OptFloat(value2, "speed_limit");
					if (num.HasValue)
					{
						float valueOrDefault3 = num.GetValueOrDefault();
						zoneVehicles = zoneVehicles with
						{
							SpeedLimit = valueOrDefault3
						};
					}
					flag = Flag(value2, "dismount");
					if (flag.HasValue)
					{
						bool valueOrDefault4 = flag == true;
						zoneVehicles = zoneVehicles with
						{
							Dismount = valueOrDefault4
						};
					}
					flag = Flag(value2, "summoning");
					if (flag.HasValue)
					{
						bool valueOrDefault5 = flag == true;
						zoneVehicles = zoneVehicles with
						{
							Summoning = valueOrDefault5
						};
					}
					flag = Flag(value2, "no_traffic");
					if (flag.HasValue)
					{
						bool valueOrDefault6 = flag == true;
						zoneVehicles = zoneVehicles with
						{
							NoTraffic = valueOrDefault6
						};
					}
				}
				z = z with
				{
					Vehicles = zoneVehicles
				};
			}
		}
		string text3 = Str(j, "police");
		if (text3 != null)
		{
			ZoneSettings zoneSettings2 = z with { };
			ZoneSettings zoneSettings = zoneSettings2;
			ZonePolice police;
			switch (text3.ToLowerInvariant())
			{
			case "clear":
			case "forget":
				police = ZonePolice.Clear;
				break;
			case "calm":
			case "deescalate":
			case "deescalation":
				police = ZonePolice.Deescalate;
				break;
			case "none":
			case "":
				police = ZonePolice.None;
				break;
			default:
				throw new InvalidDataException("police is none, deescalate or clear.");
			}
			zoneSettings.Police = police;
			z = zoneSettings2;
		}
		string text4 = Str(j, "police_when");
		if (text4 != null)
		{
			ZoneSettings zoneSettings = z with { };
			ZoneSettings zoneSettings2 = zoneSettings;
			ZonePoliceWhen policeWhen;
			switch (text4.ToLowerInvariant())
			{
			case "on_foot":
			case "onfoot":
				policeWhen = ZonePoliceWhen.OnFoot;
				break;
			case "in_vehicle":
			case "invehicle":
				policeWhen = ZonePoliceWhen.InVehicle;
				break;
			default:
				policeWhen = ZonePoliceWhen.Always;
				break;
			}
			zoneSettings2.PoliceWhen = policeWhen;
			z = zoneSettings;
		}
		string text5 = Str(j, "security");
		if (text5 != null)
		{
			z = z with
			{
				Security = Enum.Parse<SecurityAreaKind>(text5, ignoreCase: true)
			};
		}
		if (j.TryGetProperty("access_level", out var value3))
		{
			z = z with
			{
				AccessLevel = ((value3.ValueKind == JsonValueKind.Number) ? value3.GetInt32() : Math.Max(0, ZoneSettings.AccessLevels.IndexOf((value3.GetString() ?? "").ToUpperInvariant())))
			};
		}
		flag = Flag(j, "enabled");
		if (flag.HasValue)
		{
			bool valueOrDefault7 = flag == true;
			z = z with
			{
				Enabled = valueOrDefault7
			};
		}
		if (j.TryGetProperty("outline", out var value4) && value4.ValueKind == JsonValueKind.Array)
		{
			z = z with
			{
				Outline = ImmutableCollectionsMarshal.AsImmutableArray((from pt in value4.EnumerateArray()
					select new Vector3(pt[0].GetSingle(), pt[1].GetSingle(), (pt.GetArrayLength() > 2) ? pt[2].GetSingle() : 0f)).ToArray()),
				Height = (OptFloat(j, "height") ?? (z.IsBox ? 4f : z.Height))
			};
		}
		else
		{
			float? num = OptFloat(j, "height");
			if (num.HasValue)
			{
				float valueOrDefault8 = num.GetValueOrDefault();
				if (!z.IsBox)
				{
					z = z with
					{
						Height = valueOrDefault8
					};
				}
			}
		}
		if (Flag(j, "box") == true)
		{
			z = z with
			{
				Outline = ZoneSettings.Box,
				Height = 1f
			};
		}
		return z;
		static bool? Flag(JsonElement e, string name)
		{
			bool flag2 = e.TryGetProperty(name, out var value5);
			if (flag2)
			{
				JsonValueKind valueKind2 = value5.ValueKind;
				bool flag3 = valueKind2 - 5 <= JsonValueKind.Object;
				flag2 = flag3;
			}
			if (!flag2)
			{
				return null;
			}
			return value5.GetBoolean();
		}
	}

	private static CollisionShape ShapeFromJson(JsonElement j, string preset, string material, bool turned = true)
	{
		CollisionShapeKind collisionShapeKind = Enum.Parse<CollisionShapeKind>(j.GetProperty("kind").GetString(), ignoreCase: true);
		Vector3 vector = OptV3(j, "offset") ?? Vector3.Zero;
		Quaternion quaternion = ((!turned) ? Quaternion.Identity : (Rotation(j) ?? Quaternion.Identity));
		CollisionShape collisionShape;
		switch (collisionShapeKind)
		{
		case CollisionShapeKind.Box:
			collisionShape = new CollisionShape(collisionShapeKind, vector, quaternion, (OptV3(j, "size") ?? Vector3.One) / 2f);
			break;
		case CollisionShapeKind.Sphere:
			collisionShape = new CollisionShape(collisionShapeKind, vector, quaternion, new Vector3(Float(j, "radius", 0.5f), 0f, 0f));
			break;
		case CollisionShapeKind.Capsule:
		{
			CollisionShapeKind kind = collisionShapeKind;
			Vector3 position = vector;
			string text = Str(j, "axis") ?? "z";
			Quaternion rotation;
			if (text == "x")
			{
				rotation = quaternion;
			}
			else
			{
				rotation = ((!(text == "y")) ? (quaternion * Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)Math.PI / 2f)) : (quaternion * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)Math.PI / 2f)));
			}
			collisionShape = new CollisionShape(kind, position, rotation, new Vector3(Float(j, "radius", 0.4f), Float(j, "length", 1.2f) / 2f, 0f));
			break;
		}
		default:
			throw new InvalidDataException("Collision shapes added by hand are box, sphere or capsule.");
		}
		return collisionShape with
		{
			Preset = (Str(j, "preset") ?? preset),
			Material = (Str(j, "material") ?? material)
		};
	}

	private object AddCollisions(StudioSession s, JsonElement c)
	{
		JsonElement[] array = c.GetProperty("items").EnumerateArray().ToArray();
		if (array.Length == 0 || array.Length > 2000)
		{
			throw new InvalidDataException($"Add 1 to {2000} collisions per call.");
		}
		List<AuthoredCollision> collisions = BuildCollisions(array);
		IReadOnlyList<string> ids = s.AddBatch(Array.Empty<AuthoredPlacement>(), Array.Empty<AuthoredElement>(), collisions, (array.Length == 1) ? "Add collision" : $"Add {array.Length} collisions", !c.TryGetProperty("select", out var value) || value.GetBoolean()) ?? throw new InvalidOperationException(s.Error);
		return new
		{
			ok = true,
			ids = ids,
			presets = CollisionPresets.Presets
		};
	}

	private static List<AuthoredCollision> BuildCollisions(JsonElement[] items)
	{
		List<AuthoredCollision> list = new List<AuthoredCollision>();
		for (int i = 0; i < items.Length; i++)
		{
			JsonElement jsonElement = items[i];
			string preset = Str(jsonElement, "preset") ?? "World Static";
			string material = Str(jsonElement, "material") ?? "concrete.physmat";
			ImmutableArray<CollisionShape> shapes = (jsonElement.TryGetProperty("shapes", out var value) ? (from x in value.EnumerateArray()
				select ShapeFromJson(x, preset, material)).ToImmutableArray() : ImmutableCollectionsMarshal.AsImmutableArray(new CollisionShape[1] { ShapeFromJson(jsonElement, preset, material, turned: false) }));
			PlacementTransform transform = new PlacementTransform(V3(jsonElement.GetProperty("position")), Rotation(jsonElement) ?? Quaternion.Identity, Scale(jsonElement) ?? Vector3.One);
			list.Add(new AuthoredCollision(AuthoredCollision.NewId(), Str(jsonElement, "name") ?? "Collision", transform, shapes)
			{
				AttachedTo = Str(jsonElement, "attach_to")
			});
		}
		return list;
	}

	private object EditCollision(StudioSession s, JsonElement c)
	{
		string text = c.GetProperty("id").GetString();
		AuthoredCollision authoredCollision = s.Document.Project.Changes.Collisions.GetValueOrDefault(text) ?? throw new InvalidOperationException("Not a project collision: " + text + " (game collision: collision_game make_editable first).");
		string preset = Str(c, "preset") ?? authoredCollision.Shapes[0].Preset;
		string material = Str(c, "material") ?? authoredCollision.Shapes[0].Material;
		ImmutableArray<CollisionShape> shapes = (c.TryGetProperty("shapes", out var value) ? (from x in value.EnumerateArray()
			select ShapeFromJson(x, preset, material)).ToImmutableArray() : authoredCollision.Shapes.Select((CollisionShape x) => x with
		{
			Preset = (Str(c, "preset") ?? x.Preset),
			Material = (Str(c, "material") ?? x.Material)
		}).ToImmutableArray());
		AuthoredCollision collision = authoredCollision with
		{
			Shapes = shapes,
			Name = (Str(c, "name") ?? authoredCollision.Name),
			AttachedTo = (c.TryGetProperty("attach_to", out var value2) ? value2.GetString() : authoredCollision.AttachedTo)
		};
		bool ok = s.UpdateCollision(collision);
		string error = s.Error;
		ScenePlacement scenePlacement = s.Document.TryGetObject(text);
		return new
		{
			ok = ok,
			error = error,
			@object = (((object)scenePlacement != null) ? Info(s, scenePlacement, detail: true) : null)
		};
	}

	private object Transform(StudioSession s, JsonElement c)
	{
		Dictionary<string, PlacementTransform> dictionary = new Dictionary<string, PlacementTransform>(StringComparer.Ordinal);
		PlacementTransform value2;
		if (c.TryGetProperty("items", out var value))
		{
			foreach (JsonElement item in value.EnumerateArray())
			{
				string text = item.GetProperty("id").GetString();
				PlacementTransform placementTransform = (s.Document.TryGetObject(text) ?? throw new InvalidOperationException("No such object: " + text)).Transform;
				Vector3? vector = OptV3(item, "position");
				if (vector.HasValue)
				{
					Vector3 valueOrDefault = vector.GetValueOrDefault();
					value2 = placementTransform with
					{
						Position = valueOrDefault
					};
					placementTransform = value2;
				}
				vector = OptV3(item, "offset");
				if (vector.HasValue)
				{
					Vector3 valueOrDefault2 = vector.GetValueOrDefault();
					value2 = placementTransform with
					{
						Position = placementTransform.Position + valueOrDefault2
					};
					placementTransform = value2;
				}
				Quaternion? quaternion = Rotation(item);
				if (quaternion.HasValue)
				{
					Quaternion valueOrDefault3 = quaternion.GetValueOrDefault();
					value2 = placementTransform with
					{
						Rotation = valueOrDefault3
					};
					placementTransform = value2;
				}
				float? num = OptFloat(item, "rotate_yaw");
				if (num.HasValue)
				{
					float valueOrDefault4 = num.GetValueOrDefault();
					value2 = placementTransform with
					{
						Rotation = Quaternion.Normalize(new EulerAngles(valueOrDefault4, 0f, 0f).ToQuaternion() * placementTransform.Rotation)
					};
					placementTransform = value2;
				}
				vector = Scale(item);
				if (vector.HasValue)
				{
					Vector3 valueOrDefault5 = vector.GetValueOrDefault();
					value2 = placementTransform with
					{
						Scale = valueOrDefault5
					};
					placementTransform = value2;
				}
				dictionary[text] = placementTransform;
			}
		}
		string[] array = Ids(c, "ids").ToArray();
		if (array.Length != 0)
		{
			ScenePlacement[] array2 = array.Select(s.Document.TryGetObject).OfType<ScenePlacement>().ToArray();
			Vector3 vector2 = OptV3(c, "pivot") ?? (array2.Aggregate(Vector3.Zero, (Vector3 a, ScenePlacement o) => a + o.Transform.Position) / Math.Max(1, array2.Length));
			Vector3 vector3 = OptV3(c, "offset") ?? Vector3.Zero;
			float valueOrDefault6 = OptFloat(c, "rotate_yaw").GetValueOrDefault();
			float num2 = OptFloat(c, "scale_factor") ?? 1f;
			Quaternion quaternion2 = new EulerAngles(valueOrDefault6, 0f, 0f).ToQuaternion();
			ScenePlacement[] array3 = array2;
			foreach (ScenePlacement scenePlacement in array3)
			{
				PlacementTransform transform = scenePlacement.Transform;
				Vector3 vector4 = Vector3.Transform(transform.Position - vector2, quaternion2) * num2;
				value2 = (dictionary[scenePlacement.Id] = transform with
				{
					Position = vector2 + vector4 + vector3,
					Rotation = ((valueOrDefault6 != 0f) ? Quaternion.Normalize(quaternion2 * transform.Rotation) : transform.Rotation),
					Scale = transform.Scale * num2
				});
			}
		}
		if (c.TryGetProperty("snap_to_ground", out var value3) && value3.GetBoolean())
		{
			HashSet<string> ignore = dictionary.Keys.ToHashSet(StringComparer.Ordinal);
			KeyValuePair<string, PlacementTransform>[] array4 = dictionary.ToArray();
			foreach (KeyValuePair<string, PlacementTransform> keyValuePair in array4)
			{
				keyValuePair.Deconstruct(out var key, out value2);
				string text2 = key;
				PlacementTransform placementTransform3 = value2;
				ScenePlacement scenePlacement2 = s.Document.TryGetObject(text2);
				Bounds3? bounds = s.GameBounds(scenePlacement2);
				float num4;
				if (bounds.HasValue)
				{
					float z = bounds.GetValueOrDefault().Min.Z;
					value2 = scenePlacement2.Transform;
					num4 = z - value2.Position.Z;
				}
				else
				{
					num4 = 0f;
				}
				float num5 = num4;
				Vector3 position = placementTransform3.Position;
				position.Z = placementTransform3.Position.Z + num5;
				(float, string)? tuple = s.GroundBelow(position, 1.5f, 200f, ignore);
				if (tuple.HasValue)
				{
					(float, string) valueOrDefault7 = tuple.GetValueOrDefault();
					value2 = placementTransform3;
					position = placementTransform3.Position;
					position.Z = valueOrDefault7.Item1 - num5;
					value2.Position = position;
					dictionary[text2] = value2;
				}
			}
		}
		bool flag = s.TransformBatch(dictionary);
		return new
		{
			ok = flag,
			moved = (flag ? dictionary.Count : 0),
			error = s.Error,
			objects = (from o in dictionary.Keys.Take(40).Select(s.Document.TryGetObject).OfType<ScenePlacement>()
				select new
				{
					id = o.Id,
					position = A(o.Transform.Position),
					rotation = Euler(o.Transform.Rotation),
					scale = A(o.Transform.Scale)
				}).ToArray()
		};
	}

	public Automation(string name, MainWindow window, BridgeActivity activity)
	{
		Automation automation = this;
		_window = window;
		_activity = activity;
		_name = name;
		Task.Run(async () =>
		{
			while (!automation._stop.IsCancellationRequested)
			{
				NamedPipeServerStream namedPipeServerStream;
				try
				{
					namedPipeServerStream = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
					automation._activity.SetState(BridgeActivity.BridgeState.Waiting, name);
					try
					{
						await Task.Delay(3000, automation._stop.Token);
					}
					catch (OperationCanceledException)
					{
						break;
					}
					continue;
				}
				automation._activity.SetState(BridgeActivity.BridgeState.Listening, name);
				try
				{
					using NamedPipeServerStream pipe = namedPipeServerStream;
					await pipe.WaitForConnectionAsync(automation._stop.Token);
					using (StreamReader reader = new StreamReader(pipe, null, detectEncodingFromByteOrderMarks: true, -1, leaveOpen: true))
					{
						using StreamWriter writer = new StreamWriter(pipe, null, -1, leaveOpen: true)
						{
							AutoFlush = true
						};
						string line = await reader.ReadLineAsync(automation._stop.Token);
						if (line == null)
						{
							goto end_IL_021f;
						}
						TaskCompletionSource<string> reply = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
						automation._window.DispatcherQueue.TryEnqueue(async () =>
						{
							Stopwatch watch = Stopwatch.StartNew();
							string op = "?";
							string client = "script";
							try
							{
								JsonElement command = JsonDocument.Parse(line).RootElement;
								if (command.TryGetProperty("op", out var value) && value.ValueKind == JsonValueKind.String)
								{
									op = value.GetString();
								}
								if (command.TryGetProperty("client", out var value2) && value2.ValueKind == JsonValueKind.String)
								{
									client = value2.GetString();
								}
								automation._client = client;
								automation._window.Controller?.Ai.Begin(client, op);
								ViewportController held = automation._window.Controller;
								held?.HoldKeeper();
								object value3;
								try
								{
									value3 = await automation.Execute(command);
								}
								finally
								{
									held?.ReleaseKeeper();
									automation._window.Controller?.Ai.End(op);
								}
								string text = JsonSerializer.Serialize(value3, Options);
								string text2 = null;
								if (text.StartsWith("{\"ok\":false", StringComparison.Ordinal))
								{
									try
									{
										text2 = (JsonDocument.Parse(text).RootElement.TryGetProperty("error", out var value4) ? value4.ToString() : "failed");
									}
									catch (JsonException)
									{
										text2 = "failed";
									}
								}
								automation._activity.Record(client, op, watch.Elapsed.TotalMilliseconds, text2 == null, text2);
								if (text2 == null)
								{
									try
									{
										automation.ShowEdit(op, command, text);
									}
									catch (Exception ex6) when ((ex6 is JsonException || ex6 is InvalidOperationException || ex6 is KeyNotFoundException) ? true : false)
									{
									}
								}
								reply.SetResult(text);
							}
							catch (Exception ex7)
							{
								automation._activity.Record(client, op, watch.Elapsed.TotalMilliseconds, ok: false, ex7.Message);
								reply.SetResult(JsonSerializer.Serialize(new
								{
									ok = false,
									error = ex7.Message
								}));
							}
						});
						StreamWriter streamWriter = writer;
						await streamWriter.WriteLineAsync(await reply.Task);
						goto end_IL_0160;
						end_IL_021f:;
					}
					end_IL_0160:;
				}
				catch (OperationCanceledException)
				{
					break;
				}
				catch (IOException)
				{
				}
			}
			automation._activity.SetState(BridgeActivity.BridgeState.Stopped, name);
		});
	}

	private async Task<object> Execute(JsonElement c)
	{
		ViewportController v = _window.Controller ?? throw new InvalidOperationException("Viewport not ready.");
		StudioSession s = v.Session;
		JsonElement value = c.GetProperty("op");
		string text = value.GetString();
		if (text.StartsWith("api.", StringComparison.Ordinal))
		{
			return await ExecuteApi(text, c, v);
		}
		switch (text)
		{
		case "status":
		{
			Vector3 vector2 = Coordinates.ViewToGame(s.Camera.Eye);
			return new
			{
				ok = true,
				status = s.Status,
				error = s.Error,
				busy = s.Busy,
				indexed = (s.Index != null),
				fps = v.FramesPerSecond,
				frameMs = v.FrameMilliseconds,
				eye = new float[3] { vector2.X, vector2.Y, vector2.Z },
				yaw = s.Camera.Yaw,
				pitch = s.Camera.Pitch,
				fov = s.Camera.FieldOfView,
				splash = App.SplashState,
				splashLogos = App.SplashLogos,
				selected = s.SelectedId,
				tool = v.Tool.ToString(),
				navigation = v.Navigation.ToString(),
				visible = v.Renderer.VisiblePlacements,
				draws = v.Renderer.DrawCalls,
				lightGradients = v.Renderer.LightGradientDraws,
				uploads = v.Renderer.PendingWorldUploads,
				metrics = s.StreamMetrics,
				objects = s.Document.Objects().Count(),
				gizmo = new { v.GizmoActive, v.OverlayVertices, v.GizmoHot },
				gc = new
				{
					pauseMs = GC.GetTotalPauseDuration().TotalMilliseconds,
					gen0 = GC.CollectionCount(0),
					gen1 = GC.CollectionCount(1),
					gen2 = GC.CollectionCount(2),
					heapMb = GC.GetTotalMemory(forceFullCollection: false) >> 20,
					maxFrameMs = v.MaxFrameMilliseconds
				},
				dirty = s.Document.IsDirty,
				cacheHits = s.CacheHits,
				timings = new
				{
					plan = s.PlanMilliseconds,
					advance = s.AdvanceMilliseconds,
					attach = s.AttachMilliseconds,
					publish = s.PublishMilliseconds,
					NavigateMilliseconds = v.NavigateMilliseconds,
					TickMilliseconds = v.TickMilliseconds,
					UploadMilliseconds = v.UploadMilliseconds,
					SceneMilliseconds = v.SceneMilliseconds,
					OverlayMilliseconds = v.OverlayMilliseconds,
					PresentMilliseconds = v.PresentMilliseconds
				}
			};
		}
		case "open-game":
			await _window.OpenGame(c.GetProperty("path").GetString());
			break;
		case "goto":
		{
			if (c.TryGetProperty("fov", out var value41))
			{
				s.Camera.FieldOfView = value41.GetSingle();
			}
			s.GoTo(new CameraBookmark("Automation", F("x"), F("y"), F("z"), c.TryGetProperty("yaw", out var value42) ? value42.GetSingle() : s.Camera.Yaw, c.TryGetProperty("pitch", out var value43) ? value43.GetSingle() : s.Camera.Pitch));
			break;
		}
		case "wheel":
		{
			v.Wheel(c.GetProperty("delta").GetInt32(), c.TryGetProperty("ctrl", out var value146) && value146.GetBoolean());
			return new
			{
				ok = true,
				fov = s.Camera.FieldOfView,
				speed = v.FlySpeed
			};
		}
		case "tab":
			_window.ShowTab(c.GetProperty("name").GetString());
			break;
		case "menus":
		{
			bool opened = true;
			if (c.TryGetProperty("close", out var value151) && value151.GetBoolean())
			{
				await _window.OpenMenuAsync(null, null);
			}
			else
			{
				string text12 = Str(c, "open");
				if (text12 != null)
				{
					opened = await _window.OpenMenuAsync(text12, Str(c, "sub"));
				}
			}
			JsonElement value152;
			return new
			{
				ok = opened,
				menus = _window.MenuTree(),
				windows = ((c.TryGetProperty("windows", out value152) && value152.GetBoolean()) ? ProcessWindows() : null)
			};
		}
		case "add-category":
			_window.ShowAddCategory(c.GetProperty("name").GetString());
			break;
		case "shortcuts":
			_window.ShowShortcutsForAutomation(Str(c, "section"), Str(c, "search"));
			break;
		case "import-dialog":
			_window.ImportWorld(c.GetProperty("path").GetString());
			break;
		case "radial":
		{
			JsonElement value103;
			return _window.RadialAutomation(Str(c, "action") ?? "state", (!c.TryGetProperty("at", out value103)) ? null : new double[2]
			{
				value103[0].GetDouble(),
				value103[1].GetDouble()
			}, Str(c, "category"), Str(c, "item"));
		}
		case "material-picker":
		{
			int num2 = _window.OpenMaterialPicker(c.GetProperty("index").GetInt32(), Str(c, "query"), Str(c, "filter"));
			string chosen = ((num2 >= 0 && c.TryGetProperty("choose", out var value69)) ? _window.ChooseInMaterialPicker(value69.GetInt32()) : null);
			return new
			{
				ok = (num2 >= 0),
				spheres = num2,
				chosen = chosen
			};
		}
		case "inspector-scroll":
		{
			_window.ScrollInspector(c.TryGetProperty("offset", out var value133) ? value133.GetDouble() : 0.0);
			break;
		}
		case "account":
			return await _window.AccountUi(Str(c, "action") ?? "state");
		case "collab":
			return await _window.CollabUi(c);
		case "cloud":
		{
			MainWindow window3 = _window;
			string? action = Str(c, "action") ?? "state";
			string? note = Str(c, "note");
			string text4 = Str(c, "project");
			JsonElement value44;
			return await window3.CloudUi(action, note, (text4 != null) ? new Guid?(Guid.Parse(text4)) : ((Guid?)null), c.TryGetProperty("version", out value44) ? new int?(value44.GetInt32()) : ((int?)null));
		}
		case "toolbar":
			_window.SetToolbarVertical(c.GetProperty("vertical").GetBoolean());
			break;
		case "tool":
			_window.SetTool(Enum.Parse<EditorTool>(c.GetProperty("name").GetString(), ignoreCase: true));
			break;
		case "navigation":
			_window.SetNavigation(Enum.Parse<NavigationMode>(c.GetProperty("name").GetString(), ignoreCase: true));
			break;
		case "preflight":
		{
			if (c.TryGetProperty("city", out value))
			{
				s.PrepareWholeCity();
			}
			if (c.TryGetProperty("enabled", out var value116))
			{
				s.Settings.Preflight = value116.GetBoolean();
				if (!s.Settings.Preflight)
				{
					s.Preflight.Stop();
				}
			}
			return new
			{
				ok = true,
				running = s.Preflight.Running,
				completed = s.Preflight.Completed,
				phase = s.Preflight.Phase,
				sectorsDone = s.Preflight.SectorsDone,
				sectorsTotal = s.Preflight.SectorsTotal,
				meshesSeen = s.Preflight.MeshesSeen,
				meshesConverted = s.Preflight.MeshesConverted,
				error = s.Preflight.Error,
				center = new float[3]
				{
					s.Preflight.Center.X,
					s.Preflight.Center.Y,
					s.Preflight.Center.Z
				},
				radius = s.Preflight.Radius
			};
		}
		case "profile":
		{
			double framesPerSecond = v.FramesPerSecond;
			int visiblePlacements = v.Renderer.VisiblePlacements;
			int drawCalls = v.Renderer.DrawCalls;
			int pendingWorldUploads = v.Renderer.PendingWorldUploads;
			StreamingMetrics? streamMetrics2 = s.StreamMetrics;
			object? allocations = AllocationTrace.Snapshot(!c.TryGetProperty("keep", out value));
			object stages = FrameProfile.Snapshot(!c.TryGetProperty("keep", out value));
			object? sourceTimings = s.SourceTimings;
			GameArchiveIndex index2 = s.Index;
			return new
			{
				ok = true,
				fps = framesPerSecond,
				visible = visiblePlacements,
				draws = drawCalls,
				uploads = pendingWorldUploads,
				metrics = streamMetrics2,
				allocations = allocations,
				stages = stages,
				source = sourceTimings,
				extract = ((index2 != null) ? new
				{
					totalMs = index2.ExtractTime.TotalMilliseconds,
					waitMs = index2.ExtractWaitTime.TotalMilliseconds
				} : null),
				gc = new
				{
					gen0 = GC.CollectionCount(0),
					gen1 = GC.CollectionCount(1),
					gen2 = GC.CollectionCount(2),
					last = GcInfo(GCKind.Any),
					fullBlocking = GcInfo(GCKind.FullBlocking),
					background = GcInfo(GCKind.Background),
					reasons = GcWatch.Summary(!c.TryGetProperty("keep", out value)),
					xaml = new
					{
						state = XamlCollections.State,
						requests = XamlCollections.Requests,
						collections = XamlCollections.Collections
					},
					pauses = GcWatch.LongestPauses(!c.TryGetProperty("keep", out value)),
					input = new
					{
						installed = QuietInput.Installed,
						droppedRepeats = QuietInput.DroppedRepeats
					},
					heap = HeapInfo()
				}
			};
		}
		case "hits":
			return new
			{
				ok = true,
				hits = (from h in s.HitAll(new Vector2(F("x"), F("y")), v.ViewportPixels).Take(30)
					select new { h.Id, h.Mesh, h.Distance }).ToArray()
			};
		case "pick":
		{
			JsonElement value136;
			JsonElement value137;
			return new
			{
				ok = true,
				id = s.Pick(new Vector2(F("x"), F("y")), v.ViewportPixels, c.TryGetProperty("additive", out value136) && value136.GetBoolean(), c.TryGetProperty("decals", out value137) && value137.GetBoolean()),
				selection = s.SelectedIds
			};
		}
		case "traffic-click":
		{
			s.TrafficClick(new Vector2(F("x"), F("y")), v.ViewportPixels, c.TryGetProperty("control", out var value138) && value138.GetBoolean(), c.TryGetProperty("alt", out var value139) && value139.GetBoolean());
			return new
			{
				ok = true,
				lane = s.SelectedLane,
				point = s.SelectedLanePoint,
				drawing = s.TrafficDrawing,
				points = s.TrafficDrawPoints.Count,
				status = s.Status,
				error = s.Error
			};
		}
		case "traffic-draw":
			s.StartTrafficDrawing();
			return new
			{
				ok = true
			};
		case "traffic-drag":
			foreach (JsonElement item2 in c.GetProperty("path").EnumerateArray())
			{
				s.PreviewLanePoint(new Vector3(item2[0].GetSingle(), item2[1].GetSingle(), item2[2].GetSingle()));
			}
			s.CommitLanePreview();
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error,
				undo = s.Document.UndoName
			};
		case "traffic-finish":
			return new
			{
				ok = true,
				lane = s.FinishTrafficDrawing(),
				status = s.Status
			};
		case "traffic-drag-begin":
			v.SimulatePointer(new Vector2(F("x"), F("y")));
			return new
			{
				ok = s.BeginTrafficDrag(new Vector2(F("x"), F("y")), v.ViewportPixels),
				lane = s.SelectedLane,
				point = s.SelectedLanePoint
			};
		case "traffic-drag-move":
		{
			v.SimulatePointer(new Vector2(F("x"), F("y")));
			s.UpdateTrafficDrag(new Vector2(F("x"), F("y")), v.ViewportPixels, c.TryGetProperty("shift", out var value101) && value101.GetBoolean());
			return new
			{
				ok = true,
				message = s.HoverLabel
			};
		}
		case "traffic-drag-end":
		{
			s.EndTrafficDrag();
			bool ok = s.Error.Length == 0;
			string status = s.Status;
			string error = s.Error;
			string undoName = s.Document.UndoName;
			string? selectedLane = s.SelectedLane;
			TrafficLaneState selectedLaneState = s.SelectedLaneState;
			return new
			{
				ok = ok,
				status = status,
				error = error,
				undo = undoName,
				lane = selectedLane,
				links = (((object)selectedLaneState != null) ? new
				{
					@out = selectedLaneState.Out.Length,
					@in = selectedLaneState.In.Length
				} : null)
			};
		}
		case "traffic-screen":
		{
			string text8 = (c.TryGetProperty("lane", out var value107) ? value107.GetString() : (s.SelectedLane ?? ""));
			TrafficLaneState trafficLaneState = s.Lane(text8);
			return new
			{
				ok = ((object)trafficLaneState != null),
				lane = text8,
				points = trafficLaneState?.Outline.Select((Vector3 p) =>
				{
					Vector2? vector3 = s.ScreenOf(Coordinates.GameToView(p), v.ViewportPixels);
					if (vector3.HasValue)
					{
						Vector2 valueOrDefault5 = vector3.GetValueOrDefault();
						return new float[2] { valueOrDefault5.X, valueOrDefault5.Y };
					}
					return (float[])null;
				}).ToArray(),
				game = trafficLaneState?.Outline.Select((Vector3 p) => new float[3] { p.X, p.Y, p.Z }).ToArray(),
				@out = trafficLaneState?.Out.Select((TrafficLink l) => l.Lane).ToArray(),
				@in = trafficLaneState?.In.ToArray()
			};
		}
		case "traffic-hover":
			v.SimulatePointer(c.TryGetProperty("x", out value) ? new Vector2?(new Vector2(F("x"), F("y"))) : ((Vector2?)null));
			await Task.Delay(150);
			return new
			{
				ok = true,
				kind = s.TrafficHovered.Kind.ToString(),
				lane = s.TrafficHovered.Lane,
				point = s.TrafficHovered.Point,
				target = s.TrafficHovered.Target,
				label = s.HoverLabel
			};
		case "traffic-at":
			return new
			{
				ok = true,
				lane = s.TrafficLaneAt(new Vector2(F("x"), F("y")), v.ViewportPixels),
				point = s.TrafficPointAt(new Vector2(F("x"), F("y")), v.ViewportPixels)
			};
		case "select-many":
			s.SelectMany(from e in c.GetProperty("ids").EnumerateArray()
				select e.GetString());
			return new
			{
				ok = true,
				selection = s.SelectedIds
			};
		case "drop":
			s.DropSelectedToGround();
			return new
			{
				ok = (s.Error.Length == 0),
				status = s.Status,
				error = s.Error
			};
		case "duplicate-selection":
			s.DuplicateSelected();
			return new
			{
				ok = (s.Error.Length == 0),
				selection = s.SelectedIds,
				error = s.Error
			};
		case "delete-selection":
			s.DeleteSelected();
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error
			};
		case "move-selection":
		{
			ScenePlacement scenePlacement = s.Selected ?? throw new InvalidOperationException("Nothing selected.");
			s.SetTransform(scenePlacement.Transform with
			{
				Position = scenePlacement.Transform.Position + new Vector3(F("dx"), F("dy"), F("dz"))
			});
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error
			};
		}
		case "select":
			s.Select(c.GetProperty("id").GetString());
			break;
		case "frame-selection":
			s.FrameSelection();
			break;
		case "move-selected":
		{
			ScenePlacement selected = s.Selected;
			if ((object)selected != null)
			{
				s.SetTransform(selected.Transform with
				{
					Position = selected.Transform.Position + new Vector3(F("dx"), F("dy"), F("dz"))
				});
			}
			break;
		}
		case "objects":
		{
			Vector3 eyeGame = Coordinates.ViewToGame(s.Camera.Eye);
			int count = (c.TryGetProperty("take", out var value9) ? value9.GetInt32() : 40);
			ObjectInfo[] source = (from o in s.Document.Objects(includeDeleted: true)
				where (object)o.Mesh != null && s.Assets.ContainsKey(o.Mesh.Hash)
				orderby Vector3.DistanceSquared(o.Transform.Position, eyeGame)
				select o).Take(4000).Select(Describe).ToArray();
			return new
			{
				ok = true,
				count = s.Document.Objects().Count(),
				objects = source.Where((ObjectInfo o) => o.canEdit).Take(count).ToArray(),
				instanced = source.Where((ObjectInfo o) => o.canEdit && o.instance >= 0 && o.instances > 1).Take(count).ToArray()
			};
		}
		case "object":
		{
			string id2 = c.GetProperty("id").GetString();
			ScenePlacement scenePlacement3 = s.Document.Objects(includeDeleted: true).FirstOrDefault((ScenePlacement o) => o.Id == id2);
			return new
			{
				ok = true,
				found = ((object)scenePlacement3 != null),
				item = (((object)scenePlacement3 == null) ? null : Describe(scenePlacement3))
			};
		}
		case "transform":
		{
			string id = c.GetProperty("id").GetString();
			PlacementTransform placementTransform = s.Document.GetObject(id).Transform;
			if (c.TryGetProperty("position", out var value122))
			{
				placementTransform = placementTransform with
				{
					Position = new Vector3(value122[0].GetSingle(), value122[1].GetSingle(), value122[2].GetSingle())
				};
			}
			if (c.TryGetProperty("yaw", out var value123))
			{
				placementTransform = placementTransform with
				{
					Rotation = new EulerAngles(value123.GetSingle(), 0f, 0f).ToQuaternion()
				};
			}
			s.Select(id);
			s.SetTransform(placementTransform);
			if (s.Error.Length > 0)
			{
				throw new InvalidOperationException(s.Error);
			}
			break;
		}
		case "duplicate":
			s.Select(c.GetProperty("id").GetString());
			s.DuplicateSelected();
			return new
			{
				ok = (s.Error.Length == 0),
				id = s.SelectedId,
				error = s.Error
			};
		case "delete":
			s.Select(c.GetProperty("id").GetString());
			s.DeleteSelected();
			if (s.Error.Length > 0)
			{
				throw new InvalidOperationException(s.Error);
			}
			break;
		case "undo":
			s.Undo();
			break;
		case "redo":
			s.Redo();
			break;
		case "add-mesh":
		{
			string path = c.GetProperty("path").GetString();
			ArchiveResource resource = s.Index?.Meshes.FirstOrDefault((ArchiveResource m) => m.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) ?? throw new FileNotFoundException(path);
			JsonElement property3 = c.GetProperty("position");
			s.AddMesh(resource, new Vector3(property3[0].GetSingle(), property3[1].GetSingle(), property3[2].GetSingle()), c.TryGetProperty("lineUp", out var value100) && value100.GetBoolean());
			return new
			{
				ok = (s.Error.Length == 0),
				id = s.SelectedId,
				error = s.Error,
				status = s.Status
			};
		}
		case "preferences":
		{
			if (c.TryGetProperty("blenderKeys", out var value88))
			{
				_window.SetBlenderKeys(value88.GetBoolean());
			}
			if (c.TryGetProperty("alignPlaced", out var value89))
			{
				_window.SetAlignPlaced(value89.GetBoolean());
			}
			if (c.TryGetProperty("forget", out var value90) && value90.GetBoolean())
			{
				s.Settings.BlenderKeys = null;
				s.Settings.Save();
			}
			return new
			{
				ok = true,
				blenderKeys = s.Settings.BlenderKeys,
				alignPlaced = s.Settings.AlignPlaced,
				status = s.Status
			};
		}
		case "modal":
		{
			if (c.TryGetProperty("answer", out var value49))
			{
				return new
				{
					ok = _window.BlenderQuestion((value49.ValueKind == JsonValueKind.Null) ? ((bool?)null) : new bool?(value49.GetBoolean())),
					blenderKeys = s.Settings.BlenderKeys
				};
			}
			bool pressed = false;
			if (c.TryGetProperty("press", out var value50))
			{
				pressed = _window.OnBlenderKey(Enum.Parse<VirtualKey>(value50.GetString(), ignoreCase: true), repeat: false);
			}
			if (c.TryGetProperty("start", out var value51) && !v.BeginModal(Enum.Parse<ModalKind>(value51.GetString(), ignoreCase: true), simulated: true))
			{
				return new
				{
					ok = false,
					error = "Nothing a transform key can act on: select an editable object (Select, Move, Rotate or Scale tool)."
				};
			}
			if (c.TryGetProperty("axis", out var value52))
			{
				v.Modal?.PressAxis("xyz".IndexOf(char.ToLowerInvariant(value52.GetString()[0])), c.TryGetProperty("plane", out var value53) && value53.GetBoolean());
			}
			if (c.TryGetProperty("key", out var value54))
			{
				v.ModalKey(Enum.Parse<VirtualKey>(value54.GetString(), ignoreCase: true), c.TryGetProperty("shift", out var value55) && value55.GetBoolean());
			}
			if (c.TryGetProperty("type", out var value56))
			{
				string text5 = value56.GetString();
				foreach (char c2 in text5)
				{
					v.Modal?.Type(c2);
				}
			}
			if (c.TryGetProperty("drag", out var value57))
			{
				v.SimulateModalPointer(new Vector2(value57[0].GetSingle(), value57[1].GetSingle()));
			}
			if (c.TryGetProperty("confirm", out var value58) && value58.GetBoolean())
			{
				v.ConfirmModal();
			}
			if (c.TryGetProperty("cancel", out var value59) && value59.GetBoolean())
			{
				v.CancelModal();
			}
			ModalTransform modal = v.Modal;
			return new
			{
				ok = true,
				pressed = pressed,
				asking = _window.BlenderQuestion(null),
				active = (modal != null),
				kind = modal?.Kind.ToString(),
				axis = (modal?.Axis ?? (-1)),
				plane = (modal?.Plane ?? false),
				local = (modal?.Local ?? false),
				typed = (modal?.Typed ?? ""),
				delta = ((modal == null) ? null : new float[3]
				{
					modal.GameDelta.X,
					modal.GameDelta.Y,
					modal.GameDelta.Z
				}),
				degrees = (modal?.Degrees ?? 0f),
				factor = (modal?.Factor ?? 1f),
				status = s.Status,
				error = s.Error
			};
		}
		case "loading":
		{
			if (c.TryGetProperty("mode", out var value149))
			{
				switch (value149.GetString())
				{
				case "follow":
					s.FollowCamera();
					break;
				case "keep":
					if (!s.KeepLoaded())
					{
						return new
						{
							ok = false,
							error = s.Status
						};
					}
					break;
				case "area":
				{
					if (!s.HoldArea(c.TryGetProperty("radius", out var value150) ? value150.GetSingle() : s.Settings.HoldRadius))
					{
						return new
						{
							ok = false,
							error = s.Status
						};
					}
					break;
				}
				default:
					return new
					{
						ok = false,
						error = "mode: follow, keep or area (with radius)"
					};
				}
			}
			return new
			{
				ok = true,
				hold = s.Hold.ToString().ToLowerInvariant(),
				radius = s.HoldRadius,
				centre = new float[3]
				{
					s.HoldCentre.X,
					s.HoldCentre.Y,
					s.HoldCentre.Z
				},
				sectors = s.HeldSectors,
				leftOut = s.HoldLeftOut,
				loading = s.HoldLoading,
				outside = s.HoldOutside,
				resident = (s.StreamMetrics?.ResidentSectors ?? 0),
				desired = (s.StreamMetrics?.DesiredSectors ?? 0),
				status = s.Status
			};
		}
		case "project":
			return new
			{
				ok = true,
				project = s.Document.Project,
				dirty = s.Document.IsDirty,
				path = s.ProjectPath,
				canUndo = s.Document.CanUndo,
				canRedo = s.Document.CanRedo
			};
		case "new-project":
			s.NewProject();
			break;
		case "save-project":
			s.SaveProject(c.GetProperty("path").GetString());
			break;
		case "open-project":
			await s.OpenProjectAsync(c.GetProperty("path").GetString());
			if (s.Error.Length > 0)
			{
				throw new InvalidOperationException(s.Error);
			}
			break;
		case "validate":
		{
			IReadOnlyList<string> readOnlyList3 = await s.ValidateAsync();
			return new
			{
				ok = true,
				valid = (readOnlyList3.Count == 0),
				errors = readOnlyList3
			};
		}
		case "export":
		{
			if (c.TryGetProperty("window", out var value132) && value132.GetBoolean())
			{
				_window.ExportWithWindow(c.GetProperty("path").GetString());
				return new
				{
					ok = true
				};
			}
			ExportResult exportResult = await s.ExportAsync(c.GetProperty("path").GetString());
			if ((object)exportResult == null)
			{
				throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Export failed.");
			}
			return new
			{
				ok = true,
				Directory = exportResult.Directory,
				ManifestPath = exportResult.ManifestPath,
				Manifest = exportResult.Manifest
			};
		}
		case "asset-search":
		{
			_window.SearchAssets(c.GetProperty("text").GetString(), c.TryGetProperty("select", out var value121) ? value121.GetInt32() : (-1));
			break;
		}
		case "asset-select":
			_window.SelectAsset(c.GetProperty("index").GetInt32());
			break;
		case "overlays":
		{
			if (c.TryGetProperty("editLods", out var value11))
			{
				_window.SetLodEditing(value11.GetBoolean());
			}
			if (c.TryGetProperty("sectors", out var value12))
			{
				s.ShowSectorBounds = value12.GetBoolean();
			}
			if (c.TryGetProperty("selection", out var value13))
			{
				s.ShowSelectionBounds = value13.GetBoolean();
			}
			if (c.TryGetProperty("distant", out var value14))
			{
				s.DistantCity = value14.GetBoolean();
			}
			if (c.TryGetProperty("markers", out var value15))
			{
				s.ShowMarkers = value15.GetBoolean();
			}
			if (c.TryGetProperty("doorIcons", out var value16))
			{
				s.ShowDoorIcons = value16.GetBoolean();
			}
			if (c.TryGetProperty("drawDistance", out var value17))
			{
				_window.SetDrawDistance(value17.GetSingle());
			}
			if (c.TryGetProperty("projectIcons", out var value18) || c.TryGetProperty("projectIconRange", out value))
			{
				_window.SetProjectIcons((value18.ValueKind == JsonValueKind.Undefined) ? ((bool?)null) : new bool?(value18.GetBoolean()), c.TryGetProperty("projectIconRange", out var value19) ? new float?(value19.GetSingle()) : ((float?)null));
			}
			if (c.TryGetProperty("iconRange", out var value20))
			{
				s.Settings.IconRange = value20.GetSingle();
			}
			if (c.TryGetProperty("collision", out var value21))
			{
				s.ShowCollision = value21.GetBoolean();
			}
			if (c.TryGetProperty("shading", out var value22))
			{
				v.Renderer.Shading = Enum.Parse<SceneShading>(value22.GetString(), ignoreCase: true);
			}
			if (c.TryGetProperty("night", out var value23))
			{
				v.Renderer.NightPreview = value23.GetBoolean();
			}
			return new
			{
				ok = true,
				scene = v.Renderer.SceneLines.Count,
				overlay = v.Renderer.OverlayLines.Count,
				drawDistance = v.Renderer.DrawDistance
			};
		}
		case "material-view":
		{
			JsonElement value7;
			return new
			{
				ok = true,
				count = _window.OpenMaterialTile(c.TryGetProperty("index", out value7) ? value7.GetInt32() : 0)
			};
		}
		case "materials":
		{
			D3DRenderer renderer = v.Renderer;
			if (c.TryGetProperty("on", out var value129) || c.TryGetProperty("range", out value) || c.TryGetProperty("textures", out value))
			{
				_window.SetMaterials((value129.ValueKind == JsonValueKind.Undefined) ? (renderer.MaterialRange > 0f) : value129.GetBoolean(), c.TryGetProperty("range", out var value130) ? new float?(value130.GetSingle()) : ((float?)null), c.TryGetProperty("textures", out var value131) ? new int?(value131.GetInt32()) : ((int?)null));
			}
			string shading = renderer.Shading.ToString();
			float materialRange = renderer.MaterialRange;
			int textureLimit = renderer.TextureLimit;
			int surfaceCount = renderer.SurfaceCount;
			int textureCount = renderer.TextureCount;
			long textureMb = renderer.TextureBytes >> 20;
			long budgetMb = renderer.TextureBudget >> 20;
			long budgetNowMb = renderer.TextureBudgetNow >> 20;
			(long, long)? tuple4 = renderer.VideoMemory();
			object video;
			if (tuple4.HasValue)
			{
				(long, long) valueOrDefault4 = tuple4.GetValueOrDefault();
				video = new
				{
					budgetMb = valueOrDefault4.Item1 >> 20,
					usageMb = valueOrDefault4.Item2 >> 20
				};
			}
			else
			{
				video = null;
			}
			return new
			{
				ok = true,
				shading = shading,
				range = materialRange,
				textureLimit = textureLimit,
				surfaces = surfaceCount,
				textures = textureCount,
				textureMb = textureMb,
				budgetMb = budgetMb,
				budgetNowMb = budgetNowMb,
				video = (_003C_003Ef__AnonymousType203<long, long>)video,
				loading = renderer.MaterialLoads,
				drawn = renderer.MaterialDraws,
				bindsSkipped = renderer.MaterialBindsSkipped,
				doors = new
				{
					textured = s.TexturedDoorMeshes,
					pending = s.PendingDoorSurfaces + s.QueuedDoorSectors,
					instances = s.TexturedDoorInstances
				},
				draws = renderer.DrawCalls,
				drawThreads = renderer.DrawThreads,
				fps = v.FramesPerSecond
			};
		}
		case "surface":
		{
			ScenePlacement scenePlacement2 = s.Document.TryGetObject(c.GetProperty("id").GetString()) ?? throw new KeyNotFoundException("No such object.");
			ImmutableArray<EntityPart>? immutableArray = scenePlacement2.Original?.EntityParts;
			if (immutableArray.HasValue)
			{
				ImmutableArray<EntityPart> valueOrDefault3 = immutableArray.GetValueOrDefault();
				if (!valueOrDefault3.IsDefaultOrEmpty)
				{
					return new
					{
						ok = true,
						parts = valueOrDefault3.Select((EntityPart p) => new
						{
							mesh = p.Mesh.Path,
							appearance = p.Mesh.Appearance,
							surface = v.Renderer.SurfaceDiagnostic(p.Mesh.Hash, p.Mesh.Appearance)
						}).ToArray()
					};
				}
			}
			MeshReference mesh = scenePlacement2.Mesh;
			if ((object)mesh == null)
			{
				return new
				{
					ok = false,
					error = "The object has no mesh."
				};
			}
			return new
			{
				ok = true,
				mesh = mesh.Path,
				appearance = mesh.Appearance,
				surface = v.Renderer.SurfaceDiagnostic(s.MeshKeyFor(scenePlacement2.Id, mesh), mesh.Appearance)
			};
		}
		case "rename-title":
		{
			JsonElement value117;
			return _window.RenameFromTitle(c.TryGetProperty("name", out value117) ? value117.GetString() : null);
		}
		case "home":
		{
			JsonElement value104;
			return _window.HomeUi(c.TryGetProperty("action", out value104) ? value104.GetString() : "state");
		}
		case "layer":
		{
			_window.SetLayer(Enum.Parse<StudioSession.EditLayer>(c.GetProperty("name").GetString(), ignoreCase: true));
			if (c.TryGetProperty("range", out var value60))
			{
				_window.SetCollisionRange(value60.GetSingle());
			}
			if (c.TryGetProperty("occluderRange", out var value61))
			{
				s.OccluderRange = value61.GetSingle();
			}
			if (c.TryGetProperty("maxOccluder", out var value62))
			{
				s.MaxOccluderSize = value62.GetSingle();
			}
			if (c.TryGetProperty("xray", out var value63))
			{
				s.LayerXray = value63.GetBoolean();
			}
			if (c.TryGetProperty("fade", out var value64))
			{
				s.FadeUnselected = value64.GetBoolean();
			}
			if (c.TryGetProperty("dim", out var value65))
			{
				s.DimWorld = value65.GetBoolean();
			}
			if (c.TryGetProperty("game", out var value66))
			{
				s.ShowGameCollision = value66.GetBoolean();
			}
			if (c.TryGetProperty("project", out var value67))
			{
				s.ShowProjectCollision = value67.GetBoolean();
			}
			if (c.TryGetProperty("hidden", out var value68))
			{
				HashSet<string> hashSet = ((s.Layer == StudioSession.EditLayer.Occlusion) ? s.HiddenOccluderTypes : s.HiddenCollisionPresets);
				hashSet.Clear();
				foreach (JsonElement item3 in value68.EnumerateArray())
				{
					hashSet.Add(item3.GetString());
				}
			}
			s.LayerDisplayVersion++;
			_window.RefreshLayerPanel();
			return new
			{
				ok = true,
				layer = s.Layer.ToString(),
				CollisionRange = s.CollisionRange,
				OccluderRange = s.OccluderRange,
				CollisionCapped = s.CollisionCapped,
				OccluderCapped = s.OccluderCapped
			};
		}
		case "collision":
		{
			Vector3 eyeGame2 = Coordinates.ViewToGame(s.Camera.Eye);
			var near2 = (from e in (from e in s.Document.ResidentSectors.Values.SelectMany((SectorSnapshot sector) => sector.CollisionActors.Select((CollisionActorRecord item) => (sector: sector, a: item)))
					orderby Vector3.DistanceSquared(e.a.Transform.Position, eyeGame2)
					select e).Take(c.TryGetProperty("take", out var value134) ? value134.GetInt32() : 5)
				select new
				{
					id = StudioSession.ActorId(e.sector, e.a),
					node = e.a.Node,
					distance = Vector3.Distance(e.a.Transform.Position, eyeGame2),
					shapes = e.a.Shapes.Select((CollisionShape x) => x.Kind.ToString() + (x.IsMesh ? "" : $" {x.Size.X:0.##}")).ToArray()
				}).ToArray();
			var nearOccluders = (from e in (from p in s.Document.ResidentSectors.Values.SelectMany((SectorSnapshot sector) => sector.Placements.Where((SourcePlacement p) => p.OccluderNode))
					select (p: p, at: p.InstanceOffsets.IsDefaultOrEmpty ? p.Transform.Position : p.Transform.Apply(p.InstanceOffsets[0]).Position) into e
					orderby (float)(e.p.InstanceOffsets.IsDefaultOrEmpty ? 1 : 0) + Vector3.DistanceSquared(e.at, eyeGame2) / 1000000f
					select e).Take(c.TryGetProperty("occluderTake", out var value135) ? value135.GetInt32() : 0)
				select new
				{
					id = e.p.Id,
					Name = e.p.Name,
					type = e.p.Source.NodeType,
					instances = e.p.InstanceOffsets.Length,
					distance = Vector3.Distance(e.at, eyeGame2)
				}).ToArray();
			ScenePlacement selected2 = s.Selected;
			return new
			{
				ok = true,
				layer = s.Layer.ToString(),
				status = s.Status,
				error = s.Error,
				actors = s.Document.ResidentSectors.Values.Sum((SectorSnapshot x) => x.CollisionActors.Length),
				projectCollisions = s.Document.Project.Changes.Collisions.Count,
				near = near2,
				nearOccluders = nearOccluders,
				xray = v.Renderer.XrayLines.Count + v.Renderer.StaticXrayCount,
				overlay = v.Renderer.OverlayLines.Count,
				occluders = s.Document.ResidentSectors.Values.Sum((SectorSnapshot x) => x.Placements.Count((SourcePlacement p) => p.OccluderNode)),
				selected = (((object)selected2 == null) ? null : new
				{
					Id = selected2.Id,
					Name = selected2.Name,
					collision = selected2.IsCollision,
					shapes = selected2.CollisionShapes.Select((CollisionShape x) => new
					{
						kind = x.Kind.ToString(),
						Preset = x.Preset,
						Material = x.Material,
						size = new float[3]
						{
							x.Size.X,
							x.Size.Y,
							x.Size.Z
						}
					}).ToArray(),
					occluder = selected2.Occluder,
					element = selected2.ElementProperties?.Kind.ToString(),
					position = new float[3]
					{
						selected2.Transform.Position.X,
						selected2.Transform.Position.Y,
						selected2.Transform.Position.Z
					},
					collisionOf = s.Document.CollisionOf(selected2.Id),
					occludersOf = s.Document.OccludersOf(selected2.Id),
					disabled = s.Document.Project.Changes.Modified.GetValueOrDefault(selected2.Id)?.DisabledShapes
				})
			};
		}
		case "hover":
			v.SimulatePointer(c.TryGetProperty("x", out value) ? new Vector2?(new Vector2(F("x"), F("y"))) : ((Vector2?)null));
			await Task.Delay(300);
			return new
			{
				ok = true,
				label = s.HoverLabel
			};
		case "collision-scroll":
			_window.ScrollCollisionPanel(c.GetProperty("offset").GetDouble());
			break;
		case "collision-do":
		{
			string text10 = c.GetProperty("action").GetString();
			Vector3 gamePosition = (c.TryGetProperty("position", out var value124) ? new Vector3(value124[0].GetSingle(), value124[1].GetSingle(), value124[2].GetSingle()) : Coordinates.ViewToGame(s.Camera.Eye + s.Camera.Forward * 6f));
			switch (text10)
			{
			case "pick":
				s.Pick(new Vector2(F("x"), F("y")), v.ViewportPixels);
				break;
			case "add":
				s.AddCollisionAt(Enum.Parse<CollisionShapeKind>(c.GetProperty("kind").GetString(), ignoreCase: true), gamePosition);
				break;
			case "fit":
				s.FitCollisionToSelection();
				break;
			case "editable":
			{
				string selectedId2 = s.SelectedId;
				if (selectedId2 != null)
				{
					s.MakeCollisionEditable(selectedId2);
				}
				break;
			}
			case "shape":
			{
				string selectedId3 = s.SelectedId;
				if (selectedId3 != null)
				{
					s.SetCollisionShapeEnabled(selectedId3, c.GetProperty("index").GetInt32(), c.GetProperty("enabled").GetBoolean());
				}
				break;
			}
			case "resize":
			{
				AuthoredCollision authoredCollision = s.Selected?.AuthoredCollision;
				if ((object)authoredCollision != null)
				{
					StudioSession studioSession2 = s;
					AuthoredCollision authoredCollision2 = authoredCollision with { };
					ImmutableArray<CollisionShape> shapes = authoredCollision.Shapes;
					int @int = c.GetProperty("index").GetInt32();
					ImmutableArray<CollisionShape> shapes2 = authoredCollision.Shapes;
					value = c.GetProperty("index");
					authoredCollision2.Shapes = shapes.SetItem(@int, shapes2[value.GetInt32()] with
					{
						Size = new Vector3(F("sx"), F("sy"), F("sz"))
					});
					studioSession2.UpdateCollision(authoredCollision2, "Resize collision shape");
				}
				break;
			}
			case "preset":
			{
				AuthoredCollision authoredCollision3 = s.Selected?.AuthoredCollision;
				if ((object)authoredCollision3 != null)
				{
					s.UpdateCollision(authoredCollision3 with
					{
						Shapes = authoredCollision3.Shapes.Select((CollisionShape x) => x with
						{
							Preset = c.GetProperty("value").GetString()
						}).ToImmutableArray()
					}, "Change collision preset");
				}
				break;
			}
			case "occluder":
			{
				s.AddOccluderAt(c.TryGetProperty("plane", out var value125) && value125.GetBoolean(), gamePosition);
				break;
			}
			case "mesh-occluder":
				s.SetMeshOccluder(new MeshOccluder(c.GetProperty("value").GetString()));
				break;
			case "expand":
			{
				string selectedId = s.SelectedId;
				if (selectedId != null)
				{
					s.ExpandInstancedOccluder(selectedId);
				}
				break;
			}
			default:
				throw new ArgumentException("Unknown collision action " + text10);
			}
			return new
			{
				ok = (s.Error.Length == 0),
				status = s.Status,
				error = s.Error,
				selected = s.SelectedIds.Take(20).ToArray(),
				projectCollisions = s.Document.Project.Changes.Collisions.Count,
				undo = s.Document.UndoName
			};
		}
		case "export-open77":
		{
			if (c.TryGetProperty("window", out var value105) && value105.GetBoolean())
			{
				_window.ExportOpen77WithWindow(c.GetProperty("path").GetString());
				return new
				{
					ok = true
				};
			}
			Open77ResourceReport report = (await s.ExportOpen77Async(c.GetProperty("path").GetString())) ?? throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Open77 export failed.");
			return new
			{
				ok = true,
				report = report
			};
		}
		case "export-worldbuilder":
		{
			WorldBuilderReport worldBuilderReport = s.ExportWorldBuilder(c.GetProperty("path").GetString());
			if ((object)worldBuilderReport == null)
			{
				throw new InvalidOperationException(s.Error);
			}
			return new
			{
				ok = true,
				report = worldBuilderReport
			};
		}
		case "route-start":
		{
			Vector3[] gamePoints = (from p in c.GetProperty("points").EnumerateArray()
				select new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle())).ToArray();
			v.Route = new RouteProfiler(gamePoints, F("speed"), c.TryGetProperty("sweep", out var value91) ? value91.GetSingle() : 0f, c.TryGetProperty("period", out var value92) ? value92.GetSingle() : 6f, c.TryGetProperty("pitch", out var value93) ? value93.GetSingle() : 0.25f);
			return new
			{
				ok = true
			};
		}
		case "hitches":
		{
			if (c.TryGetProperty("threshold", out var value46))
			{
				FrameProfile.HitchMilliseconds = Math.Max(1.0, value46.GetDouble());
			}
			bool reset = c.TryGetProperty("reset", out var value47) && value47.GetBoolean();
			JsonElement value48;
			return new
			{
				ok = true,
				report = FrameProfile.Hitches(reset, c.TryGetProperty("take", out value48) ? value48.GetInt32() : 40),
				presented = PresentLog.Report(reset),
				keeper = new
				{
					on = v.KeeperOn,
					frames = v.KeptFrames,
					spells = v.KeptSpells
				}
			};
		}
		case "route-status":
		{
			bool done = v.Route?.Done ?? true;
			double progress = v.Route?.Progress ?? 1.0;
			RouteProfiler route = v.Route;
			return new
			{
				ok = true,
				done = done,
				progress = progress,
				report = ((route != null && route.Done) ? route.Report(v.Renderer, s, (int)v.ViewportPixels.X, (int)v.ViewportPixels.Y) : null)
			};
		}
		case "streamer":
			return new
			{
				ok = true,
				state = s.StreamerInspection,
				timings = new { s.PlanMilliseconds, s.AdvanceMilliseconds }
			};
		case "streaming-idle":
		{
			StreamingMetrics streamMetrics = s.StreamMetrics;
			return new
			{
				ok = true,
				idle = ((object)streamMetrics != null && streamMetrics.PendingSectors == 0 && streamMetrics.PendingMeshes == 0 && streamMetrics.ActiveWorkers == 0 && v.Renderer.PendingWorldUploads == 0),
				metrics = streamMetrics
			};
		}
		case "road-template":
		{
			JsonElement value147;
			return new
			{
				ok = true,
				result = await _window.ChooseRoadTemplate(c.GetProperty("text").GetString(), c.TryGetProperty("select", out value147) ? value147.GetInt32() : 0)
			};
		}
		case "road-create":
		{
			string text11 = s.CreateRoad(Points("points"));
			return RoadState(s, text11 != null);
		}
		case "road-draw":
			s.StartRoadDrawing();
			return RoadState(s);
		case "road-continue":
			s.ContinueRoadDrawing();
			return RoadState(s);
		case "road-finish":
			s.FinishRoadDrawing();
			return RoadState(s);
		case "road-click":
		{
			s.RoadClick(new Vector2(F("x"), F("y")), v.ViewportPixels, c.TryGetProperty("shift", out var value144) && value144.GetBoolean(), c.TryGetProperty("ctrl", out var value145) && value145.GetBoolean());
			return RoadState(s);
		}
		case "road-hover":
		{
			Vector2 value108 = new Vector2(F("x"), F("y"));
			bool shift = c.TryGetProperty("shift", out var value109) && value109.GetBoolean();
			bool control = c.TryGetProperty("ctrl", out var value110) && value110.GetBoolean();
			v.SimulatePointer(value108, shift, control);
			s.UpdateRoadHover(value108, v.ViewportPixels, shift, control);
			await Task.Delay(Int(c, "wait_ms", 400));
			StudioSession.RoadCursor roadHover = s.RoadHover;
			int roadHoverHandle = s.RoadHoverHandle;
			(int, Vector3)? roadInsertHover = s.RoadInsertHover;
			object insert;
			if (roadInsertHover.HasValue)
			{
				(int, Vector3) valueOrDefault2 = roadInsertHover.GetValueOrDefault();
				insert = new
				{
					index = valueOrDefault2.Item1,
					point = new float[3]
					{
						valueOrDefault2.Item2.X,
						valueOrDefault2.Item2.Y,
						valueOrDefault2.Item2.Z
					}
				};
			}
			else
			{
				insert = null;
			}
			var cursor = (((object)roadHover == null) ? null : new
			{
				point = new float[3]
				{
					roadHover.Point.X,
					roadHover.Point.Y,
					roadHover.Point.Z
				},
				length = roadHover.Length,
				grade = roadHover.Grade,
				radius = roadHover.Radius,
				halfWidth = roadHover.HalfWidth,
				snap = roadHover.Snap?.Label,
				snapRoad = roadHover.Snap?.RoadId,
				Angled = roadHover.Angled,
				Level = roadHover.Level
			});
			int roadGhostPoints = s.RoadGhostPoints;
			var handles = (from h in s.RoadHandles(v.ViewportPixels)
				select new
				{
					Index = h.Index,
					x = h.Screen.X,
					y = h.Screen.Y
				}).ToArray();
			object ends;
			if (c.TryGetProperty("ends", out var value111) && value111.GetBoolean())
			{
				(Vector3, float, float, Vector3) tuple2 = s.CameraGame();
				ends = (from e in (from t in s.SnapTargetsNear(tuple2.Item1, 400f)
						select (t: t, screen: s.RoadScreen(t.Point, v.ViewportPixels))).Where(((StudioSession.RoadSnapTarget t, Vector2? screen) e) =>
					{
						Vector2? item = e.screen;
						if (item.HasValue)
						{
							Vector2 valueOrDefault5 = item.GetValueOrDefault();
							if (valueOrDefault5.X > 0f && valueOrDefault5.Y > 0f && valueOrDefault5.X < v.ViewportPixels.X)
							{
								return valueOrDefault5.Y < v.ViewportPixels.Y;
							}
						}
						return false;
					}).Take(12)
					select new
					{
						Label = e.t.Label,
						road = e.t.RoadId,
						x = e.screen.Value.X,
						y = e.screen.Value.Y,
						point = new float[3]
						{
							e.t.Point.X,
							e.t.Point.Y,
							e.t.Point.Z
						}
					}).ToArray();
			}
			else
			{
				ends = null;
			}
			return new
			{
				ok = true,
				handle = roadHoverHandle,
				insert = (_003C_003Ef__AnonymousType225<int, float[]>)insert,
				cursor = cursor,
				ghost = roadGhostPoints,
				handles = handles,
				ends = (_003C_003Ef__AnonymousType228<string, string, float, float, float[]>[])ends,
				state = RoadState(s)
			};
		}
		case "road-backspace":
			s.RoadBackspace();
			return RoadState(s);
		case "road-drag":
		{
			JsonElement property5 = c.GetProperty("from");
			JsonElement property6 = c.GetProperty("to");
			Vector2 a = new Vector2(property5[0].GetSingle(), property5[1].GetSingle());
			Vector2 b = new Vector2(property6[0].GetSingle(), property6[1].GetSingle());
			if (!s.BeginRoadDrag(a, v.ViewportPixels))
			{
				return new
				{
					ok = false,
					error = "Nothing to drag under that pixel."
				};
			}
			bool opened = Vector2.Distance(a, b) > 3f;
			if (opened)
			{
				for (int i = 1; i <= 8; i++)
				{
					s.UpdateRoadDrag(Vector2.Lerp(a, b, (float)i / 8f), v.ViewportPixels, c.TryGetProperty("ctrl", out var value102) && value102.GetBoolean());
					await Task.Delay(20);
				}
			}
			s.EndRoadDrag(opened);
			return RoadState(s);
		}
		case "road-select":
		{
			s.SelectRoad(c.GetProperty("id").GetString(), c.TryGetProperty("point", out var value99) ? value99.GetInt32() : (-1));
			return RoadState(s);
		}
		case "road-point":
		{
			JsonElement property4 = c.GetProperty("position");
			Vector3 game = new Vector3(property4[0].GetSingle(), property4[1].GetSingle(), property4[2].GetSingle());
			StudioSession studioSession = s;
			value = c.GetProperty("index");
			studioSession.SelectRoadPoint(value.GetInt32());
			if (c.TryGetProperty("preview", out value))
			{
				s.PreviewRoadPoint(game);
			}
			else
			{
				s.SetRoadPoint(s.SelectedRoadPoint, game);
			}
			return RoadState(s);
		}
		case "road-edit":
			switch (c.GetProperty("action").GetString())
			{
			case "insert":
				s.InsertRoadPoint();
				break;
			case "delete-point":
				s.DeleteRoadPoint();
				break;
			case "reverse":
				s.ReverseRoad();
				break;
			case "snap":
				s.SnapRoadToGround();
				break;
			case "banking":
				s.SetRoadBanking(F("value"));
				break;
			case "rename":
				s.RenameRoad(c.GetProperty("value").GetString());
				break;
			case "delete":
				s.DeleteSelectedRoad();
				break;
			case "rebuild":
				s.RebuildSelectedAsRoad();
				break;
			case "commit":
				s.CommitRoadPreview();
				break;
			case "apply-type":
			{
				MeshReference roadTemplate = s.RoadTemplate;
				if ((object)roadTemplate != null)
				{
					s.SetRoadTemplate(roadTemplate);
				}
				break;
			}
			case "frame":
			{
				RoadDefinition selectedRoad = s.SelectedRoad;
				if ((object)selectedRoad != null)
				{
					s.FrameRoad(selectedRoad);
				}
				break;
			}
			case "smooth":
				s.SmoothRoadProfile();
				break;
			case "even-grade":
				s.EvenRoadGrade();
				break;
			case "overpass":
			{
				s.SetRoadOverpass(!c.TryGetProperty("value", out var value98) || value98.GetBoolean());
				break;
			}
			case "ground":
			{
				s.SetRoadGround((c.TryGetProperty("on", out var value94) && !value94.GetBoolean()) ? null : new RoadGround(c.TryGetProperty("slope", out var value95) ? value95.GetSingle() : 33f, c.TryGetProperty("margin", out var value96) ? value96.GetSingle() : 1.5f, !c.TryGetProperty("clear_plants", out var value97) || value97.GetBoolean()));
				break;
			}
			default:
				throw new ArgumentException("Unknown road action");
			}
			return RoadState(s);
		case "roads":
			return RoadState(s);
		case "road-game-roads":
			return new
			{
				ok = true,
				roads = s.GameRoadsAround().ToArray(),
				pieces = (c.TryGetProperty("x", out value) ? s.GamePiecesNear(new Vector2(F("x"), F("y")), Float(c, "radius", 30f)).ToArray() : null)
			};
		case "road-join-game":
		{
			string text6 = Str(c, "id");
			if (text6 != null)
			{
				s.SelectRoad(text6);
			}
			return new
			{
				ok = true,
				rebuilt = await _window.RebuildGameRoadsAtJunctions(),
				state = RoadState(s)
			};
		}
		case "elevator-type":
			return new
			{
				ok = true,
				result = _window.ChooseElevatorType(c.GetProperty("type").GetString(), Str(c, "appearance"))
			};
		case "elevator":
		{
			string text3 = Str(c, "id");
			if (text3 != null)
			{
				s.SelectElevator(text3, c.TryGetProperty("floor", out var value29) ? value29.GetInt32() : (-1));
			}
			switch (Str(c, "action") ?? "state")
			{
			case "create":
			{
				ElevatorType type = ElevatorTypes.Find(Str(c, "type") ?? "common") ?? throw new ArgumentException("Unknown elevator type.");
				IReadOnlyList<ElevatorFloor> floors = (c.TryGetProperty("heights", out var value32) ? value32.EnumerateArray().Select((JsonElement h, int index3) => new ElevatorFloor(h.GetSingle(), ElevatorDefinition.DefaultFloorName(index3))).ToList() : null);
				s.CreateElevator(At(), type, Str(c, "appearance") ?? "", c.TryGetProperty("yaw", out var value33) ? new float?(value33.GetSingle()) : ((float?)null), floors, Str(c, "name"));
				break;
			}
			case "convert":
				s.ConvertToElevator(Str(c, "element"));
				break;
			case "arm":
				s.ArmElevator(new StudioSession.ElevatorStamp(ElevatorTypes.Find(Str(c, "type") ?? "common") ?? ElevatorTypes.Default, Str(c, "appearance") ?? ""));
				break;
			case "click":
				s.ElevatorClick(new Vector2(F("x"), F("y")), v.ViewportPixels);
				break;
			case "select-floor":
				s.SelectElevatorFloor(Index());
				break;
			case "add-floor-at":
				s.AddElevatorFloorAt(F("z"), Str(c, "name"));
				break;
			case "add-above":
				s.AddElevatorFloor(above: true);
				break;
			case "add-below":
				s.AddElevatorFloor(above: false);
				break;
			case "floor":
			{
				s.SetElevatorFloor(Index(), c.TryGetProperty("height", out var value30) ? new float?(value30.GetSingle()) : ((float?)null), Str(c, "name"), c.TryGetProperty("door", out var value31) ? new bool?(value31.GetBoolean()) : ((bool?)null));
				break;
			}
			case "remove-floor":
				s.RemoveElevatorFloor(Index());
				break;
			case "floors":
				s.SetElevatorFloors(c.GetProperty("count").GetInt32(), F("spacing"));
				break;
			case "type":
				s.SetElevatorType(Str(c, "type"));
				break;
			case "look":
				s.SetElevatorAppearance(Str(c, "appearance"));
				break;
			case "speed":
				s.SetElevatorSpeed(F("value"));
				break;
			case "start":
				s.SetElevatorStartFloor(c.GetProperty("value").GetInt32());
				break;
			case "panel-left":
				s.SetElevatorPanelSide(c.GetProperty("value").GetBoolean());
				break;
			case "shaft":
				s.SetElevatorShaft(c.GetProperty("value").GetBoolean());
				break;
			case "yaw":
				s.SetElevatorYaw(F("value"));
				break;
			case "move":
				s.SetElevatorPosition(At());
				break;
			case "rename":
				s.RenameElevator(Str(c, "name"));
				break;
			case "duplicate":
				s.DuplicateSelectedElevator();
				break;
			case "ground":
				s.SnapElevatorToGround();
				break;
			case "remove":
				s.DeleteSelectedElevator();
				break;
			case "frame":
			{
				ElevatorDefinition selectedElevator = s.SelectedElevator;
				if ((object)selectedElevator != null)
				{
					s.FrameElevator(selectedElevator);
				}
				break;
			}
			case "goto-floor":
				s.GoToElevatorFloor(Index());
				break;
			case "deselect":
				s.SelectElevator(null);
				break;
			default:
				throw new ArgumentException("Unknown elevator action");
			case "state":
				break;
			}
			return new
			{
				ok = (s.Error.Length == 0),
				error = s.Error,
				status = s.Status,
				selected = s.SelectedElevatorId,
				floor = s.SelectedElevatorFloor,
				armed = s.ArmedElevator?.Type.Key,
				undo = s.Document.UndoName,
				elevators = s.Elevators.Values.Select((ElevatorDefinition e) => new
				{
					Id = e.Id,
					Name = e.Name,
					Type = e.Type,
					appearance = e.CabinAppearance,
					position = new float[3]
					{
						MathF.Round(e.Position.X, 2),
						MathF.Round(e.Position.Y, 2),
						MathF.Round(e.Position.Z, 2)
					},
					Yaw = e.Yaw,
					Speed = e.Speed,
					StartFloor = e.StartFloor,
					PanelOnLeft = e.PanelOnLeft,
					Shaft = e.Shaft,
					floors = e.Floors.Select((ElevatorFloor f) => new
					{
						height = MathF.Round(f.Height, 2),
						Name = f.Name,
						Door = f.Door
					}).ToArray()
				}).ToArray()
			};
		}
		case "doors":
		{
			Vector3 eyeAt = Coordinates.ViewToGame(s.Camera.Eye);
			var doors = (from o in (from o in s.Document.Objects()
					where (o.Original?.Entity)?.IsDoor ?? false
					orderby Vector3.DistanceSquared(o.Transform.Position, eyeAt)
					select o).Take(c.TryGetProperty("take", out var value6) ? value6.GetInt32() : 15)
				select new
				{
					Id = o.Id,
					Name = o.Name,
					CanEdit = o.CanEdit,
					template = o.Original.Entity.Template,
					appearance = o.Original.Entity.Appearance,
					door = o.Original.Entity.Door,
					parts = o.Original.EntityParts.Length,
					position = new float[3]
					{
						o.Transform.Position.X,
						o.Transform.Position.Y,
						o.Transform.Position.Z
					},
					quest = (o.Original.QuestPrefabRef != 0)
				}).ToArray();
			int entities = s.Document.Objects().Count((ScenePlacement o) => (object)o.Original?.Entity != null);
			var sample = (from o in (from o in s.Document.Objects()
					where o.Original?.Source.NodeType == "worldEntityNode"
					select o).Take(3)
				select new
				{
					Id = o.Id,
					Diagnostic = o.Diagnostic,
					entity = ((object)o.Original.Entity != null),
					parts = o.Original.EntityParts.Length
				}).ToArray();
			return new
			{
				ok = true,
				entities = entities,
				texturedDoorMeshes = s.TexturedDoorMeshes,
				entityNodes = s.Document.Objects().Count((ScenePlacement o) => o.Original?.Source.NodeType == "worldEntityNode"),
				sample = sample,
				doors = doors
			};
		}
		case "proxies":
		{
			Vector3 eyeAt2 = Coordinates.ViewToGame(s.Camera.Eye);
			var near = (from o in (from o in s.Document.Objects(includeDeleted: true).Where((ScenePlacement o) =>
					{
						SourcePlacement original = o.Original;
						return (object)original != null && original.ProxyOwner != 0;
					})
					orderby Vector3.DistanceSquared(o.Transform.Position, eyeAt2)
					select o).Take(c.TryGetProperty("take", out var value128) ? value128.GetInt32() : 10)
				select new
				{
					Id = o.Id,
					Name = o.Name,
					mesh = o.Mesh?.Path,
					CanEdit = o.CanEdit,
					Deleted = o.Deleted,
					quest = (o.Original.QuestPrefabRef != 0),
					hideNear = o.Original.NearHideDistance,
					linked = s.Document.LinkedTo(o.Id),
					position = new float[3]
					{
						o.Transform.Position.X,
						o.Transform.Position.Y,
						o.Transform.Position.Z
					}
				}).ToArray();
			var entities2 = (from o in (from o in s.Document.Objects().Where((ScenePlacement o) =>
					{
						SourcePlacement original = o.Original;
						if ((object)original != null)
						{
							SourceAnchor source2 = original.Source;
							if ((object)source2 != null)
							{
								string nodeType = source2.NodeType;
								if (nodeType == "worldEntityNode" || nodeType == "worldDeviceNode")
								{
									return true;
								}
							}
						}
						return false;
					})
					orderby Vector3.DistanceSquared(o.Transform.Position, eyeAt2)
					select o).Take(12)
				select new
				{
					Id = o.Id,
					Name = o.Name,
					template = o.Original.Entity?.Template,
					globalId = o.Original.Source.PlacementId.ToString("x16"),
					quest = o.Original.QuestPrefabRef.ToString("x16"),
					appearance = o.Original.Entity?.Appearance,
					position = new float[3]
					{
						o.Transform.Position.X,
						o.Transform.Position.Y,
						o.Transform.Position.Z
					}
				}).ToArray();
			string[] owners = (from o in (from o in s.Document.Objects().Where((ScenePlacement o) =>
					{
						SourcePlacement original = o.Original;
						return (object)original != null && original.ProxyOwner != 0;
					})
					orderby Vector3.DistanceSquared(o.Transform.Position, eyeAt2)
					select o).Take(6)
				select o.Original.ProxyOwner.ToString("x16") + " quest " + o.Original.QuestPrefabRef.ToString("x16") + " " + Path.GetFileName(o.Mesh?.Path)).ToArray();
			return new
			{
				ok = true,
				owners = owners,
				entities = entities2,
				total = s.Document.Objects().Count((ScenePlacement o) =>
				{
					SourcePlacement original = o.Original;
					return (object)original != null && original.ProxyOwner != 0;
				}),
				questEditable = s.Document.Objects().Count((ScenePlacement o) =>
				{
					SourcePlacement original = o.Original;
					return (object)original != null && original.QuestPrefabRef != 0L && o.CanEdit;
				}),
				near = near
			};
		}
		case "element-arm":
		{
			ElementKind elementKind = Enum.Parse<ElementKind>(c.GetProperty("kind").GetString(), ignoreCase: true);
			ElementProperties elementProperties2 = ElementProperties.Preset(elementKind, c.TryGetProperty("light", out var value118) ? Enum.Parse<LightKind>(value118.GetString(), ignoreCase: true) : LightKind.Point);
			if (c.TryGetProperty("resource", out var value119))
			{
				elementProperties2 = elementProperties2 with
				{
					Resource = value119.GetString()
				};
			}
			SourceAnchor template = null;
			if (elementKind == ElementKind.Sound)
			{
				(string Name, SourcePlacement Placement) tuple3 = s.SoundTemplates().FirstOrDefault();
				if ((object)tuple3.Placement == null)
				{
					throw new InvalidOperationException("No sound emitter loaded.");
				}
				elementProperties2 = tuple3.Placement.Element;
				template = tuple3.Placement.Source;
			}
			s.ArmElement(new StudioSession.ElementStamp(c.TryGetProperty("name", out var value120) ? value120.GetString() : elementKind.ToString(), elementProperties2, template));
			return new
			{
				ok = true,
				status = s.Status
			};
		}
		case "element-place":
		{
			string text9 = s.PlaceElement(new Vector2(F("x"), F("y")), v.ViewportPixels);
			return new
			{
				ok = (text9 != null),
				id = text9,
				error = s.Error,
				status = s.Status
			};
		}
		case "element-edit":
		{
			ElementProperties elementProperties = s.SelectedElementProperties ?? throw new InvalidOperationException("No element selected.");
			if (c.TryGetProperty("intensity", out var value70))
			{
				elementProperties = elementProperties with
				{
					Intensity = value70.GetSingle()
				};
			}
			if (c.TryGetProperty("radius", out var value71))
			{
				elementProperties = elementProperties with
				{
					Radius = value71.GetSingle()
				};
			}
			if (c.TryGetProperty("temperature", out var value72))
			{
				elementProperties = elementProperties with
				{
					Temperature = value72.GetSingle()
				};
			}
			if (c.TryGetProperty("color", out var value73))
			{
				elementProperties = elementProperties with
				{
					Color = new Vector3(value73[0].GetSingle(), value73[1].GetSingle(), value73[2].GetSingle()),
					Temperature = -1f
				};
			}
			if (c.TryGetProperty("type", out var value74))
			{
				elementProperties = elementProperties with
				{
					LightType = Enum.Parse<LightKind>(value74.GetString(), ignoreCase: true)
				};
			}
			if (c.TryGetProperty("resource", out var value75))
			{
				elementProperties = elementProperties with
				{
					Resource = value75.GetString()
				};
			}
			if (c.TryGetProperty("alpha", out var value76))
			{
				elementProperties = elementProperties with
				{
					Alpha = value76.GetSingle()
				};
			}
			if (c.TryGetProperty("occluderType", out var value77))
			{
				elementProperties = elementProperties with
				{
					OccluderType = value77.GetString()
				};
			}
			if (c.TryGetProperty("autohide", out var value78))
			{
				elementProperties = elementProperties with
				{
					AutohideScale = value78.GetInt32()
				};
			}
			if (c.TryGetProperty("appearance", out var value79))
			{
				elementProperties = elementProperties with
				{
					Appearance = value79.GetString()
				};
			}
			if (c.TryGetProperty("door", out var value80))
			{
				DoorSettings doorSettings = elementProperties.Door ?? new DoorSettings();
				if (value80.TryGetProperty("type", out var value81))
				{
					doorSettings = doorSettings with
					{
						DoorType = value81.GetString()
					};
				}
				if (value80.TryGetProperty("state", out var value82))
				{
					doorSettings = doorSettings with
					{
						InitialState = value82.GetString()
					};
				}
				if (value80.TryGetProperty("opening", out var value83))
				{
					doorSettings = doorSettings with
					{
						Opening = value83.GetString()
					};
				}
				if (value80.TryGetProperty("delay", out var value84))
				{
					doorSettings = doorSettings with
					{
						CloseDelay = value84.GetSingle()
					};
				}
				if (value80.TryGetProperty("autoClose", out var value85))
				{
					doorSettings = doorSettings with
					{
						ClosesAutomatically = value85.GetBoolean()
					};
				}
				elementProperties = elementProperties with
				{
					Door = doorSettings
				};
			}
			return new
			{
				ok = s.UpdateSelectedElement(elementProperties),
				error = s.Error,
				selected = s.SelectedId,
				properties = s.SelectedElementProperties
			};
		}
		case "elements":
			return new
			{
				ok = true,
				selected = s.SelectedId,
				properties = s.SelectedElementProperties,
				elements = s.Elements.Values.Select((AuthoredElement e) => new
				{
					Id = e.Id,
					Name = e.Name,
					Properties = e.Properties,
					position = new float[3]
					{
						e.Transform.Position.X,
						e.Transform.Position.Y,
						e.Transform.Position.Z
					},
					template = e.Template?.ObjectId,
					replaces = e.Replaces.Length
				}).ToArray(),
				sounds = (from t in s.SoundTemplates().Take(10)
					select t.Name).ToArray()
			};
		case "marquee":
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			int count2 = s.SelectInRectangle(new Vector2(F("x0"), F("y0")), new Vector2(F("x1"), F("y1")), v.ViewportPixels, c.TryGetProperty("additive", out var value45) && value45.GetBoolean());
			long elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
			return new
			{
				ok = true,
				count = count2,
				ms = elapsedMilliseconds,
				status = s.Status,
				selection = s.SelectedIds.Take(50).ToArray(),
				total = s.SelectedIds.Count
			};
		}
		case "icons":
			return new
			{
				ok = true,
				count = s.Icons.Count,
				project = Enumerable.Count(s.Icons, (StudioSession.MarkerIcon markerIcon) => markerIcon.Authored),
				projectIcons = s.ShowProjectIcons,
				projectIconRange = s.ProjectIconRange,
				kinds = (from markerIcon in s.Icons
					group markerIcon by markerIcon.Kind).ToDictionary((IGrouping<string, StudioSession.MarkerIcon> g) => g.Key, (IGrouping<string, StudioSession.MarkerIcon> g) => g.Count()),
				nearest = (from markerIcon in s.Icons.OrderBy((StudioSession.MarkerIcon markerIcon) => markerIcon.Depth).Take(10)
					select new
					{
						Id = markerIcon.Id,
						Kind = markerIcon.Kind,
						x = markerIcon.Screen.X,
						y = markerIcon.Screen.Y,
						Depth = markerIcon.Depth,
						Editable = markerIcon.Editable
					}).ToArray()
			};
		case "screenshot":
		{
			JsonElement value8;
			Window window;
			switch (c.TryGetProperty("window", out value8) ? value8.GetString() : null)
			{
			case "popups":
				return new
				{
					ok = true,
					path = CapturePopups(_window, c.GetProperty("path").GetString())
				};
			case "library":
				window = _window.Library ?? throw new InvalidOperationException("The library is not open.");
				break;
			case "mcp":
				window = _window.McpWindow ?? throw new InvalidOperationException("The AI agents window is not open.");
				break;
			case "splash":
				window = _splash ?? throw new InvalidOperationException("No splash preview: send {\"op\":\"splash\"} first.");
				break;
			default:
				window = _window;
				break;
			}
			Window window2 = window;
			return new
			{
				ok = true,
				path = Capture(window2, c.GetProperty("path").GetString())
			};
		}
		case "splash":
		{
			if (c.TryGetProperty("close", out var value148) && value148.GetBoolean())
			{
				_splash?.Close();
				_splash = null;
				break;
			}
			if ((object)_splash == null)
			{
				_splash = new SplashWindow();
			}
			_splash.ShowOffscreen();
			break;
		}
		case "library":
		{
			LibraryWindow library = _window.OpenLibrary() ?? throw new InvalidOperationException(s.Status);
			if (c.TryGetProperty("action", out var value140))
			{
				library.Automate(value140.GetString(), c.TryGetProperty("value", out var value141) ? value141.GetString() : null, c.TryGetProperty("index", out var value142) ? value142.GetInt32() : (-1));
			}
			if (c.TryGetProperty("wait", out var value143))
			{
				await Task.Delay(value143.GetInt32());
			}
			return library.State();
		}
		case "library-close":
			_window.Library?.Close();
			break;
		case "agent-feed":
			return _window.FeedState();
		case "simulate-device-lost":
			v.LoseDevice("simulated", null);
			await Task.Delay(500);
			return new
			{
				ok = true,
				lost = v.DeviceLost,
				error = s.Error
			};
		case "mcp-window":
		{
			JsonElement value126;
			JsonElement value127;
			return await _window.OpenMcpWindow().Ui(c.TryGetProperty("action", out value126) ? value126.GetString() : "state", c.TryGetProperty("page", out value127) ? value127.GetString() : null);
		}
		case "mcp-window-close":
			_window.McpWindow?.Close();
			break;
		case "credits":
		{
			CreditsView credits = _window.OpenCredits(c.TryGetProperty("page", out var value112) ? value112.GetString() : (_window.Credits?.Page ?? "about"));
			if (c.TryGetProperty("filter", out var value113))
			{
				credits.Filter(value113.GetString() ?? "");
			}
			if (c.TryGetProperty("select", out var value114) && !credits.Select(value114.GetString() ?? ""))
			{
				throw new InvalidOperationException("No component named \"" + value114.GetString() + "\".");
			}
			await Task.Delay(c.TryGetProperty("wait", out var value115) ? value115.GetInt32() : 400);
			return credits.State();
		}
		case "credits-close":
			_window.CloseCredits();
			break;
		case "bridge-cycle":
		{
			JsonElement value106;
			return _window.CycleBridge(c.TryGetProperty("ms", out value106) ? value106.GetInt32() : 2000);
		}
		case "entity-mesh":
		{
			GameArchiveIndex index = s.Index ?? throw new InvalidOperationException("No game.");
			string text7 = c.GetProperty("path").GetString();
			ArchiveResource archiveResource = index.Find(FNV1A64HashAlgorithm.HashString(text7)) ?? throw new InvalidOperationException("Not found: " + text7);
			int num3 = (c.TryGetProperty("size", out var value86) ? value86.GetInt32() : 256);
			MeshAsset meshAsset = ((!text7.EndsWith(".ent", StringComparison.OrdinalIgnoreCase)) ? (await index.ReadSurfacedMeshAsync(archiveResource.Hash, num3)) : (await index.ReadEntityMeshAsync(archiveResource.Hash, c.TryGetProperty("appearance", out var value87) ? value87.GetString() : "", num3 > 0, num3)));
			MeshAsset meshAsset2 = meshAsset;
			int parts = meshAsset2.Parts.Length;
			IReadOnlyList<SurfaceTexture?>? partTextures = meshAsset2.PartTextures;
			return new
			{
				ok = true,
				parts = parts,
				textured = ((partTextures != null) ? Enumerable.Count(partTextures, (SurfaceTexture t) => (object)t != null) : 0),
				lods = meshAsset2.Parts.Select((MeshPart p) => p.LodMask).Distinct().ToArray(),
				colors = meshAsset2.AppearanceColors?.Keys.ToArray(),
				errors = index.SurfaceErrors.TakeLast(6).ToArray()
			};
		}
		case "outliner-ui":
		{
			JsonElement value36;
			JsonElement value37;
			JsonElement value38;
			JsonElement value39;
			JsonElement value40;
			return _window.OutlinerUi(c.GetProperty("action").GetString(), c.TryGetProperty("key", out value36) ? value36.GetString() : null, c.TryGetProperty("text", out value37) ? value37.GetString() : null, c.TryGetProperty("ctrl", out value38) && value38.GetBoolean(), c.TryGetProperty("shift", out value39) && value39.GetBoolean(), c.TryGetProperty("keys", out value40) ? (from k in value40.EnumerateArray()
				select k.GetString()).ToArray() : null);
		}
		case "rename-selection":
			_window.RenameSelection();
			break;
		case "custom-ui":
			switch (c.GetProperty("action").GetString())
			{
			case "import-dialog":
				_window.ImportModelsAsync(new _003C_003Ez__ReadOnlySingleElementList<string>(c.GetProperty("path").GetString()), null);
				break;
			case "materials":
			{
				CustomMeshInfo customMeshInfo = s.CustomMeshes.Get(c.GetProperty("id").GetString());
				if ((object)customMeshInfo != null)
				{
					_window.OpenCustomMaterials(customMeshInfo);
				}
				break;
			}
			case "show":
			{
				_window.ShowAddCategory("Custom");
				if (c.TryGetProperty("id", out var value35))
				{
					_window.SelectCustom(value35.GetString());
				}
				break;
			}
			case "sounds":
			{
				_window.ShowAddCategory("Sound");
				if (c.TryGetProperty("id", out var value34))
				{
					_window.SelectSound(value34.GetString(), arm: false);
				}
				break;
			}
			}
			break;
		case "dialog-close":
			_window.CloseDialogs();
			break;
		case "export-cancel":
			s.CancelExport();
			break;
		case "edit":
		{
			string text2 = c.GetProperty("action").GetString();
			switch (text2)
			{
			case "copy":
				return new
				{
					ok = true,
					text = s.CopySelection(),
					status = s.Status
				};
			case "paste":
			{
				StudioSession.ClipboardContent content = StudioSession.ParseClipboard(c.GetProperty("text").GetString()) ?? throw new InvalidDataException("Not NCWE clipboard text.");
				IReadOnlyList<string> readOnlyList2 = s.Paste(content, c.TryGetProperty("at", out var value28) ? new Vector3?(new Vector3(value28[0].GetSingle(), value28[1].GetSingle(), value28[2].GetSingle())) : ((Vector3?)null));
				return new
				{
					ok = (readOnlyList2 != null),
					created = readOnlyList2,
					error = s.Error
				};
			}
			case "hide":
				s.HideSelected();
				break;
			case "isolate":
				s.ToggleIsolation();
				break;
			case "reveal":
				s.RevealAll();
				break;
			case "lock":
				s.ToggleLockSelected();
				break;
			case "unlock":
				s.UnlockAll();
				break;
			case "align":
				s.AlignSelection(c.GetProperty("axis").GetInt32(), Enum.Parse<StudioSession.AlignEdge>(c.GetProperty("edge").GetString(), ignoreCase: true));
				break;
			case "distribute":
				s.DistributeSelection(c.GetProperty("axis").GetInt32());
				break;
			case "series":
			{
				JsonElement property2 = c.GetProperty("offset");
				IReadOnlyList<string> readOnlyList = s.DuplicateSeries(c.GetProperty("count").GetInt32(), new Vector3(property2[0].GetSingle(), property2[1].GetSingle(), property2[2].GetSingle()), c.TryGetProperty("turn", out var value27) ? value27.GetSingle() : 0f);
				return new
				{
					ok = (readOnlyList != null),
					created = readOnlyList,
					status = s.Status,
					error = s.Error
				};
			}
			case "pivot":
				s.Pivot = Enum.Parse<PivotMode>(c.GetProperty("mode").GetString(), ignoreCase: true);
				break;
			case "pivot-preview":
			{
				Matrix4x4 matrix4x = s.GizmoPivot(c.TryGetProperty("local", out var value25) && value25.GetBoolean()) ?? throw new InvalidOperationException("Nothing selected.");
				Matrix4x4 now = matrix4x;
				now.Translation = Vector3.Zero;
				now *= Matrix4x4.CreateRotationY(c.GetProperty("yaw").GetSingle() * (float)Math.PI / 180f);
				now.Translation = matrix4x.Translation;
				s.PreviewPivot(matrix4x, now);
				s.CommitPreview();
				break;
			}
			case "save-prefab":
				await _window.SavePrefab(c.GetProperty("name").GetString());
				break;
			case "prefabs":
				return new
				{
					ok = true,
					folder = PrefabLibrary.Directory,
					prefabs = PrefabLibrary.List()
				};
			case "snap-point":
			{
				(Vector3, bool)? tuple = s.SnapPoint(new Vector2(c.GetProperty("x").GetSingle(), c.GetProperty("y").GetSingle()), v.ViewportPixels, c.TryGetProperty("selected", out var value26) && value26.GetBoolean(), 30f);
				bool hasValue = tuple.HasValue;
				bool? vertex = tuple?.Item2;
				object point;
				if (tuple.HasValue)
				{
					(Vector3, bool) valueOrDefault = tuple.GetValueOrDefault();
					point = new float[3]
					{
						Coordinates.ViewToGame(valueOrDefault.Item1).X,
						Coordinates.ViewToGame(valueOrDefault.Item1).Y,
						Coordinates.ViewToGame(valueOrDefault.Item1).Z
					};
				}
				else
				{
					point = null;
				}
				return new
				{
					ok = true,
					found = hasValue,
					vertex = vertex,
					point = (float[])point
				};
			}
			case "snap-move":
			{
				s.BeginObjectSnap();
				JsonElement property = c.GetProperty("move");
				Vector3 vector = s.SnapMove(new Vector3(property[0].GetSingle(), property[1].GetSingle(), property[2].GetSingle()), c.TryGetProperty("threshold", out var value24) ? value24.GetSingle() : 0.3f);
				s.EndObjectSnap();
				return new
				{
					ok = true,
					snapped = new float[3] { vector.X, vector.Y, vector.Z }
				};
			}
			default:
				throw new ArgumentException("Unknown edit action " + text2);
			}
			return new
			{
				ok = (s.Error.Length == 0),
				status = s.Status,
				error = s.Error,
				selection = s.SelectedIds,
				hidden = s.HiddenIds.Count,
				locked = s.LockedIds.Count,
				isolated = s.Isolated?.Count
			};
		}
		case "recent":
		{
			if (c.TryGetProperty("open", out var value10))
			{
				_window.OpenRecent(value10.GetString());
			}
			return new
			{
				ok = true,
				recent = s.Settings.RecentProjects,
				path = s.ProjectPath,
				menu = _window.RecentMenuEntries()
			};
		}
		case "decals":
		{
			if (c.TryGetProperty("show", out var value2))
			{
				v.Renderer.ShowDecals = value2.GetBoolean();
			}
			if (c.TryGetProperty("range", out var value3))
			{
				v.Renderer.DecalRange = value3.GetSingle();
			}
			if (c.TryGetProperty("debug", out var value4))
			{
				v.Renderer.DecalDebug = value4.GetInt32();
			}
			JsonElement value5;
			return new
			{
				ok = true,
				decals = v.Renderer.DecalDiagnostic(),
				viewport = new float[2]
				{
					v.ViewportPixels.X,
					v.ViewportPixels.Y
				},
				materials = (c.TryGetProperty("materials", out value5) ? v.Renderer.DecalMaterialStates(value5.ValueKind != JsonValueKind.String || value5.GetString() != "all") : null)
			};
		}
		case "variants":
			return new
			{
				ok = true,
				all = s.Variants.All,
				shown = s.Variants.Names.Order(StringComparer.OrdinalIgnoreCase).ToArray(),
				menu = _window.VariantMenuEntries()
			};
		case "quit":
			_window.RequestClose();
			break;
		default:
			throw new ArgumentException("Unknown command " + text);
		}
		return new
		{
			ok = true
		};
		Vector3 At()
		{
			JsonElement property7 = c.GetProperty("position");
			return new Vector3(property7[0].GetSingle(), property7[1].GetSingle(), property7[2].GetSingle());
		}
		float F(string key)
		{
			return c.GetProperty(key).GetSingle();
		}
		int Index()
		{
			if (!c.TryGetProperty("floor", out var value153))
			{
				return s.SelectedElevatorFloor;
			}
			return value153.GetInt32();
		}
		Vector3[] Points(string key)
		{
			return (from p in c.GetProperty(key).EnumerateArray()
				select new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle())).ToArray();
		}
	}

	private static object RoadState(StudioSession s, bool ok = true)
	{
		bool ok2 = ok && s.Error.Length == 0;
		string error = s.Error;
		string status = s.Status;
		string? selectedRoadId = s.SelectedRoadId;
		int selectedRoadPoint = s.SelectedRoadPoint;
		bool roadDrawing = s.RoadDrawing;
		Vector3? firstDrawnPoint = s.FirstDrawnPoint;
		object first;
		if (firstDrawnPoint.HasValue)
		{
			Vector3 valueOrDefault = firstDrawnPoint.GetValueOrDefault();
			first = new float[3] { valueOrDefault.X, valueOrDefault.Y, valueOrDefault.Z };
		}
		else
		{
			first = null;
		}
		return new
		{
			ok = ok2,
			error = error,
			status = status,
			selected = selectedRoadId,
			point = selectedRoadPoint,
			drawing = roadDrawing,
			first = (float[])first,
			selectedObject = s.SelectedId,
			canRebuild = s.CanRebuildSelectedAsRoad,
			roads = s.Roads.Values.Select((RoadDefinition r) => new
			{
				Id = r.Id,
				Name = r.Name,
				template = r.Template.Path,
				Banking = r.Banking,
				replaces = r.Replaces.Length,
				segments = s.RoadSegmentCount(r.Id),
				ground = r.Ground,
				Overpass = r.Overpass,
				points = r.Points.Select((Vector3 p) => new float[3]
				{
					MathF.Round(p.X, 2),
					MathF.Round(p.Y, 2),
					MathF.Round(p.Z, 2)
				}).ToArray()
			}).ToArray(),
			junctions = s.Junctions.Junctions.Select((Junction j) => new
			{
				key = j.Key,
				center = new float[3]
				{
					MathF.Round(j.Center.X, 2),
					MathF.Round(j.Center.Y, 2),
					MathF.Round(j.Center.Z, 2)
				},
				radius = j.Radius,
				arms = j.Arms.Select((JunctionArm a) => new
				{
					road = a.RoadId,
					Forward = a.Forward,
					cut = MathF.Round(a.Cut, 2)
				}).ToArray(),
				style = new string[3]
				{
					j.Style.Asphalt.Setup,
					j.Style.Sidewalk.Setup,
					j.Style.Curb.Setup
				}
			}).ToArray(),
			junctionTextures = s.JunctionTextureCount,
			gaps = s.Junctions.Gaps.ToDictionary((KeyValuePair<string, ImmutableArray<(float From, float To)>> g) => g.Key, (KeyValuePair<string, ImmutableArray<(float From, float To)>> g) => g.Value.Select(((float From, float To) x) => new float[2]
			{
				MathF.Round(x.From, 2),
				MathF.Round(x.To, 2)
			}).ToArray())
		};
	}

	private static object GcInfo(GCKind kind)
	{
		GCMemoryInfo gCMemoryInfo = GC.GetGCMemoryInfo(kind);
		return new
		{
			Index = gCMemoryInfo.Index,
			Generation = gCMemoryInfo.Generation,
			Compacted = gCMemoryInfo.Compacted,
			Concurrent = gCMemoryInfo.Concurrent,
			pauseMs = (from p in gCMemoryInfo.PauseDurations.ToArray()
				select Math.Round(p.TotalMilliseconds, 1)).ToArray(),
			loadPct = ((gCMemoryInfo.TotalAvailableMemoryBytes == 0L) ? 0.0 : Math.Round(100.0 * (double)gCMemoryInfo.MemoryLoadBytes / (double)gCMemoryInfo.TotalAvailableMemoryBytes, 1)),
			highLoadPct = ((gCMemoryInfo.TotalAvailableMemoryBytes == 0L) ? 0.0 : Math.Round(100.0 * (double)gCMemoryInfo.HighMemoryLoadThresholdBytes / (double)gCMemoryInfo.TotalAvailableMemoryBytes, 1)),
			heapMb = gCMemoryInfo.HeapSizeBytes >> 20,
			promotedMb = gCMemoryInfo.PromotedBytes >> 20,
			pinned = gCMemoryInfo.PinnedObjectsCount,
			fragmentedMb = gCMemoryInfo.FragmentedBytes >> 20
		};
	}

	private static object HeapInfo()
	{
		GCMemoryInfo gCMemoryInfo = GC.GetGCMemoryInfo();
		string[] names = new string[5] { "gen0", "gen1", "gen2", "large", "pinned" };
		return new
		{
			generations = gCMemoryInfo.GenerationInfo.ToArray().Select((GCGenerationInfo g, int n) => new
			{
				name = ((n < names.Length) ? names[n] : n.ToString()),
				sizeMb = g.SizeAfterBytes >> 20,
				fragmentedMb = g.FragmentationAfterBytes >> 20
			}).ToArray(),
			committedMb = gCMemoryInfo.TotalCommittedBytes >> 20,
			heapMb = gCMemoryInfo.HeapSizeBytes >> 20,
			managedMb = GC.GetTotalMemory(forceFullCollection: false) >> 20,
			workingSetMb = Environment.WorkingSet >> 20,
			server = GCSettings.IsServerGC,
			latency = GCSettings.LatencyMode.ToString(),
			processors = Environment.ProcessorCount,
			settings = GC.GetConfigurationVariables().Where((KeyValuePair<string, object> v) =>
			{
				switch (v.Key)
				{
				case "GCgen0size":
				case "GCgen1size":
				case "GCRetainVM":
				case "GCConserveMemory":
				case "GCHighMemPercent":
				case "GCHeapCount":
				case "GCDynamicAdaptationMode":
				case "GCgen0MaxBudget":
				case "ServerGC":
				case "ConcurrentGC":
					return true;
				default:
					return false;
				}
			}).ToDictionary((KeyValuePair<string, object> v) => v.Key, (KeyValuePair<string, object> v) => v.Value?.ToString()),
			loadPercent = ((gCMemoryInfo.TotalAvailableMemoryBytes > 0) ? (gCMemoryInfo.MemoryLoadBytes * 100 / gCMemoryInfo.TotalAvailableMemoryBytes) : 0),
			highLoadPercent = ((gCMemoryInfo.TotalAvailableMemoryBytes > 0) ? (gCMemoryInfo.HighMemoryLoadThresholdBytes * 100 / gCMemoryInfo.TotalAvailableMemoryBytes) : 0)
		};
	}

	private static ObjectInfo Describe(ScenePlacement o)
	{
		return new ObjectInfo(o.Id, o.Name, o.CanEdit, o.Deleted, o.SourceMismatch, o.Original?.Source.InstanceIndex ?? (-1), o.Original?.Source.ExpectedInstances ?? 0, o.Original?.Source.PlacementIndex ?? (-1), o.Original?.Source.Sector.Hash ?? 0, o.Mesh?.Path, new float[3]
		{
			o.Transform.Position.X,
			o.Transform.Position.Y,
			o.Transform.Position.Z
		});
	}

	internal static void WritePng(string path, byte[] pixels, int width, int height)
	{
		using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
		try
		{
			for (int i = 0; i < height; i++)
			{
				Marshal.Copy(pixels, i * width * 4, bitmapData.Scan0 + i * bitmapData.Stride, width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		bitmap.Save(path, ImageFormat.Png);
	}

	private static string Capture(Window window, string path)
	{
		nint windowHandle = WindowNative.GetWindowHandle(window);
		GetWindowRect(windowHandle, out var rect);
		int width = rect.Right - rect.Left;
		int height = rect.Bottom - rect.Top;
		using Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			nint hdc = graphics.GetHdc();
			try
			{
				PrintWindow(windowHandle, hdc, 2u);
			}
			finally
			{
				graphics.ReleaseHdc(hdc);
			}
			foreach (nint item in Popups(windowHandle))
			{
				DrawPopup(graphics, item, rect.Left, rect.Top);
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		bitmap.Save(path, ImageFormat.Png);
		return Path.GetFullPath(path);
	}

	private static object[] ProcessWindows()
	{
		List<object> list = new List<object>();
		char[] array = new char[96];
		uint processId = (uint)Environment.ProcessId;
		nint num = FindWindowExW(0, 0, null, null);
		while (num != 0 && list.Count < 64)
		{
			uint windowThreadProcessId = GetWindowThreadProcessId(num, out var process);
			if (process == processId)
			{
				int classNameW = GetClassNameW(num, array, array.Length);
				GetWindowRect(num, out var rect);
				list.Add(new
				{
					@class = new string(array, 0, Math.Max(0, classNameW)),
					visible = IsWindowVisible(num),
					thread = windowThreadProcessId,
					rect = new int[4]
					{
						rect.Left,
						rect.Top,
						rect.Right - rect.Left,
						rect.Bottom - rect.Top
					}
				});
			}
			num = FindWindowExW(0, num, null, null);
		}
		return list.ToArray();
	}

	private static List<nint> Popups(nint hwnd)
	{
		List<nint> list = new List<nint>();
		uint windowThreadProcessId = GetWindowThreadProcessId(hwnd, out var process);
		char[] array = new char[96];
		nint num = FindWindowExW(0, 0, null, null);
		while (num != 0 && list.Count < 16)
		{
			if (num != hwnd && IsWindowVisible(num) && GetWindowThreadProcessId(num, out process) == windowThreadProcessId)
			{
				int classNameW = GetClassNameW(num, array, array.Length);
				if (new string(array, 0, Math.Max(0, classNameW)).Contains("PopupWindowSiteBridge", StringComparison.Ordinal))
				{
					list.Add(num);
				}
			}
			num = FindWindowExW(0, num, null, null);
		}
		list.Reverse();
		return list;
	}

	private static void DrawPopup(Graphics g, nint popup, int left, int top)
	{
		GetWindowRect(popup, out var rect);
		int num = rect.Right - rect.Left;
		int num2 = rect.Bottom - rect.Top;
		if (num <= 0 || num2 <= 0 || num > 8192 || num2 > 8192)
		{
			return;
		}
		using Bitmap image = new Bitmap(num, num2, PixelFormat.Format32bppRgb);
		using (Graphics graphics = Graphics.FromImage(image))
		{
			nint hdc = graphics.GetHdc();
			try
			{
				PrintWindow(popup, hdc, 2u);
			}
			finally
			{
				graphics.ReleaseHdc(hdc);
			}
		}
		g.DrawImage(image, rect.Left - left, rect.Top - top, num, num2);
	}

	private static string CapturePopups(Window window, string path)
	{
		List<nint> list = Popups(WindowNative.GetWindowHandle(window));
		if (list.Count == 0)
		{
			throw new InvalidOperationException("No menu or flyout is open.");
		}
		int num = int.MaxValue;
		int num2 = int.MaxValue;
		int num3 = int.MinValue;
		int num4 = int.MinValue;
		foreach (nint item in list)
		{
			GetWindowRect(item, out var rect);
			num = Math.Min(num, rect.Left);
			num2 = Math.Min(num2, rect.Top);
			num3 = Math.Max(num3, rect.Right);
			num4 = Math.Max(num4, rect.Bottom);
		}
		using Bitmap bitmap = new Bitmap(Math.Clamp(num3 - num, 1, 8192), Math.Clamp(num4 - num2, 1, 8192), PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.FromArgb(255, 16, 17, 19));
			foreach (nint item2 in list)
			{
				DrawPopup(graphics, item2, num, num2);
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
		bitmap.Save(path, ImageFormat.Png);
		return Path.GetFullPath(path);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private unsafe static bool GetWindowRect(nint window, out Rect rect)
	{
		rect = default;
		int num;
		fixed (Rect* _rect_native = &rect)
		{
			num = __PInvoke(window, _rect_native);
		}
		return num != 0;
		[DllImport("user32.dll", EntryPoint = "GetWindowRect", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __window_native, Rect* __rect_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool PrintWindow(nint window, nint hdc, uint flags)
	{
		return __PInvoke(window, hdc, flags) != 0;
		[DllImport("user32.dll", EntryPoint = "PrintWindow", ExactSpelling = true)]
		static extern int __PInvoke(nint __window_native, nint __hdc_native, uint __flags_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static bool IsWindowVisible(nint window)
	{
		return __PInvoke(window) != 0;
		[DllImport("user32.dll", EntryPoint = "IsWindowVisible", ExactSpelling = true)]
		static extern int __PInvoke(nint __window_native);
	}

	[LibraryImport("user32.dll")]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static uint GetWindowThreadProcessId(nint window, out uint process)
	{
		process = 0u;
		uint result;
		fixed (uint* _process_native = &process)
		{
			result = __PInvoke(window, _process_native);
		}
		return result;
		[DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId", ExactSpelling = true)]
		unsafe static extern uint __PInvoke(nint __window_native, uint* __process_native);
	}

	[LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static nint FindWindowExW(nint parent, nint after, string? className, string? title)
	{
		nint result;
		fixed (char* ptr = &Utf16StringMarshaller.GetPinnableReference(title))
		{
			void* _title_native = ptr;
			fixed (char* ptr2 = &Utf16StringMarshaller.GetPinnableReference(className))
			{
				void* _className_native = ptr2;
				result = __PInvoke(parent, after, (ushort*)_className_native, (ushort*)_title_native);
			}
		}
		return result;
		[DllImport("user32.dll", EntryPoint = "FindWindowExW", ExactSpelling = true)]
		unsafe static extern nint __PInvoke(nint __parent_native, nint __after_native, ushort* __className_native, ushort* __title_native);
	}

	[LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
	[GeneratedCode("Microsoft.Interop.LibraryImportGenerator", "10.0.14.32716")]
	[SkipLocalsInit]
	private unsafe static int GetClassNameW(nint window, [Out] char[] name, int count)
	{
		int result;
		fixed (char* ptr = &ArrayMarshaller<char, char>.ManagedToUnmanagedIn.GetPinnableReference(name))
		{
			void* _name_native = ptr;
			result = __PInvoke(window, (char*)_name_native, count);
		}
		return result;
		[DllImport("user32.dll", EntryPoint = "GetClassNameW", ExactSpelling = true)]
		unsafe static extern int __PInvoke(nint __window_native, char* __name_native, int __count_native);
	}

	public void Dispose()
	{
		_stop.Cancel();
		_activity.SetState(BridgeActivity.BridgeState.Stopped, _name);
	}

	private object CustomInfo(StudioSession s, CustomMeshInfo info)
	{
		string id = info.Id;
		string name = info.Name;
		string meshPath = info.MeshPath;
		int version = info.Version;
		string sourceFile = info.SourceFile;
		Vector3 vector = Coordinates.ViewToGame(info.Bounds.Size);
		return new
		{
			id = id,
			name = name,
			asset = meshPath,
			version = version,
			source = sourceFile,
			size = A(new Vector3(MathF.Abs(vector.X), MathF.Abs(vector.Y), MathF.Abs(vector.Z))),
			pieces = info.Submeshes,
			triangles = info.Triangles,
			uses_in_project = s.CustomMeshUses(info.Hash),
			warnings = info.Warnings,
			import = new
			{
				scale = info.Import.Scale,
				up_axis = info.Import.UpAxis.ToString(),
				pivot = info.Import.Pivot.ToString(),
				yaw = info.Import.Yaw
			},
			materials = info.Materials.Select((CustomMaterial m, int i) => new
			{
				index = i,
				name = m.Name,
				kind = m.Kind.ToString(),
				game_material = m.GameMaterial,
				base_color = new float[4]
				{
					m.BaseColor.X,
					m.BaseColor.Y,
					m.BaseColor.Z,
					m.BaseColor.W
				},
				base_color_texture = m.BaseColorTexture,
				roughness = m.Roughness,
				roughness_texture = m.RoughnessTexture,
				metalness = m.Metalness,
				metalness_texture = m.MetalnessTexture,
				normal_texture = m.NormalTexture,
				normal_strength = m.NormalStrength,
				emissive_color = new float[3]
				{
					m.EmissiveColor.X,
					m.EmissiveColor.Y,
					m.EmissiveColor.Z
				},
				emissive_ev = m.EmissiveEV,
				emissive_texture = m.EmissiveTexture,
				alpha_cutout = m.AlphaCutout,
				alpha_threshold = m.AlphaThreshold,
				double_sided = m.DoubleSided,
				glass_opacity = m.GlassOpacity
			}).ToArray()
		};
	}

	private static CustomImportSettings ImportSettings(JsonElement c, CustomImportSettings basis, Bounds3 source)
	{
		CustomImportSettings customImportSettings = basis;
		float? num = OptFloat(c, "scale");
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			if (valueOrDefault > 0f)
			{
				customImportSettings = customImportSettings with
				{
					Scale = valueOrDefault
				};
			}
		}
		string text = Str(c, "up_axis");
		if (text != null)
		{
			customImportSettings = customImportSettings with
			{
				UpAxis = ((text.Trim().ToUpperInvariant() == "Z") ? CustomUpAxis.Z : CustomUpAxis.Y)
			};
		}
		string text2 = Str(c, "pivot");
		if (text2 != null)
		{
			CustomImportSettings customImportSettings2 = customImportSettings with { };
			CustomImportSettings customImportSettings3 = customImportSettings2;
			CustomPivot pivot;
			switch (text2.ToLowerInvariant())
			{
			case "center":
			case "centre":
				pivot = CustomPivot.Center;
				break;
			case "original":
			case "file":
				pivot = CustomPivot.Original;
				break;
			default:
				pivot = CustomPivot.BottomCenter;
				break;
			}
			customImportSettings3.Pivot = pivot;
			customImportSettings = customImportSettings2;
		}
		num = OptFloat(c, "yaw");
		if (num.HasValue)
		{
			float valueOrDefault2 = num.GetValueOrDefault();
			customImportSettings = customImportSettings with
			{
				Yaw = valueOrDefault2
			};
		}
		bool flag = c.TryGetProperty("import_materials", out var value);
		if (flag)
		{
			JsonValueKind valueKind = value.ValueKind;
			bool flag2 = valueKind - 5 <= JsonValueKind.Object;
			flag = flag2;
		}
		if (flag)
		{
			customImportSettings = customImportSettings with
			{
				ImportMaterials = value.GetBoolean()
			};
		}
		int num2 = Int(c, "max_texture_size", 0);
		if (num2 >= 256)
		{
			customImportSettings = customImportSettings with
			{
				MaxTextureSize = Math.Min(num2, 4096)
			};
		}
		num = OptFloat(c, "height");
		if (num.HasValue)
		{
			float valueOrDefault3 = num.GetValueOrDefault();
			if (valueOrDefault3 > 0f)
			{
				float num3 = ((customImportSettings.UpAxis == CustomUpAxis.Z) ? source.Size.Z : source.Size.Y);
				if (num3 > 1E-06f)
				{
					customImportSettings = customImportSettings with
					{
						Scale = valueOrDefault3 / num3
					};
				}
			}
		}
		return customImportSettings;
	}

	private async Task<object> Custom(StudioSession s, string op, JsonElement c)
	{
		CustomMeshLibrary library = s.CustomMeshes;
		switch (op)
		{
		case "api.custom.list":
			return new
			{
				ok = true,
				folder = library.Directory,
				meshes = (from i in library.List()
					select CustomInfo(s, i)).ToArray()
			};
		case "api.custom.analyze":
		{
			PreparedSource source2 = await Task.Run(() => library.Prepare(Str(c, "path") ?? throw new ArgumentException("path is required.")));
			try
			{
				ModelAnalysis modelAnalysis2 = await Task.Run(() => library.Analyze(source2));
				Vector3 size = modelAnalysis2.SourceBounds.Size;
				return new
				{
					ok = true,
					model = Path.GetFileName(modelAnalysis2.ModelPath),
					name = source2.Name,
					vertices = modelAnalysis2.Vertices,
					triangles = modelAnalysis2.Triangles,
					meshes = modelAnalysis2.Meshes,
					skinned = modelAnalysis2.Skinned,
					detected = new
					{
						scale = modelAnalysis2.Detected.Scale,
						up_axis = modelAnalysis2.Detected.UpAxis.ToString()
					},
					source_size = A(size),
					height_m = ((modelAnalysis2.Detected.UpAxis == CustomUpAxis.Z) ? size.Z : size.Y) * modelAnalysis2.Detected.Scale,
					materials = modelAnalysis2.Materials.Select((CustomMaterial m) => m.Name).ToArray(),
					textures = modelAnalysis2.Textures.ToDictionary((KeyValuePair<string, string> t) => Path.GetFileName(t.Key.Replace('\\', '/')), (KeyValuePair<string, string> t) => t.Value != null),
					warnings = modelAnalysis2.Warnings,
					licence = source2.License
				};
			}
			finally
			{
				if (source2.Unpacked)
				{
					try
					{
						Directory.Delete(source2.Folder, recursive: true);
					}
					catch (IOException)
					{
					}
				}
			}
		}
		case "api.custom.import":
		{
			if (s.Index == null)
			{
				throw new InvalidOperationException("Open the game first.");
			}
			PreparedSource source = await Task.Run(() => library.Prepare(Str(c, "path") ?? throw new ArgumentException("path is required.")));
			try
			{
				ModelAnalysis modelAnalysis = await Task.Run(() => library.Analyze(source));
				CustomImportSettings settings = ImportSettings(c, modelAnalysis.Detected, modelAnalysis.SourceBounds);
				CustomMeshInfo info2 = await Task.Run(() => library.Import(source, Str(c, "name") ?? source.Name, settings));
				return new
				{
					ok = true,
					mesh = CustomInfo(s, info2),
					hint = "Place it with place_objects (asset = mesh.asset), like a game prop."
				};
			}
			catch
			{
				if (source.Unpacked)
				{
					try
					{
						Directory.Delete(source.Folder, recursive: true);
					}
					catch (IOException)
					{
					}
				}
				throw;
			}
		}
		case "api.custom.reimport":
		{
			CustomMeshInfo info6 = Item();
			ModelAnalysis analysis = await Task.Run(() => library.AnalyzeSource(info6.Id));
			CustomMeshInfo customMeshInfo3 = await Task.Run(() => library.Reimport(info6.Id, ImportSettings(c, info6.Import, analysis.SourceBounds)));
			s.CustomMeshChanged(customMeshInfo3.Hash);
			return new
			{
				ok = true,
				mesh = CustomInfo(s, customMeshInfo3)
			};
		}
		case "api.custom.material":
		{
			CustomMeshInfo info3 = Item();
			int num = Int(c, "index", -1);
			if (num < 0)
			{
				string named = Str(c, "material");
				if (named != null)
				{
					num = info3.Materials.ToList().FindIndex((CustomMaterial m) => m.Name.Equals(named, StringComparison.OrdinalIgnoreCase));
				}
			}
			if (num < 0 || num >= info3.Materials.Length)
			{
				throw new ArgumentException($"No material {num}: this mesh has {info3.Materials.Length}.");
			}
			CustomMaterial customMaterial = info3.Materials[num];
			string text = Str(c, "kind");
			if (text != null)
			{
				CustomMaterial customMaterial2 = customMaterial with { };
				if (!Enum.TryParse<CustomMaterialKind>(text, ignoreCase: true, out var result))
				{
					throw new ArgumentException("kind: Standard, Glass or Game.");
				}
				customMaterial2.Kind = result;
				customMaterial = customMaterial2;
			}
			string text2 = Str(c, "game_material");
			if (text2 != null)
			{
				customMaterial = customMaterial with
				{
					GameMaterial = text2,
					Kind = CustomMaterialKind.Game
				};
			}
			Vector4? vector = V("base_color");
			if (vector.HasValue)
			{
				Vector4 valueOrDefault = vector.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					BaseColor = valueOrDefault
				};
			}
			vector = V("emissive_color");
			if (vector.HasValue)
			{
				Vector4 valueOrDefault2 = vector.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					EmissiveColor = new Vector3(valueOrDefault2.X, valueOrDefault2.Y, valueOrDefault2.Z)
				};
			}
			float? num2 = OptFloat(c, "roughness");
			if (num2.HasValue)
			{
				float valueOrDefault3 = num2.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					Roughness = Math.Clamp(valueOrDefault3, 0f, 1f)
				};
			}
			num2 = OptFloat(c, "metalness");
			if (num2.HasValue)
			{
				float valueOrDefault4 = num2.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					Metalness = Math.Clamp(valueOrDefault4, 0f, 1f)
				};
			}
			num2 = OptFloat(c, "normal_strength");
			if (num2.HasValue)
			{
				float valueOrDefault5 = num2.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					NormalStrength = valueOrDefault5
				};
			}
			num2 = OptFloat(c, "emissive_ev");
			if (num2.HasValue)
			{
				float valueOrDefault6 = num2.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					EmissiveEV = Math.Max(0f, valueOrDefault6)
				};
			}
			num2 = OptFloat(c, "alpha_threshold");
			if (num2.HasValue)
			{
				float valueOrDefault7 = num2.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					AlphaThreshold = Math.Clamp(valueOrDefault7, 0f, 1f)
				};
			}
			num2 = OptFloat(c, "glass_opacity");
			if (num2.HasValue)
			{
				float valueOrDefault8 = num2.GetValueOrDefault();
				customMaterial = customMaterial with
				{
					GlassOpacity = Math.Clamp(valueOrDefault8, 0f, 1f)
				};
			}
			if (c.TryGetProperty("alpha_cutout", out var value))
			{
				customMaterial = customMaterial with
				{
					AlphaCutout = value.GetBoolean()
				};
			}
			if (c.TryGetProperty("double_sided", out var value2))
			{
				customMaterial = customMaterial with
				{
					DoubleSided = value2.GetBoolean()
				};
			}
			if (c.TryGetProperty("flip_normal_green", out var value3))
			{
				customMaterial = customMaterial with
				{
					FlipNormalGreen = value3.GetBoolean()
				};
			}
			customMaterial = customMaterial with
			{
				BaseColorTexture = Texture("base_color_texture", customMaterial.BaseColorTexture),
				RoughnessTexture = Texture("roughness_texture", customMaterial.RoughnessTexture),
				MetalnessTexture = Texture("metalness_texture", customMaterial.MetalnessTexture),
				NormalTexture = Texture("normal_texture", customMaterial.NormalTexture),
				EmissiveTexture = Texture("emissive_texture", customMaterial.EmissiveTexture)
			};
			CustomMeshInfo info4 = library.Save(info3 with
			{
				Materials = info3.Materials.SetItem(num, customMaterial)
			});
			_window.CustomMeshEdited(info4);
			return new
			{
				ok = true,
				mesh = CustomInfo(s, info4)
			};
		}
		case "api.custom.rename":
		{
			CustomMeshLibrary customMeshLibrary = library;
			CustomMeshInfo customMeshInfo2 = Item() with { };
			string text3 = Str(c, "name");
			if (text3 == null || text3.Length <= 0)
			{
				throw new ArgumentException("name is required.");
			}
			customMeshInfo2.Name = text3;
			CustomMeshInfo info5 = customMeshLibrary.Save(customMeshInfo2);
			_window.CustomMeshEdited(info5);
			return new
			{
				ok = true,
				mesh = CustomInfo(s, info5)
			};
		}
		case "api.custom.delete":
		{
			CustomMeshInfo customMeshInfo = Item();
			library.Delete(customMeshInfo.Id);
			s.CustomMeshChanged(customMeshInfo.Hash);
			return new
			{
				ok = true,
				deleted = customMeshInfo.Id
			};
		}
		case "api.custom.cook":
		{
			CustomMeshInfo info = Item();
			return new
			{
				ok = true,
				files = (await Task.Run(() => library.Cook(info, s.Index ?? throw new InvalidOperationException("Open the game first.")))).Select((CookedFile f) => new
				{
					path = f.Path,
					kb = f.Bytes.Length / 1024
				}).ToArray()
			};
		}
		default:
			throw new ArgumentException("Unknown command " + op);
		}
		CustomMeshInfo Item()
		{
			return library.Get(Str(c, "id") ?? throw new ArgumentException("id is required.")) ?? throw new KeyNotFoundException("No custom mesh " + Str(c, "id") + " (custom_meshes lists them).");
		}
		Vector4? V(string key)
		{
			if (!c.TryGetProperty(key, out var value4) || value4.ValueKind != JsonValueKind.Array || value4.GetArrayLength() < 3)
			{
				return null;
			}
			return new Vector4(value4[0].GetSingle(), value4[1].GetSingle(), value4[2].GetSingle(), (value4.GetArrayLength() > 3) ? value4[3].GetSingle() : 1f);
		}
	}

	private static object DecalInfo(StudioSession s, CustomDecalInfo info)
	{
		return new
		{
			id = info.Id,
			name = info.Name,
			material = info.MaterialPath,
			source = info.SourceFile,
			pixels = new int[2] { info.Width, info.Height },
			has_alpha = info.HasAlpha,
			size = new float[2]
			{
				R(info.Size),
				R(info.Size * info.Proportions)
			},
			emissive = info.Emissive,
			emissive_ev = (info.Emissive ? new float?(info.EmissiveEV) : ((float?)null)),
			version = info.Version,
			warnings = info.Warnings,
			uses_in_project = s.CustomDecalUses(info.Id)
		};
	}

	private async Task<object> Decals(StudioSession s, string op, JsonElement c)
	{
		CustomDecalLibrary library = s.CustomDecals;
		CustomDecalInfo customDecalInfo2;
		CustomDecalInfo customDecalInfo3;
		string name;
		CustomDecalInfo customDecalInfo7;
		bool flag;
		JsonElement value5;
		CustomDecalInfo customDecalInfo8;
		switch (op)
		{
		case "api.decals.list":
			return new
			{
				ok = true,
				folder = library.Directory,
				decals = (from i in library.List()
					select DecalInfo(s, i)).ToArray()
			};
		case "api.decals.import":
		{
			string path2 = Str(c, "path") ?? throw new ArgumentException("path is required.");
			bool trim2 = !c.TryGetProperty("trim", out var value3) || value3.ValueKind != JsonValueKind.False;
			CustomDecalInfo customDecalInfo6 = await Task.Run(() => library.Import(path2, Str(c, "name"), OptFloat(c, "size"), trim2));
			if (c.TryGetProperty("emissive", out var value4) && value4.ValueKind == JsonValueKind.True)
			{
				customDecalInfo6 = library.Save(customDecalInfo6 with
				{
					Emissive = true,
					EmissiveEV = (OptFloat(c, "emissive_ev") ?? customDecalInfo6.EmissiveEV)
				});
			}
			_window.CustomDecalsChanged(customDecalInfo6.Id);
			return new
			{
				ok = true,
				decal = DecalInfo(s, customDecalInfo6),
				hint = "Place it with add_elements: kind decal, decal = its id (scale defaults to its own size; rotation {pitch: 90, yaw} stands it on a wall)."
			};
		}
		case "api.decals.update":
		{
			customDecalInfo2 = Item();
			customDecalInfo3 = customDecalInfo2 with { };
			if (c.TryGetProperty("id", out var _))
			{
				string text = Str(c, "name");
				if (text != null && text.Length > 0)
				{
					name = text;
					goto IL_03cb;
				}
			}
			name = customDecalInfo2.Name;
			goto IL_03cb;
		}
		case "api.decals.rename":
		{
			CustomDecalInfo customDecalInfo5 = library.Rename(Item().Id, Str(c, "new_name") ?? Str(c, "name") ?? throw new ArgumentException("name is required."));
			_window.CustomDecalsChanged(customDecalInfo5.Id);
			return new
			{
				ok = true,
				decal = DecalInfo(s, customDecalInfo5)
			};
		}
		case "api.decals.replace":
		{
			CustomDecalInfo info2 = Item();
			string path = Str(c, "path") ?? throw new ArgumentException("path is required.");
			bool trim = !c.TryGetProperty("trim", out var value2) || value2.ValueKind != JsonValueKind.False;
			CustomDecalInfo info3 = await Task.Run(() => library.ReplaceImage(info2.Id, path, trim));
			_window.CustomDecalsChanged(info2.Id);
			return new
			{
				ok = true,
				decal = DecalInfo(s, info3)
			};
		}
		case "api.decals.delete":
		{
			CustomDecalInfo customDecalInfo4 = Item();
			library.Delete(customDecalInfo4.Id);
			_window.CustomDecalsChanged(customDecalInfo4.Id);
			return new
			{
				ok = true,
				deleted = customDecalInfo4.Id
			};
		}
		case "api.decals.cook":
		{
			CustomDecalInfo info = Item();
			return new
			{
				ok = true,
				files = (await Task.Run(() => library.Cook(info))).Select((CookedFile f) => new
				{
					path = f.Path,
					bytes = f.Bytes.Length
				}).ToArray()
			};
		}
		case "api.decals.select":
		{
			CustomDecalInfo customDecalInfo = Item();
			_window.ShowAddCategory("Decal");
			_window.SelectDecal(customDecalInfo.Id);
			return new
			{
				ok = true
			};
		}
		default:
			{
				throw new ArgumentException("Unknown command " + op);
			}
			IL_03cb:
			customDecalInfo3.Name = name;
			customDecalInfo3.Size = OptFloat(c, "size") ?? customDecalInfo2.Size;
			customDecalInfo7 = customDecalInfo3;
			flag = c.TryGetProperty("emissive", out value5);
			if (flag)
			{
				JsonValueKind valueKind = value5.ValueKind;
				bool flag2 = valueKind - 5 <= JsonValueKind.Object;
				flag = flag2;
			}
			customDecalInfo7.Emissive = (flag ? value5.GetBoolean() : customDecalInfo2.Emissive);
			customDecalInfo3.EmissiveEV = OptFloat(c, "emissive_ev") ?? customDecalInfo2.EmissiveEV;
			customDecalInfo8 = customDecalInfo3;
			if (customDecalInfo8 != customDecalInfo2)
			{
				customDecalInfo8 = library.Save(customDecalInfo8);
			}
			_window.CustomDecalsChanged(customDecalInfo2.Id);
			return new
			{
				ok = true,
				decal = DecalInfo(s, customDecalInfo8)
			};
		}
		CustomDecalInfo Item()
		{
			return library.Resolve(Str(c, "id") ?? Str(c, "name") ?? throw new ArgumentException("id is required.")) ?? throw new KeyNotFoundException("No custom decal " + (Str(c, "id") ?? Str(c, "name")) + " (api.decals.list lists them).");
		}
	}

	private Task<object> FxApi(StudioSession s, string op, JsonElement c)
	{
		switch (op)
		{
		case "api.fx.state":
			return Task.FromResult(s.EffectsState());
		case "api.fx.play":
		{
			if (c.TryGetProperty("on", out var value3))
			{
				_window.SetPlayEffects(value3.GetBoolean());
			}
			if (c.TryGetProperty("range", out var value4))
			{
				s.EffectRange = Math.Clamp(value4.GetSingle(), 5f, 400f);
			}
			if (c.TryGetProperty("exposure", out var value5))
			{
				_window.SetEffectExposure(value5.GetSingle());
			}
			if (c.TryGetProperty("gradient_exposure", out var value6))
			{
				_window.SetLightGradientExposure(value6.GetSingle());
			}
			return Task.FromResult((object)new
			{
				ok = true,
				on = s.PlayEffects,
				range = s.EffectRange
			});
		}
		case "api.fx.preview":
		{
			if (c.TryGetProperty("stop", out var value) && value.GetBoolean())
			{
				s.PreviewEffect(null);
				return Task.FromResult((object)new
				{
					ok = true
				});
			}
			string text2 = Str(c, "path") ?? throw new ArgumentException("path is required (a .particle or .effect of the game).");
			if (s.Index == null || !s.Index.Contains(text2))
			{
				throw new FileNotFoundException("The game has no " + text2 + " (search_assets finds effects and particle systems).");
			}
			Vector3? gamePosition = ((c.TryGetProperty("position", out var value2) && value2.ValueKind == JsonValueKind.Array && value2.GetArrayLength() == 3) ? new Vector3?(new Vector3(value2[0].GetSingle(), value2[1].GetSingle(), value2[2].GetSingle())) : ((Vector3?)null));
			s.PreviewEffect(text2, gamePosition);
			return Task.FromResult((object)new
			{
				ok = true,
				preview = text2,
				hint = "It plays in front of the camera until api.fx.preview stop:true; screenshot shows it."
			});
		}
		case "api.fx.choose":
		{
			string path = Str(c, "path") ?? throw new ArgumentException("path is required.");
			JsonElement value7;
			return Task.FromResult((object)new
			{
				ok = _window.ChooseVfx(path, !c.TryGetProperty("preview", out value7) || value7.GetBoolean()),
				preview = s.EffectPreviewPath
			});
		}
		case "api.fx.hover":
			return Hover();
		case "api.fx.info":
		{
			string text = Str(c, "path") ?? throw new ArgumentException("path is required.");
			GameArchiveIndex index = s.Index ?? throw new InvalidOperationException("Open a game installation first.");
			if (text.EndsWith(".effect", StringComparison.OrdinalIgnoreCase))
			{
				FxEffect fxEffect = index.ReadEffect(text) ?? throw new FileNotFoundException("No effect " + text);
				float length = fxEffect.Length;
				(float, float)? loop = fxEffect.Loop;
				object loop2;
				if (loop.HasValue)
				{
					(float, float) valueOrDefault = loop.GetValueOrDefault();
					loop2 = new float[2] { valueOrDefault.Item1, valueOrDefault.Item2 };
				}
				else
				{
					loop2 = null;
				}
				return Task.FromResult((object)new
				{
					ok = true,
					path = text,
					seconds = length,
					loop = (float[])loop2,
					particles = fxEffect.Particles.Select((FxEffectParticles i) => new
					{
						system = i.System,
						begins = i.Begin,
						lasts = i.Duration,
						drawable = Drawable(index.ReadParticleSystem(i.System))
					}).ToArray(),
					sounds = fxEffect.Sounds.Select((FxEffectSound i) => new
					{
						@event = i.Event,
						at = i.Begin
					}).ToArray(),
					lights = fxEffect.Lights.Length,
					not_shown = fxEffect.Skipped
				});
			}
			FxSystem fxSystem = index.ReadParticleSystem(text) ?? throw new FileNotFoundException("No particle system " + text);
			return Task.FromResult((object)new
			{
				ok = true,
				path = text,
				one_shot = fxSystem.OneShot,
				hidden_beyond = fxSystem.AutoHideDistance,
				drawable = Drawable(fxSystem),
				emitters = fxSystem.Emitters.Select((FxEmitter e) => new
				{
					name = e.Name,
					drawer = e.Drawer.ToString(),
					shader = e.Material.Shader.ToString(),
					template = e.Material.Template,
					max_particles = e.MaxParticles,
					loops = e.Loops,
					modules = e.Modules.Select((FxModule m) => m.Kind.ToString()).ToArray(),
					textures = e.Material.Textures.Values.ToArray(),
					meshes = e.Meshes
				}).ToArray()
			});
		}
		default:
			throw new ArgumentException("Unknown command " + op);
		}
		async Task<object> Hover()
		{
			if (c.TryGetProperty("stop", out var value8) && value8.GetBoolean())
			{
				await _window.HoverVfxAsync(null);
				return new
				{
					ok = true
				};
			}
			string text3 = Str(c, "path");
			bool flag = text3 == null;
			if (!flag)
			{
				flag = await _window.HoverVfxAsync(text3, c.TryGetProperty("pointer", out var value9) && value9.GetBoolean());
			}
			return new
			{
				ok = flag,
				hover = _window.EffectHoverState()
			};
		}
	}

	private static string Drawable(FxSystem? system)
	{
		if (system == null)
		{
			return "unreadable";
		}
		int value = system.Emitters.Count((FxEmitter e) => e.Drawable);
		return $"{value} of {system.Emitters.Length} emitters";
	}

	private static object GameSoundInfo(GameSoundEvent e)
	{
		return new
		{
			name = e.Name,
			playable = e.Playable,
			recordings = e.Variations,
			looping = e.Looping,
			min_seconds = e.MinDuration,
			max_seconds = e.MaxDuration,
			heard_up_to = e.MaxAttenuation,
			tags = e.Tags
		};
	}

	private async Task<object> GameSoundsApi(StudioSession s, string op, JsonElement c)
	{
		GameSounds sounds;
		switch (op)
		{
		case "api.gamesounds.state":
			var (playing, emitters_heard, seconds, hearing) = _window.GameAudioState();
			return new
			{
				ok = true,
				loaded = (s.GameSoundsReady != null),
				loading = s.GameSoundsLoading,
				error = s.GameSoundsError,
				playing = playing,
				seconds = seconds,
				hearing = hearing,
				emitters_heard = emitters_heard
			};
		case "api.gamesounds.stop":
			await _window.ListenGameEventAsync(null);
			return new
			{
				ok = true
			};
		case "api.gamesounds.hear":
		{
			_window.SetHearGameSounds(!c.TryGetProperty("on", out var value5) || value5.GetBoolean());
			return new
			{
				ok = true
			};
		}
		default:
			sounds = (await s.GameSoundsAsync()) ?? throw new InvalidOperationException(s.GameSoundsError);
			switch (op)
			{
			case "api.gamesounds.search":
			{
				string text = Str(c, "text") ?? "";
				string tag = Str(c, "tag");
				int num = (c.TryGetProperty("limit", out var value3) ? Math.Clamp(value3.GetInt32(), 1, 500) : 60);
				bool all = c.TryGetProperty("unplayable", out var value4) && value4.GetBoolean();
				string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
				List<GameSoundEvent> list = sounds.Events.Where((GameSoundEvent gameSoundEvent2) => (all || gameSoundEvent2.Playable) && words.All((string w) => gameSoundEvent2.Name.Contains(w, StringComparison.OrdinalIgnoreCase) || gameSoundEvent2.Tags.Any((string t) => t.Contains(w, StringComparison.OrdinalIgnoreCase))) && (tag == null || gameSoundEvent2.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))).OrderBy((GameSoundEvent gameSoundEvent2) => gameSoundEvent2.Name, StringComparer.Ordinal).ToList();
				return new
				{
					ok = true,
					total = list.Count,
					events = list.Take(num).Select(GameSoundInfo).ToArray(),
					hint = ((list.Count > num) ? "More match: narrow the text, or raise limit." : null)
				};
			}
			case "api.gamesounds.info":
			{
				GameSoundEvent gameSoundEvent = Event();
				GameSoundPlan gameSoundPlan = sounds.Plan(gameSoundEvent.Name, Random.Shared);
				return new
				{
					ok = true,
					sound = GameSoundInfo(gameSoundEvent),
					one_play = gameSoundPlan?.Clips.Select((GameSoundClip clip) => new
					{
						media = clip.Media,
						gain = clip.Gain,
						starts_at = clip.PlayAt,
						loops = clip.Loop
					}).ToArray(),
					another_play_may_differ = gameSoundPlan?.Rerolls
				};
			}
			case "api.gamesounds.play":
			{
				GameSoundEvent e = Event();
				if (!e.Playable)
				{
					throw new InvalidOperationException(e.Name + " plays no recording (it only stops or sets something).");
				}
				if (_window.GameAudioState().Event == e.Name)
				{
					await _window.ListenGameEventAsync(null);
				}
				float volume = ((c.TryGetProperty("volume", out var value) && value.ValueKind == JsonValueKind.Number) ? Math.Clamp(value.GetSingle(), 0f, 1f) : 1f);
				await _window.ListenGameEventAsync(e.Name, restart: false, volume);
				return new
				{
					ok = true,
					sound = GameSoundInfo(e),
					hint = (e.Looping ? "It loops: api.gamesounds.stop ends it." : null)
				};
			}
			case "api.gamesounds.emitters":
			{
				float range = (c.TryGetProperty("range", out var value2) ? Math.Clamp(value2.GetSingle(), 1f, 2000f) : 150f);
				Vector3 eye = Coordinates.ViewToGame(s.Camera.Eye);
				var emitters = (from tuple2 in (from tuple2 in s.SoundEmitters(eye, range)
						orderby Vector3.Distance(tuple2.Position, eye)
						select tuple2).Take(200)
					select new
					{
						id = tuple2.Id,
						plays = tuple2.Event,
						playable = (sounds.Find(tuple2.Event)?.Playable ?? false),
						position = new float[3]
						{
							tuple2.Position.X,
							tuple2.Position.Y,
							tuple2.Position.Z
						},
						distance = Vector3.Distance(tuple2.Position, eye),
						radius = tuple2.Radius
					}).ToArray();
				return new
				{
					ok = true,
					emitters = emitters
				};
			}
			case "api.gamesounds.decode":
			{
				GameSoundEvent e = Event();
				GameSoundPlan plan = sounds.Plan(e.Name, Random.Shared) ?? throw new InvalidOperationException(e.Name + " plays no recording.");
				var clips = await Task.Run(() => plan.Clips.Select((GameSoundClip clip) =>
				{
					GamePcm gamePcm = sounds.Decode(clip.Media, 60.0);
					double num2 = 0.0;
					float[] samples = gamePcm.Samples;
					foreach (float value6 in samples)
					{
						num2 = Math.Max(num2, Math.Abs(value6));
					}
					return new
					{
						media = clip.Media,
						seconds = gamePcm.Duration,
						channels = gamePcm.Channels,
						rate = gamePcm.Rate,
						peak = num2
					};
				}).ToArray());
				return new
				{
					ok = true,
					sound = GameSoundInfo(e),
					clips = clips
				};
			}
			default:
				throw new ArgumentException("Unknown command " + op);
			}
		}
		GameSoundEvent Event()
		{
			return sounds.Find(Str(c, "event") ?? Str(c, "name") ?? throw new ArgumentException("event is required.")) ?? throw new KeyNotFoundException("The game has no sound event named " + (Str(c, "event") ?? Str(c, "name")) + " (api.gamesounds.search finds them).");
		}
	}

	private static object MaterialJson(CustomMaterial m)
	{
		return new
		{
			kind = m.Kind.ToString(),
			base_color = new float[4]
			{
				m.BaseColor.X,
				m.BaseColor.Y,
				m.BaseColor.Z,
				m.BaseColor.W
			},
			base_color_texture = m.BaseColorTexture,
			roughness = m.Roughness,
			roughness_texture = m.RoughnessTexture,
			roughness_channel = m.RoughnessChannel,
			invert_roughness = m.InvertRoughness,
			metalness = m.Metalness,
			metalness_texture = m.MetalnessTexture,
			metalness_channel = m.MetalnessChannel,
			normal_texture = m.NormalTexture,
			normal_strength = m.NormalStrength,
			flip_normal_green = m.FlipNormalGreen,
			emissive_color = new float[3]
			{
				m.EmissiveColor.X,
				m.EmissiveColor.Y,
				m.EmissiveColor.Z
			},
			emissive_ev = m.EmissiveEV,
			emissive_texture = m.EmissiveTexture,
			alpha_cutout = m.AlphaCutout,
			alpha_threshold = m.AlphaThreshold,
			double_sided = m.DoubleSided,
			glass_opacity = m.GlassOpacity,
			game_material = m.GameMaterial,
			multilayer_setup = m.MultilayerSetup,
			multilayer_mask = m.MultilayerMask,
			base_material = m.BaseMaterial,
			parameters = (m.Parameters.IsDefault ? ImmutableArray<MaterialParameter>.Empty : m.Parameters).Select((MaterialParameter p) => new
			{
				name = p.Name,
				type = p.Type.ToString(),
				value = ParameterValue(p),
				resource_type = ((p.Type == MaterialParameterType.Resource) ? p.ResourceType : null)
			}).ToArray()
		};
	}

	private static object? ParameterValue(MaterialParameter p)
	{
		switch (p.Type)
		{
		case MaterialParameterType.Float:
		case MaterialParameterType.Bool:
			return (p.Numbers.Length > 0) ? p.Numbers[0] : 0f;
		case MaterialParameterType.Color:
		case MaterialParameterType.Vector:
			return p.Numbers.ToArray();
		default:
			return p.Text;
		}
	}

	private static CustomMaterial MaterialFrom(StudioSession s, JsonElement c, CustomMaterial basis)
	{
		CustomMaterial customMaterial = basis;
		string text = Str(c, "kind");
		if (text != null)
		{
			CustomMaterial customMaterial2 = customMaterial with { };
			CustomMaterial customMaterial3 = customMaterial2;
			CustomMaterialKind kind;
			switch (text.Trim().ToLowerInvariant())
			{
			case "standard":
			case "pbr":
				kind = CustomMaterialKind.Standard;
				break;
			case "glass":
				kind = CustomMaterialKind.Glass;
				break;
			case "multilayer":
			case "multilayered":
				kind = CustomMaterialKind.Multilayer;
				break;
			case "game":
				kind = CustomMaterialKind.Game;
				break;
			case "advanced":
			case "instance":
				kind = CustomMaterialKind.Instance;
				break;
			default:
				throw new ArgumentException("kind: Standard, Glass, Multilayer, Game or Instance.");
			}
			customMaterial3.Kind = kind;
			customMaterial = customMaterial2;
		}
		float[] array = Numbers("base_color");
		if (array != null && array.Length >= 3)
		{
			customMaterial = customMaterial with
			{
				BaseColor = new Vector4(array[0], array[1], array[2], (array.Length > 3) ? array[3] : 1f)
			};
		}
		float[] array2 = Numbers("emissive_color");
		if (array2 != null && array2.Length >= 3)
		{
			customMaterial = customMaterial with
			{
				EmissiveColor = new Vector3(array2[0], array2[1], array2[2])
			};
		}
		customMaterial = customMaterial with
		{
			Name = (Str(c, "name") ?? customMaterial.Name),
			BaseColorTexture = Keep(Texture("base_color_texture"), customMaterial.BaseColorTexture),
			Roughness = (OptFloat(c, "roughness") ?? customMaterial.Roughness),
			RoughnessTexture = Keep(Texture("roughness_texture"), customMaterial.RoughnessTexture),
			RoughnessChannel = Int(c, "roughness_channel", customMaterial.RoughnessChannel),
			InvertRoughness = (c.TryGetProperty("invert_roughness", out var value) ? value.GetBoolean() : customMaterial.InvertRoughness),
			Metalness = (OptFloat(c, "metalness") ?? customMaterial.Metalness),
			MetalnessTexture = Keep(Texture("metalness_texture"), customMaterial.MetalnessTexture),
			MetalnessChannel = Int(c, "metalness_channel", customMaterial.MetalnessChannel),
			NormalTexture = Keep(Texture("normal_texture"), customMaterial.NormalTexture),
			NormalStrength = (OptFloat(c, "normal_strength") ?? customMaterial.NormalStrength),
			FlipNormalGreen = (c.TryGetProperty("flip_normal_green", out var value2) ? value2.GetBoolean() : customMaterial.FlipNormalGreen),
			EmissiveEV = (OptFloat(c, "emissive_ev") ?? customMaterial.EmissiveEV),
			EmissiveTexture = Keep(Texture("emissive_texture"), customMaterial.EmissiveTexture),
			AlphaCutout = (c.TryGetProperty("alpha_cutout", out var value3) ? value3.GetBoolean() : customMaterial.AlphaCutout),
			AlphaThreshold = (OptFloat(c, "alpha_threshold") ?? customMaterial.AlphaThreshold),
			DoubleSided = (c.TryGetProperty("double_sided", out var value4) ? value4.GetBoolean() : customMaterial.DoubleSided),
			GlassOpacity = (OptFloat(c, "glass_opacity") ?? customMaterial.GlassOpacity),
			GameMaterial = (Str(c, "game_material") ?? customMaterial.GameMaterial),
			MultilayerSetup = (Str(c, "multilayer_setup") ?? customMaterial.MultilayerSetup),
			MultilayerMask = (Str(c, "multilayer_mask") ?? customMaterial.MultilayerMask),
			BaseMaterial = (Str(c, "base_material") ?? customMaterial.BaseMaterial)
		};
		if (c.TryGetProperty("parameters", out var value5) && value5.ValueKind == JsonValueKind.Array)
		{
			List<MaterialParameter> list = (customMaterial.Parameters.IsDefault ? ImmutableArray<MaterialParameter>.Empty : customMaterial.Parameters).ToList();
			foreach (JsonElement item in value5.EnumerateArray())
			{
				string name = Str(item, "name") ?? throw new ArgumentException("A parameter needs a name.");
				list.RemoveAll((MaterialParameter q) => q.Name == name);
				if (item.TryGetProperty("remove", out var value6) && value6.GetBoolean())
				{
					continue;
				}
				if (!Enum.TryParse<MaterialParameterType>(Str(item, "type") ?? "Float", ignoreCase: true, out var result))
				{
					throw new ArgumentException("type: Float, Color, Vector, Resource, Name or Bool.");
				}
				MaterialParameterType materialParameterType = result;
				item.TryGetProperty("value", out var value7);
				MaterialParameter materialParameter = new MaterialParameter(name, materialParameterType)
				{
					ResourceType = (Str(item, "resource_type") ?? "ITexture")
				};
				MaterialParameter materialParameter2;
				switch (value7.ValueKind)
				{
				case JsonValueKind.Array:
					materialParameter2 = materialParameter with
					{
						Numbers = ImmutableCollectionsMarshal.AsImmutableArray((from x in value7.EnumerateArray()
							select x.GetSingle()).ToArray())
					};
					break;
				case JsonValueKind.Number:
					materialParameter2 = materialParameter with
					{
						Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[1] { value7.GetSingle() })
					};
					break;
				case JsonValueKind.True:
				case JsonValueKind.False:
					materialParameter2 = materialParameter with
					{
						Numbers = ImmutableCollectionsMarshal.AsImmutableArray(new float[1] { value7.GetBoolean() ? 1 : 0 })
					};
					break;
				case JsonValueKind.String:
					if (materialParameterType == MaterialParameterType.Resource)
					{
						string text2 = value7.GetString();
						if (text2 != null && File.Exists(text2))
						{
							materialParameter2 = materialParameter with
							{
								Text = "file:" + (s.AddMaterialTexture(text2) ?? throw new InvalidDataException(s.Error))
							};
							break;
						}
					}
					materialParameter2 = materialParameter with
					{
						Text = (value7.GetString() ?? "")
					};
					break;
				default:
					materialParameter2 = materialParameter with
					{
						Numbers = ImmutableCollectionsMarshal.AsImmutableArray(Enumerable.Repeat(0f, MaterialParameter.NumberCount(materialParameterType)).ToArray())
					};
					break;
				}
				materialParameter = materialParameter2;
				list.Add(materialParameter.Validated());
			}
			customMaterial = customMaterial with
			{
				Parameters = ImmutableCollectionsMarshal.AsImmutableArray(list.ToArray())
			};
		}
		return customMaterial;
		static string? Keep(string? text3, string? result2)
		{
			if (text3 != null)
			{
				if (text3.Length != 0)
				{
					return text3;
				}
				return null;
			}
			return result2;
		}
		float[]? Numbers(string key)
		{
			if (!c.TryGetProperty(key, out var value8) || value8.ValueKind != JsonValueKind.Array)
			{
				return null;
			}
			return (from x in value8.EnumerateArray()
				select x.GetSingle()).ToArray();
		}
		string? Texture(string key)
		{
			if (!c.TryGetProperty(key, out var value8))
			{
				return null;
			}
			if (value8.ValueKind == JsonValueKind.Null)
			{
				return "";
			}
			string text3 = value8.GetString() ?? "";
			if (text3.Length == 0 || MaterialStore.IsTextureName(text3))
			{
				return text3;
			}
			return s.AddMaterialTexture(text3) ?? throw new InvalidDataException(s.Error);
		}
	}

	private Task<object> Materials(StudioSession s, string op, JsonElement c)
	{
		object result;
		switch (op)
		{
		case "api.materials.bank":
			result = new
			{
				ok = true,
				folder = s.MaterialBank.Root,
				materials = (from a in s.BankMaterials()
					select new
					{
						id = a.Id,
						name = a.Name,
						category = a.Category,
						source = a.Source,
						tags = a.Tags,
						version = a.Version,
						material = MaterialJson(a.Material)
					}).ToArray()
			};
			break;
		case "api.materials.project":
			result = new
			{
				ok = true,
				materials = (from m in s.Document.Materials.Values.OrderBy((ProjectMaterial m) => m.Name, StringComparer.Ordinal)
					select new
					{
						id = m.Id,
						name = m.Name,
						bank_id = m.BankId,
						worn_by = s.Document.ObjectsWearing(m.Id).ToArray(),
						material = MaterialJson(m.Material)
					}).ToArray(),
				dressed = s.DressedObjects.ToDictionary((KeyValuePair<string, ulong> p) => p.Key, (KeyValuePair<string, ulong> p) => p.Value.ToString("x16"))
			};
			break;
		case "api.materials.slots":
		{
			string id = Str(c, "id") ?? throw new ArgumentException("id is required.");
			bool flag = s.CanWearMaterials(id, out string reason);
			result = new
			{
				ok = true,
				id = id,
				can_change = flag,
				reason = (flag ? null : reason),
				slots = (from x in s.SlotsOf(id)
					select new
					{
						name = x.Slot.Name,
						wears = x.Slot.Material,
						local = x.Slot.Local,
						parts = x.Slot.Parts,
						project_material = x.Worn?.Id,
						project_material_name = x.Worn?.Name
					}).ToArray()
			};
			break;
		}
		case "api.materials.texture":
			result = new
			{
				ok = true,
				texture = (s.AddMaterialTexture(Str(c, "path") ?? throw new ArgumentException("path is required.")) ?? throw new InvalidDataException(s.Error))
			};
			break;
		case "api.materials.create":
		{
			string name = Str(c, "name") ?? "Material";
			CustomMaterial material2 = MaterialDefinitions.Validated(MaterialFrom(s, c, new CustomMaterial(name)
			{
				BaseColor = new Vector4(0.75f, 0.75f, 0.75f, 1f),
				Roughness = 0.5f
			}));
			if (Str(c, "target") == "project")
			{
				ProjectMaterial projectMaterial = new ProjectMaterial(ProjectMaterial.NewId(), name, material2);
				s.AddProjectMaterial(projectMaterial);
				result = new
				{
					ok = (s.Error.Length == 0),
					error = s.Error,
					id = projectMaterial.Id
				};
			}
			else
			{
				MaterialAsset materialAsset = s.SaveBankMaterial(new MaterialAsset(MaterialAsset.NewId(name), name, material2)
				{
					Category = (Str(c, "category") ?? "")
				}) ?? throw new InvalidDataException(s.Error);
				result = new
				{
					ok = true,
					id = materialAsset.Id
				};
			}
			break;
		}
		case "api.materials.update":
		{
			string text7 = Str(c, "id") ?? throw new ArgumentException("id is required.");
			if (s.Document.Materials.TryGetValue(text7, out ProjectMaterial value6))
			{
				s.UpdateProjectMaterial(value6 with
				{
					Name = (Str(c, "name") ?? value6.Name),
					Material = MaterialDefinitions.Validated(MaterialFrom(s, c, value6.Material))
				});
				result = new
				{
					ok = (s.Error.Length == 0),
					error = s.Error,
					id = text7
				};
			}
			else
			{
				MaterialAsset materialAsset3 = s.MaterialBank.Get(text7) ?? throw new KeyNotFoundException("No material " + text7 + " in the bank or the project.");
				MaterialAsset materialAsset4 = s.SaveBankMaterial(materialAsset3 with
				{
					Name = (Str(c, "name") ?? materialAsset3.Name),
					Category = (Str(c, "category") ?? materialAsset3.Category),
					Material = MaterialFrom(s, c, materialAsset3.Material)
				}) ?? throw new InvalidDataException(s.Error);
				result = new
				{
					ok = true,
					id = materialAsset4.Id,
					version = materialAsset4.Version
				};
			}
			break;
		}
		case "api.materials.delete":
		{
			string text6 = Str(c, "id") ?? throw new ArgumentException("id is required.");
			if (s.Document.Materials.ContainsKey(text6))
			{
				s.RemoveProjectMaterial(text6);
			}
			else
			{
				s.DeleteBankMaterial(text6);
			}
			result = new
			{
				ok = (s.Error.Length == 0),
				error = s.Error
			};
			break;
		}
		case "api.materials.import":
		{
			bool editable = !c.TryGetProperty("editable", out var value5) || value5.GetBoolean();
			string text4 = Str(c, "path");
			MaterialAsset materialAsset2;
			if (text4 != null)
			{
				materialAsset2 = s.ImportMaterialFileToBank(text4, editable, Str(c, "category") ?? "");
			}
			else
			{
				string text5 = Str(c, "id") ?? throw new ArgumentException("path (a .mi/.mt) or id and slot are required.");
				MeshReference meshReference = s.Document.TryGetObject(text5)?.Mesh ?? throw new KeyNotFoundException("No mesh object " + text5);
				materialAsset2 = s.ImportSlotToBank(meshReference.Hash, Str(c, "slot") ?? throw new ArgumentException("slot is required."), editable, Str(c, "name"), Str(c, "category") ?? "");
			}
			result = (((object)materialAsset2 == null) ? ((object)new
			{
				ok = false,
				error = s.Error
			}) : ((object)new
			{
				ok = true,
				id = materialAsset2.Id,
				name = materialAsset2.Name,
				material = MaterialJson(materialAsset2.Material)
			}));
			break;
		}
		case "api.materials.apply":
		{
			string[] ids2 = Ids(c);
			string text8 = Str(c, "slot");
			string slot = ((text8 != null && text8 != "*") ? text8 : null);
			string text9 = ((c.TryGetProperty("restore", out var value7) && value7.GetBoolean()) ? null : (Str(c, "material") ?? throw new ArgumentException("material (a bank id or a project m: id) or restore:true is required.")));
			IReadOnlyList<string> readOnlyList;
			if (text9 == null)
			{
				readOnlyList = s.ApplyMaterial(ids2, slot, null);
			}
			else
			{
				readOnlyList = (text9.StartsWith("m:", StringComparison.Ordinal) ? s.ApplyMaterial(ids2, slot, text9) : s.ApplyBankMaterial(ids2, slot, text9));
			}
			result = new
			{
				ok = (readOnlyList.Count > 0),
				error = s.Error,
				status = s.Status,
				ids = readOnlyList
			};
			break;
		}
		case "api.materials.try":
		{
			if (c.TryGetProperty("clear", out var value3) && value3.GetBoolean())
			{
				s.TryMaterial(null);
				result = new
				{
					ok = true
				};
				break;
			}
			string[] ids = Ids(c);
			string text = Str(c, "slot");
			string text2 = ((text != null && text != "*") ? text : null);
			string text3 = Str(c, "material") ?? throw new ArgumentException("material (a bank id, a project m: id or a game .mi/.mt path) is required.");
			CustomMaterial material = (s.Document.Materials.TryGetValue(text3, out ProjectMaterial value4) ? value4.Material : (s.MaterialBank.Get(text3)?.Material ?? s.Index?.ImportMaterialFile(text3, editable: false).Material ?? throw new KeyNotFoundException("No material " + text3)));
			StudioSession studioSession = s;
			object slots;
			if (text2 != null)
			{
				IReadOnlyCollection<string> readOnlyCollection = new _003C_003Ez__ReadOnlySingleElementList<string>(text2);
				slots = readOnlyCollection;
			}
			else
			{
				slots = null;
			}
			StudioSession.MaterialTrial materialTrial = studioSession.TrialOf(ids, (IReadOnlyCollection<string>?)slots, material) ?? throw new InvalidDataException("This material cannot be drawn.");
			s.TryMaterial(materialTrial, _materialTrialOwner);
			result = new
			{
				ok = true,
				signature = materialTrial.Signature
			};
			break;
		}
		case "api.materials.slot_at":
		{
			Vector2 vector = _window.ViewportPixels();
			Vector2 pixel;
			if (c.TryGetProperty("pixel", out var value))
			{
				pixel = new Vector2(value[0].GetSingle(), value[1].GetSingle());
			}
			else
			{
				pixel = (c.TryGetProperty("fraction", out var value2) ? (vector * new Vector2(value2[0].GetSingle(), value2[1].GetSingle())) : (vector / 2f));
			}
			(string, string)? tuple = s.SlotAt(pixel, vector);
			result = new
			{
				ok = tuple.HasValue,
				id = tuple?.Item1,
				slot = tuple?.Item2
			};
			break;
		}
		default:
			throw new ArgumentException("Unknown command " + op);
		}
		return Task.FromResult(result);
	}

	private static string[] Ids(JsonElement c)
	{
		if (!c.TryGetProperty("ids", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			string text = Str(c, "id");
			if (text == null)
			{
				throw new ArgumentException("ids (or id) is required.");
			}
			return new string[1] { text };
		}
		return (from i in value.EnumerateArray()
			select i.GetString() ?? "").ToArray();
	}

	private async Task<object> MeshEdit(StudioSession s, ViewportController v, string op, JsonElement c)
	{
		if (op == "api.meshedit.begin")
		{
			string id = Str(c, "id") ?? s.SelectedId ?? throw new InvalidOperationException("id: the mesh to edit");
			if (!s.BeginMeshEditing(id))
			{
				return new
				{
					ok = false,
					error = s.Error
				};
			}
			string text = Str(c, "mode");
			if (text != null)
			{
				s.MeshSelectMode = Mode(text);
			}
			await WaitEdited(s);
			return Info(s);
		}
		if (op == "api.meshedit.end")
		{
			s.EndMeshEditing();
			return new
			{
				ok = true
			};
		}
		string text2 = Str(c, "id");
		if (text2 != null && text2 != s.MeshEditId && !s.BeginMeshEditing(text2))
		{
			return new
			{
				ok = false,
				error = s.Error
			};
		}
		if (s.MeshEditId == null)
		{
			throw new InvalidOperationException("Start with api.meshedit.begin {id}.");
		}
		await WaitEdited(s);
		string text3 = Str(c, "mode");
		if (text3 != null)
		{
			s.MeshSelectMode = Mode(text3);
		}
		if (c.TryGetProperty("select", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			Select(s, value);
		}
		switch (op)
		{
		case "api.meshedit.info":
			return Info(s);
		case "api.meshedit.select":
			return new
			{
				ok = true,
				selected = SelectionJson(s)
			};
		case "api.meshedit.faces":
		{
			EditableMesh mesh = s.MeshEditResult;
			Matrix4x4 model2 = Model(s);
			ImmutableArray<PartIndices> selection = (s.MeshSelectedFaces.IsDefaultOrEmpty ? MeshSelection.Group(MeshSelection.AllFaces(mesh)) : s.MeshSelectedFaces);
			int count = Int(c, "limit", 60);
			return new
			{
				ok = true,
				count = MeshSelection.Count(selection),
				faces = MeshSelection.Flatten(selection).Take(count).Select(((int Part, int Index) x) =>
				{
					EditablePart editablePart = mesh.Parts[x.Part];
					Vector3 v2 = editablePart.FaceCross(x.Index) * editablePart.WindingSign();
					return new
					{
						part = x.Part,
						face = x.Index,
						center = A(Game(Vector3.Transform(editablePart.FaceCenter(x.Index), model2))),
						normal = A(GameDirection(Vector3.TransformNormal(EditablePart.Unit(v2), model2))),
						area = R(v2.Length() / 2f)
					};
				})
					.ToArray()
			};
		}
		case "api.meshedit.cut_opening":
		{
			Vector3 p = OptV3(c, "center") ?? throw new ArgumentException("center: [x, y, z], a point of the surface to open (game space)");
			float num = Float(c, "width");
			float num2 = Float(c, "height");
			float num3 = OptFloat(c, "depth") ?? s.CutDepth;
			bool jambs = !c.TryGetProperty("jambs", out var value4) || value4.GetBoolean();
			EditableMesh meshEditResult = s.MeshEditResult;
			Matrix4x4 model = Model(s);
			Matrix4x4.Invert(model, out var result);
			Vector3 vector4 = Vector3.Transform(Coordinates.GameToView(p), result);
			Vector3? vector2 = OptV3(c, "normal");
			Vector3 normal;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault3 = vector2.GetValueOrDefault();
				normal = EditablePart.Unit(Vector3.TransformNormal(Coordinates.GameToView(valueOrDefault3), result));
			}
			else
			{
				(int Part, int Face) tuple = NearestFace(meshEditResult, vector4) ?? throw new InvalidOperationException("The mesh has no face.");
				int item = tuple.Part;
				int item2 = tuple.Face;
				normal = EditablePart.Unit(meshEditResult.Parts[item].FaceCross(item2) * meshEditResult.Parts[item].WindingSign());
				Vector3 vector5 = Vector3.Transform(s.Camera.Eye, result);
				if (Vector3.Dot(normal, vector5 - vector4) < 0f)
				{
					normal = -normal;
				}
			}
			Vector3 value5 = Vector3.Cross(EditablePart.Unit(Vector3.TransformNormal(Coordinates.GameToView(OptV3(c, "up") ?? Vector3.UnitZ), result)), normal);
			value5 = ((value5.LengthSquared() < 1E-06f) ? EditablePart.Unit(Vector3.Cross(Vector3.UnitX, normal)) : Vector3.Normalize(value5));
			Vector3 vector6 = Vector3.Normalize(Vector3.Cross(normal, value5));
			float num4 = Vector3.TransformNormal(value5, model).Length();
			float num5 = Vector3.TransformNormal(vector6, model).Length();
			float num6 = Vector3.TransformNormal(normal, model).Length();
			CutBoxOp op2 = StudioSession.CutOp(vector4, value5, vector6, normal, num / num4, num2 / num5, num3 / num6, jambs);
			int before = meshEditResult.TriangleCount;
			if (!s.MeshEditDo(op2))
			{
				return new
				{
					ok = false,
					error = s.Error
				};
			}
			await WaitEdited(s);
			return new
			{
				ok = true,
				faces_before = before,
				faces = s.MeshEditResult?.TriangleCount,
				normal = A(GameDirection(Vector3.TransformNormal(normal, model))),
				info = Info(s)
			};
		}
		case "api.meshedit.transform":
		{
			ImmutableArray<PartIndices> meshSelectedVertices = s.MeshSelectedVertices;
			if (meshSelectedVertices.IsDefaultOrEmpty)
			{
				throw new InvalidOperationException("Select vertices or faces first (select: {...}).");
			}
			Vector3? vector2 = OptV3(c, "pivot");
			Vector3 vector11;
			if (!vector2.HasValue)
			{
				vector11 = s.MeshSelectionCenter ?? Vector3.Zero;
			}
			else
			{
				Vector3 valueOrDefault5 = vector2.GetValueOrDefault();
				vector11 = Coordinates.GameToView(valueOrDefault5);
			}
			Vector3 vector12 = vector11;
			vector2 = OptV3(c, "offset");
			Vector3 vector13;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault6 = vector2.GetValueOrDefault();
				vector13 = Coordinates.GameToView(valueOrDefault6);
			}
			else
			{
				vector13 = Vector3.Zero;
			}
			Vector3 vector14 = vector13;
			vector2 = OptV3(c, "rotation");
			Quaternion quaternion;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault7 = vector2.GetValueOrDefault();
				quaternion = Quaternion.CreateFromAxisAngle(Vector3.UnitY, valueOrDefault7.Z * (float)Math.PI / 180f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, valueOrDefault7.X * (float)Math.PI / 180f) * Quaternion.CreateFromAxisAngle(-Vector3.UnitZ, valueOrDefault7.Y * (float)Math.PI / 180f);
			}
			else
			{
				quaternion = Quaternion.Identity;
			}
			Quaternion quaternion2 = quaternion;
			Vector3 scales2;
			if (c.TryGetProperty("scale", out var value14))
			{
				scales2 = ((value14.ValueKind == JsonValueKind.Number) ? new Vector3(value14.GetSingle()) : ViewScale(V3(value14)));
			}
			else
			{
				scales2 = Vector3.One;
			}
			Matrix4x4 viewDelta = Matrix4x4.CreateTranslation(-vector12) * Matrix4x4.CreateScale(scales2) * Matrix4x4.CreateFromQuaternion(quaternion2) * Matrix4x4.CreateTranslation(vector12 + vector14);
			if (!s.MeshEditTransformView(viewDelta))
			{
				return new
				{
					ok = false,
					error = s.Error
				};
			}
			return new
			{
				ok = true,
				moved = MeshSelection.Count(meshSelectedVertices),
				info = Info(s)
			};
		}
		case "api.meshedit.delete_faces":
			return await Do(s, new DeleteFacesOp(Faces(s)));
		case "api.meshedit.extrude":
		{
			Vector3? vector2 = OptV3(c, "direction");
			Vector3? vector3;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault2 = vector2.GetValueOrDefault();
				vector3 = Vector3.TransformNormal(Coordinates.GameToView(valueOrDefault2), Inverse(s));
			}
			else
			{
				vector3 = null;
			}
			Vector3? direction = vector3;
			return await Do(s, new ExtrudeFacesOp(Faces(s), Float(c, "distance"), direction));
		}
		case "api.meshedit.subdivide":
			return await Do(s, new SubdivideFacesOp(Faces(s)));
		case "api.meshedit.flip":
			return await Do(s, new FlipFacesOp(Faces(s)));
		case "api.meshedit.two_sided":
		{
			JsonElement value15;
			return await Do(s, (c.TryGetProperty("all", out value15) && value15.GetBoolean()) ? new TwoSidedOp(ImmutableArray<PartIndices>.Empty, All: true) : new TwoSidedOp(Faces(s)));
		}
		case "api.meshedit.normals":
		{
			JsonElement value6;
			return await Do(s, new NormalsOp(Faces(s), !c.TryGetProperty("smooth", out value6) || value6.GetBoolean()));
		}
		case "api.meshedit.set_part":
			return await Do(s, new MoveFacesToPartOp(Faces(s), Int(c, "part", -1)));
		case "api.meshedit.uv_project":
		{
			ImmutableArray<PartIndices> immutableArray = Faces(s);
			EditableMesh meshEditResult2 = s.MeshEditResult;
			Matrix4x4 matrix = Inverse(s);
			Vector3? vector2 = OptV3(c, "axis");
			Vector3 vector7;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault4 = vector2.GetValueOrDefault();
				vector7 = EditablePart.Unit(Vector3.TransformNormal(Coordinates.GameToView(valueOrDefault4), matrix));
			}
			else
			{
				Vector3 zero = Vector3.Zero;
				foreach (var (index, face) in MeshSelection.Flatten(immutableArray))
				{
					zero += meshEditResult2.Parts[index].FaceCross(face) * meshEditResult2.Parts[index].WindingSign();
				}
				vector7 = EditablePart.Unit(zero);
			}
			Vector3 value7 = Vector3.Cross(EditablePart.Unit(Vector3.TransformNormal(Vector3.UnitY, matrix)), vector7);
			value7 = ((value7.LengthSquared() < 1E-06f) ? EditablePart.Unit(Vector3.Cross(Vector3.UnitZ, vector7)) : Vector3.Normalize(value7));
			Vector3 vector8 = -Vector3.Normalize(Vector3.Cross(vector7, value7));
			float num7 = OptFloat(c, "rotation").GetValueOrDefault() * (float)Math.PI / 180f;
			if (num7 != 0f)
			{
				Quaternion rotation = Quaternion.CreateFromAxisAngle(vector7, num7);
				value7 = Vector3.Transform(value7, rotation);
				vector8 = Vector3.Transform(vector8, rotation);
			}
			int num8 = (from x in MeshSelection.Flatten(immutableArray)
				select x.Part).FirstOrDefault();
			float value8 = ((meshEditResult2.Parts.Count > num8) ? meshEditResult2.Parts[num8].TexelDensity() : 1f);
			Vector2 scale;
			if (c.TryGetProperty("scale", out var value9))
			{
				scale = ((value9.ValueKind == JsonValueKind.Number) ? new Vector2(value9.GetSingle()) : new Vector2(value9[0].GetSingle(), value9[1].GetSingle()));
			}
			else
			{
				scale = new Vector2(value8);
			}
			Vector2 offset = (c.TryGetProperty("offset", out var value10) ? new Vector2(value10[0].GetSingle(), value10[1].GetSingle()) : Vector2.Zero);
			return await Do(s, new UvProjectOp(immutableArray, Vector3.Zero, value7, vector8, scale, offset, Int(c, "channel", 0)));
		}
		case "api.meshedit.uv_transform":
		{
			ImmutableArray<PartIndices> faces = Faces(s);
			EditableMesh meshEditResult3 = s.MeshEditResult;
			int channel = Int(c, "channel", 0);
			Vector2 vector9 = (c.TryGetProperty("pivot", out var value11) ? new Vector2(value11[0].GetSingle(), value11[1].GetSingle()) : UvCenter(meshEditResult3, faces, channel));
			Vector2 scales;
			if (c.TryGetProperty("scale", out var value12))
			{
				scales = ((value12.ValueKind == JsonValueKind.Number) ? new Vector2(value12.GetSingle()) : new Vector2(value12[0].GetSingle(), value12[1].GetSingle()));
			}
			else
			{
				scales = Vector2.One;
			}
			Vector2 vector10 = (c.TryGetProperty("offset", out var value13) ? new Vector2(value13[0].GetSingle(), value13[1].GetSingle()) : Vector2.Zero);
			float radians = OptFloat(c, "rotation").GetValueOrDefault() * (float)Math.PI / 180f;
			Matrix3x2 matrix2 = Matrix3x2.CreateTranslation(-vector9) * Matrix3x2.CreateScale(scales) * Matrix3x2.CreateRotation(radians) * Matrix3x2.CreateTranslation(vector9 + vector10);
			return await Do(s, new UvTransformOp(faces, matrix2, channel));
		}
		case "api.meshedit.add_faces":
		{
			if (!c.TryGetProperty("corners", out var _))
			{
				if (!s.MeshCreateFace(Int(c, "part", -1)))
				{
					return new
					{
						ok = false,
						error = s.Error
					};
				}
				await WaitEdited(s);
				return Info(s);
			}
			if (!c.TryGetProperty("corners", out var value17) || value17.ValueKind != JsonValueKind.Array)
			{
				throw new ArgumentException("corners: [[x, y, z], ...], three per face (game space)");
			}
			Matrix4x4 inverse = Inverse(s);
			ImmutableArray<Vector3> corners = (from e in value17.EnumerateArray()
				select Vector3.Transform(Coordinates.GameToView(V3(e)), inverse)).ToImmutableArray();
			Vector3? vector2 = OptV3(c, "facing");
			Vector3? vector15;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault8 = vector2.GetValueOrDefault();
				vector15 = Vector3.TransformNormal(Coordinates.GameToView(valueOrDefault8), inverse);
			}
			else
			{
				vector15 = null;
			}
			Vector3? facing = vector15;
			return await Do(s, new AddTrianglesOp(Int(c, "part", 0), corners, facing));
		}
		case "api.meshedit.revert":
		{
			string id2 = s.MeshEditId;
			MeshEditDefinition edit = s.Document.Project.Changes.Added[id2].MeshEdit;
			if (!s.ApplyDocument(() =>
			{
				s.Document.SetMeshEdit(id2, edit with
				{
					Ops = ImmutableArray<MeshEditOp>.Empty
				}, "Revert mesh edit");
			}))
			{
				return new
				{
					ok = false,
					error = s.Error
				};
			}
			await WaitEdited(s);
			return Info(s);
		}
		case "api.meshedit.click":
		{
			Vector2 pixel = Pixel(c, "pixel") ?? throw new ArgumentException("pixel: [x, y]");
			Vector2 viewportPixels = v.ViewportPixels;
			Vector2? vector = Pixel(c, "to");
			if (vector.HasValue)
			{
				Vector2 valueOrDefault = vector.GetValueOrDefault();
				if (!s.BeginMeshCut(pixel, viewportPixels))
				{
					return new
					{
						ok = false,
						error = "No surface of the mesh under that pixel."
					};
				}
				s.UpdateMeshCut(valueOrDefault, viewportPixels);
				bool cut = s.EndMeshCut();
				await WaitEdited(s);
				return new
				{
					ok = cut,
					info = Info(s)
				};
			}
			s.MeshEditClick(pixel, viewportPixels, c.TryGetProperty("additive", out var value2) && value2.GetBoolean(), c.TryGetProperty("subtract", out var value3) && value3.GetBoolean());
			return new
			{
				ok = true,
				selected = SelectionJson(s)
			};
		}
		default:
			throw new InvalidOperationException("Unknown mesh edit command: " + op);
		}
	}

	private static Vector2? Pixel(JsonElement c, string name)
	{
		if (!c.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() < 2)
		{
			return null;
		}
		return new Vector2(value[0].GetSingle(), value[1].GetSingle());
	}

	private static MeshSelectMode Mode(string mode)
	{
		if (!mode.StartsWith("v", StringComparison.OrdinalIgnoreCase))
		{
			return MeshSelectMode.Face;
		}
		return MeshSelectMode.Vertex;
	}

	private static async Task WaitEdited(StudioSession s)
	{
		for (int i = 0; i < 600; i++)
		{
			string meshEditId = s.MeshEditId;
			if (meshEditId == null || (!s.MeshEditLoading(meshEditId) && (!s.MeshEditing || s.MeshEditError(meshEditId) != null || !s.MeshEditStale)))
			{
				break;
			}
			await Task.Delay(30);
		}
		string meshEditId2 = s.MeshEditId;
		if (meshEditId2 != null)
		{
			string text = s.MeshEditError(meshEditId2);
			if (text != null)
			{
				throw new InvalidOperationException(text);
			}
		}
		string meshEditId3 = s.MeshEditId;
		if (meshEditId3 != null && s.MeshEditLoading(meshEditId3))
		{
			throw new TimeoutException("The mesh is still loading: try again.");
		}
	}

	private async Task<object> Do(StudioSession s, MeshEditOp op)
	{
		int before = s.MeshEditResult?.TriangleCount ?? 0;
		if (!s.MeshEditDo(op))
		{
			return new
			{
				ok = false,
				error = s.Error
			};
		}
		await WaitEdited(s);
		return new
		{
			ok = true,
			done = op.Describe(),
			faces_before = before,
			faces = s.MeshEditResult?.TriangleCount,
			selected = SelectionJson(s)
		};
	}

	private static Vector3 ViewScale(Vector3 game)
	{
		return new Vector3(game.X, game.Z, game.Y);
	}

	private static ImmutableArray<PartIndices> Faces(StudioSession s)
	{
		ImmutableArray<PartIndices> meshSelectedFaces = s.MeshSelectedFaces;
		if (meshSelectedFaces.IsDefaultOrEmpty)
		{
			throw new InvalidOperationException("Select faces first (select: {...}).");
		}
		return meshSelectedFaces;
	}

	private static Matrix4x4 Model(StudioSession s)
	{
		return s.Document.TryGetObject(s.MeshEditId).Transform.ViewMatrix;
	}

	private static Matrix4x4 Inverse(StudioSession s)
	{
		Matrix4x4.Invert(Model(s), out var result);
		return result;
	}

	private static Vector3 Game(Vector3 view)
	{
		return Coordinates.ViewToGame(view);
	}

	private static Vector3 GameDirection(Vector3 view)
	{
		return EditablePart.Unit(Coordinates.ViewToGame(view));
	}

	private static Vector2 UvCenter(EditableMesh mesh, ImmutableArray<PartIndices> faces, int channel)
	{
		Vector2 vector = default;
		int i = 0;
		using (IEnumerator<(int, int)> enumerator = MeshSelection.Flatten(MeshSelection.VerticesOfFaces(mesh, faces)).GetEnumerator())
		{
			List<Vector2> list2;
			List<Vector2> list;
			int index2;
			for (; enumerator.MoveNext(); list2 = list, vector += list2[index2], i++)
			{
				int index;
				(index, index2) = enumerator.Current;
				if (channel == 1)
				{
					List<Vector2> uv = mesh.Parts[index].Uv1;
					if (uv != null)
					{
						list = uv;
						continue;
					}
				}
				list = mesh.Parts[index].Uv0;
			}
		}
		if (i <= 0)
		{
			return Vector2.Zero;
		}
		return vector / i;
	}

	private static (int Part, int Face)? NearestFace(EditableMesh mesh, Vector3 point)
	{
		(int, int)? result = null;
		float num = float.PositiveInfinity;
		for (int i = 0; i < mesh.Parts.Count; i++)
		{
			for (int j = 0; j < mesh.Parts[i].TriangleCount; j++)
			{
				(int A, int B, int C) tuple = mesh.Parts[i].Triangle(j);
				int item = tuple.A;
				int item2 = tuple.B;
				int item3 = tuple.C;
				float num2 = Vector3.DistanceSquared(ClosestOnTriangle(point, mesh.Parts[i].Positions[item], mesh.Parts[i].Positions[item2], mesh.Parts[i].Positions[item3]), point);
				if (num2 < num)
				{
					num = num2;
					result = (i, j);
				}
			}
		}
		return result;
	}

	private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
	{
		Vector3 vector = b - a;
		Vector3 vector2 = c - a;
		Vector3 vector3 = p - a;
		float num = Vector3.Dot(vector, vector3);
		float num2 = Vector3.Dot(vector2, vector3);
		if (num <= 0f && num2 <= 0f)
		{
			return a;
		}
		Vector3 vector4 = p - b;
		float num3 = Vector3.Dot(vector, vector4);
		float num4 = Vector3.Dot(vector2, vector4);
		if (num3 >= 0f && num4 <= num3)
		{
			return b;
		}
		float num5 = num * num4 - num3 * num2;
		if (num5 <= 0f && num >= 0f && num3 <= 0f)
		{
			return a + vector * (num / (num - num3));
		}
		Vector3 vector5 = p - c;
		float num6 = Vector3.Dot(vector, vector5);
		float num7 = Vector3.Dot(vector2, vector5);
		if (num7 >= 0f && num6 <= num7)
		{
			return c;
		}
		float num8 = num6 * num2 - num * num7;
		if (num8 <= 0f && num2 >= 0f && num7 <= 0f)
		{
			return a + vector2 * (num2 / (num2 - num7));
		}
		float num9 = num3 * num7 - num6 * num4;
		if (num9 <= 0f && num4 - num3 >= 0f && num6 - num7 >= 0f)
		{
			return b + (c - b) * ((num4 - num3) / (num4 - num3 + (num6 - num7)));
		}
		float num10 = 1f / (num9 + num8 + num5);
		return a + vector * (num8 * num10) + vector2 * (num5 * num10);
	}

	private static void Select(StudioSession s, JsonElement select)
	{
		EditableMesh editableMesh = s.MeshEditResult ?? throw new InvalidOperationException("The mesh is still loading.");
		Matrix4x4.Invert(Model(s), out var result);
		bool flag = select.TryGetProperty("additive", out var value) && value.GetBoolean();
		bool subtract = select.TryGetProperty("subtract", out var value2) && value2.GetBoolean();
		string text = Str(select, "mode");
		if (text != null)
		{
			s.MeshSelectMode = Mode(text);
		}
		bool flag2 = s.MeshSelectMode == MeshSelectMode.Face;
		ImmutableArray<PartIndices> immutableArray;
		switch ((Str(select, "by") ?? "all").ToLowerInvariant())
		{
		case "none":
			s.MeshSelectNone();
			return;
		case "all":
			immutableArray = (flag2 ? MeshSelection.Group(MeshSelection.AllFaces(editableMesh)) : MeshSelection.Group(editableMesh.Parts.SelectMany((EditablePart p, int i) => from v in MeshSelection.UsedVertices(p)
				select (i: i, v: v))));
			break;
		case "box":
		{
			Vector3 position = Coordinates.GameToView(OptV3(select, "center") ?? throw new ArgumentException("select.center: [x, y, z]"));
			Vector3 vector;
			if (select.TryGetProperty("size", out var value4))
			{
				vector = ((value4.ValueKind == JsonValueKind.Number) ? new Vector3(value4.GetSingle()) : V3(value4));
			}
			else
			{
				vector = new Vector3(1f);
			}
			float angle = OptFloat(select, "yaw").GetValueOrDefault() * (float)Math.PI / 180f;
			Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
			Vector3[] array = new Vector3[3]
			{
				Vector3.Transform(Vector3.UnitX, rotation),
				Vector3.UnitY,
				Vector3.Transform(Vector3.UnitZ, rotation)
			};
			Vector3 vector2 = new Vector3(vector.X, vector.Z, vector.Y) / 2f;
			Vector3[] array2 = new Vector3[3];
			float[] array3 = new float[3];
			for (int num = 0; num < 3; num++)
			{
				Vector3 vector3 = Vector3.TransformNormal(array[num], result);
				float num2 = vector3.Length();
				array2[num] = vector3 / num2;
				array3[num] = vector2[num] * num2;
			}
			Quaternion rotation2 = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(array2[0].X, array2[0].Y, array2[0].Z, 0f, array2[1].X, array2[1].Y, array2[1].Z, 0f, array2[2].X, array2[2].Y, array2[2].Z, 0f, 0f, 0f, 0f, 1f)));
			Vector3 center = Vector3.Transform(position, result);
			immutableArray = (flag2 ? MeshSelection.FacesInBox(editableMesh, center, rotation2, new Vector3(array3[0], array3[1], array3[2])) : MeshSelection.VerticesInBox(editableMesh, center, rotation2, new Vector3(array3[0], array3[1], array3[2])));
			break;
		}
		case "facing":
		{
			Vector3 direction = EditablePart.Unit(Vector3.TransformNormal(Coordinates.GameToView(OptV3(select, "direction") ?? throw new ArgumentException("select.direction: [x, y, z]")), result));
			ImmutableArray<PartIndices> immutableArray2 = MeshSelection.FacesFacing(editableMesh, direction, OptFloat(select, "angle") ?? 30f, (s.MeshSelectedFaces.IsDefaultOrEmpty || !flag) ? default(ImmutableArray<PartIndices>) : s.MeshSelectedFaces);
			immutableArray = (flag2 ? immutableArray2 : MeshSelection.VerticesOfFaces(editableMesh, immutableArray2));
			break;
		}
		case "ray":
		{
			Vector3 origin = Vector3.Transform(Coordinates.GameToView(OptV3(select, "origin") ?? throw new ArgumentException("select.origin")), result);
			Vector3 direction2 = Vector3.TransformNormal(Coordinates.GameToView(OptV3(select, "direction") ?? throw new ArgumentException("select.direction")), result);
			(int, int, float) tuple = MeshSelection.Raycast(editableMesh, origin, direction2) ?? throw new InvalidOperationException("The ray misses the mesh.");
			immutableArray = ImmutableCollectionsMarshal.AsImmutableArray(new PartIndices[1]
			{
				new PartIndices(tuple.Item1, ImmutableCollectionsMarshal.AsImmutableArray(new int[1] { tuple.Item2 }))
			});
			if (!flag2)
			{
				immutableArray = MeshSelection.VerticesOfFaces(editableMesh, immutableArray);
			}
			break;
		}
		case "part":
		{
			int part = Int(select, "part", 0);
			if (part < 0 || part >= editableMesh.Parts.Count)
			{
				throw new ArgumentException("select.part: 0 to " + (editableMesh.Parts.Count - 1));
			}
			immutableArray = (flag2 ? MeshSelection.Group(from f in Enumerable.Range(0, editableMesh.Parts[part].TriangleCount)
				select (part: part, f: f)) : MeshSelection.Group(from v in MeshSelection.UsedVertices(editableMesh.Parts[part])
				select (part: part, v: v)));
			break;
		}
		case "faces":
		case "vertices":
		case "indices":
		{
			if (!select.TryGetProperty("items", out var value3))
			{
				throw new ArgumentException("select.items: [[part, index], ...]");
			}
			immutableArray = MeshSelection.Group(from e in value3.EnumerateArray()
				select (e[0].GetInt32(), e[1].GetInt32()));
			break;
		}
		default:
			throw new ArgumentException("select.by: all, none, box, facing, ray, part or items");
		}
		s.MeshSelect(immutableArray, flag, subtract);
		string text2 = Str(select, "grow");
		if (!(text2 == "linked"))
		{
			if (text2 == "coplanar")
			{
				s.MeshSelectLinked(coplanar: true);
			}
		}
		else
		{
			s.MeshSelectLinked(coplanar: false);
		}
	}

	private static object SelectionJson(StudioSession s)
	{
		string mode = s.MeshSelectMode.ToString().ToLowerInvariant();
		int count = MeshSelection.Count(s.MeshSelected);
		int faces = MeshSelection.Count(s.MeshSelectedFaces);
		int vertices = MeshSelection.Count(s.MeshSelectedVertices);
		Vector3? meshSelectionCenter = s.MeshSelectionCenter;
		object center;
		if (meshSelectionCenter.HasValue)
		{
			Vector3 valueOrDefault = meshSelectionCenter.GetValueOrDefault();
			center = A(Game(valueOrDefault));
		}
		else
		{
			center = null;
		}
		return new
		{
			mode = mode,
			count = count,
			faces = faces,
			vertices = vertices,
			center = (float[])center
		};
	}

	private object Info(StudioSession s)
	{
		string meshEditId = s.MeshEditId;
		ScenePlacement scenePlacement = s.Document.TryGetObject(meshEditId);
		EditableMesh meshEditResult = s.MeshEditResult;
		EditableSource source = s.EditedSource(meshEditId);
		MeshEditDefinition meshEditDefinition = (s.Document.Project.Changes.Added.TryGetValue(meshEditId, out AuthoredPlacement value) ? value.MeshEdit : null);
		MeshReference mesh = scenePlacement.Mesh;
		IReadOnlyDictionary<string, string[]> slots = (((object)mesh == null) ? null : s.Index?.PartSlots(mesh.Hash));
		object bounds = null;
		if (meshEditResult != null)
		{
			Matrix4x4 model = scenePlacement.Transform.ViewMatrix;
			Bounds3 b = meshEditResult.Bounds;
			Vector3[] source2 = (from i in Enumerable.Range(0, 8)
				select Game(Vector3.Transform(new Vector3(((i & 1) == 0) ? b.Min.X : b.Max.X, ((i & 2) == 0) ? b.Min.Y : b.Max.Y, ((i & 4) == 0) ? b.Min.Z : b.Max.Z), model))).ToArray();
			bounds = new
			{
				min = A(source2.Aggregate(Vector3.Min)),
				max = A(source2.Aggregate(Vector3.Max))
			};
		}
		return new
		{
			ok = true,
			id = meshEditId,
			name = scenePlacement.Name,
			mesh = (source?.Path ?? scenePlacement.Mesh?.Path),
			error = s.MeshEditError(meshEditId),
			loading = s.MeshEditLoading(meshEditId),
			faces = meshEditResult?.TriangleCount,
			vertices = meshEditResult?.VertexCount,
			bounds = bounds,
			parts = meshEditResult?.Parts.Select((EditablePart p, int i) =>
			{
				int chunk = p.Chunk;
				int triangleCount = p.TriangleCount;
				int vertexCount = p.VertexCount;
				IReadOnlyDictionary<string, string[]> readOnlyDictionary = slots;
				return new
				{
					part = i,
					chunk = chunk,
					faces = triangleCount,
					vertices = vertexCount,
					slots = ((readOnlyDictionary != null) ? readOnlyDictionary.ToDictionary((KeyValuePair<string, string[]> a) => a.Key, (KeyValuePair<string, string[]> a) =>
					{
						if ((object)source != null && p.Chunk < source.SurfaceParts.Length)
						{
							int num = source.SurfaceParts[p.Chunk];
							if (num >= 0 && num < a.Value.Length)
							{
								return a.Value[num];
							}
						}
						return (string)null;
					}) : null)
				};
			}).ToArray(),
			operations = (((object)meshEditDefinition == null) ? Array.Empty<string>() : (from o in MeshEdits.Ops(meshEditDefinition)
				select o.Describe()).ToArray()),
			selected = SelectionJson(s)
		};
	}

	private object ExecuteNif(string op, JsonElement c, StudioSession s)
	{
		switch (op)
		{
		case "api.nif.types":
			return new
			{
				ok = true,
				types = NifCatalog.Types
			};
		case "api.node_ref":
		{
			string id2 = Text("id");
			ScenePlacement scenePlacement = s.Document.TryGetObject(id2) ?? throw new InvalidDataException("Unknown object.");
			if (c.TryGetProperty("value", out var value2))
			{
				s.Document.SetNodeReference(id2, value2.GetString() ?? "");
			}
			if (c.TryGetProperty("generate", out var value3) && value3.GetBoolean())
			{
				s.Document.SetNodeReference(id2, NodeReferences.Generated(s.Document.Project.Id, id2, scenePlacement.Name));
			}
			SourcePlacement original = scenePlacement.Original;
			return new
			{
				ok = true,
				id = id2,
				reference = (((object)original == null) ? NodeReferences.Of(s.Document.Project, id2) : s.Index?.ReadNodeReference(original.Source)),
				hash = scenePlacement.Original?.QuestPrefabRef
			};
		}
		case "api.nif.add":
		{
			NifType nifType = NifCatalog.Get(Text("type"));
			NifInteraction interaction = new NifInteraction(nifType.Id)
			{
				SettingsJson = (c.TryGetProperty("settings", out var value) ? value.GetRawText() : "{}")
			};
			AuthoredElement element = new AuthoredElement(AuthoredElement.NewId(), Str(c, "name") ?? nifType.Name, new ElementProperties(ElementKind.NativeInteraction)
			{
				Interaction = interaction
			}, new PlacementTransform(V3(c.GetProperty("position")), Rotation(c) ?? Quaternion.Identity, Vector3.One));
			string id = s.Document.AddElement(element);
			s.Select(id);
			return new
			{
				ok = true,
				id = id
			};
		}
		case "api.nif.link":
			s.Document.LinkNifProp(Text("id"), Text("field"), Text("target"));
			return new
			{
				ok = true
			};
		case "api.nif.import":
			return new
			{
				ok = (s.ImportNif(File.ReadAllText(Text("path"))).Count > 0),
				error = s.Error,
				ids = s.SelectedIds
			};
		case "api.nif.export":
			return new
			{
				ok = true,
				path = NifExporter.Write(s.Document.Project, Text("path"))
			};
		case "api.nif.project":
			return new
			{
				ok = true,
				project = NifProjectFormat.Export(s.Document.Project, requireReferences: false)
			};
		case "api.nif.helpers":
			return new
			{
				ok = true,
				helpers = from h in NifPlacementHelper.Read(File.ReadAllText(Text("path")))
					select new { h.Name, h.Type }
			};
		case "api.nif.place_helper":
		{
			NifPlacementHelper helper = NifPlacementHelper.Read(File.ReadAllText(Text("path"))).Single((NifPlacementHelper h) => h.Name == Text("name"));
			string text = s.PlaceNifHelper(helper, new PlacementTransform(V3(c.GetProperty("position")), Rotation(c) ?? Quaternion.Identity, Vector3.One));
			return new
			{
				ok = (text != null),
				id = text,
				error = s.Error,
				created = s.SelectedIds
			};
		}
		default:
			throw new InvalidDataException("Unknown NIF operation: " + op);
		}
		string Text(string key)
		{
			return c.GetProperty(key).GetString();
		}
	}

	private static NavAgent AgentOf(JsonElement c, NavAgent fallback)
	{
		string text = Str(c, "agent")?.ToLowerInvariant();
		switch (text)
		{
		case null:
			return fallback;
		case "people":
		case "human":
			return NavAgent.Human;
		case "vehicles":
		case "vehicle":
			return NavAgent.Vehicle;
		default:
			throw new ArgumentException("agent: people or vehicles, not " + text);
		}
	}

	private static NavZoneKind ZoneKindOf(string kind)
	{
		switch (kind.ToLowerInvariant())
		{
		case "rebuild":
			return NavZoneKind.Rebuild;
		case "block":
			return NavZoneKind.Block;
		case "walkable":
			return NavZoneKind.Walkable;
		case "area":
		case "kind":
			return NavZoneKind.Area;
		default:
			throw new ArgumentException("kind: rebuild, block, walkable or area");
		}
	}

	private static NavArea AreaOf(string area)
	{
		switch (area.ToLowerInvariant())
		{
		case "regular":
			return NavArea.Regular;
		case "road":
			return NavArea.Road;
		case "pavement":
			return NavArea.Pavement;
		case "terrain":
			return NavArea.Terrain;
		case "stairs":
			return NavArea.Stairs;
		case "crouch":
		case "crouchable":
			return NavArea.Crouchable;
		case "drones":
			return NavArea.Drones;
		default:
			throw new ArgumentException("area: regular, road, pavement, terrain, stairs, crouch or drones");
		}
	}

	private static NavAgents AgentsOf(string agents)
	{
		switch (agents.ToLowerInvariant())
		{
		case "both":
		case "all":
			return NavAgents.Both;
		case "people":
		case "human":
			return NavAgents.Human;
		case "vehicles":
		case "vehicle":
			return NavAgents.Vehicle;
		default:
			throw new ArgumentException("agents: both, people or vehicles");
		}
	}

	private static object ZoneJson(NavZone z)
	{
		string id = z.Id;
		string name = z.Name;
		string kind = z.Kind.ToString().ToLowerInvariant();
		float[] position = A(z.Position);
		float[] size = A(z.Size);
		float yaw = R(z.Yaw);
		NavZoneKind kind2 = z.Kind;
		bool flag = (uint)(kind2 - 2) <= 1u;
		string area = (flag ? z.Area.ToString().ToLowerInvariant() : null);
		string agents;
		if (z.Agents == NavAgents.Both)
		{
			agents = "both";
		}
		else
		{
			agents = ((z.Agents == NavAgents.Vehicle) ? "vehicles" : "people");
		}
		return new { id, name, kind, position, size, yaw, area, agents };
	}

	private static NavZone WithArguments(NavZone zone, JsonElement c)
	{
		string text = Str(c, "kind");
		if (text != null)
		{
			zone = zone with
			{
				Kind = ZoneKindOf(text)
			};
		}
		Vector3? vector = OptV3(c, "position");
		if (vector.HasValue)
		{
			Vector3 valueOrDefault = vector.GetValueOrDefault();
			zone = zone with
			{
				Position = valueOrDefault
			};
		}
		vector = OptV3(c, "size");
		if (vector.HasValue)
		{
			Vector3 valueOrDefault2 = vector.GetValueOrDefault();
			zone = zone with
			{
				Size = valueOrDefault2
			};
		}
		float? num = OptFloat(c, "yaw");
		if (num.HasValue)
		{
			float valueOrDefault3 = num.GetValueOrDefault();
			zone = zone with
			{
				Yaw = valueOrDefault3
			};
		}
		string text2 = Str(c, "area");
		if (text2 != null)
		{
			zone = zone with
			{
				Area = AreaOf(text2)
			};
		}
		string text3 = Str(c, "agents");
		if (text3 != null)
		{
			zone = zone with
			{
				Agents = AgentsOf(text3)
			};
		}
		string text4 = Str(c, "name");
		if (text4 != null && text4.Length > 0)
		{
			zone = zone with
			{
				Name = text4
			};
		}
		return zone;
	}

	private static object TileJson(NavTileKey key, NavTile tile, bool changed)
	{
		float num = 0f;
		int num2 = 0;
		SortedDictionary<string, int> sortedDictionary = new SortedDictionary<string, int>(StringComparer.Ordinal);
		for (int i = 0; i < tile.GroundCount; i++)
		{
			NavPoly navPoly = tile.Polys[i];
			Vector3 vector = tile.Vertices[navPoly.A];
			Vector3 vector2 = tile.Vertices[navPoly.B];
			Vector3 vector3 = tile.Vertices[navPoly.C];
			num += MathF.Abs((vector2.X - vector.X) * (vector3.Y - vector.Y) - (vector3.X - vector.X) * (vector2.Y - vector.Y)) / 2f;
			string key2 = navPoly.Area.ToString().ToLowerInvariant();
			sortedDictionary[key2] = sortedDictionary.GetValueOrDefault(key2) + 1;
			for (int j = 0; j < 3; j++)
			{
				if (navPoly.Neighbour(j) == 0)
				{
					num2++;
				}
			}
		}
		byte[] array = tile.Write();
		return new
		{
			key = key.ToString(),
			tile = new int[2] { key.X, key.Y },
			slot = key.Slot,
			changed = changed,
			triangles = tile.GroundCount,
			vertices = tile.Vertices.Length,
			links = tile.Links.Length,
			walkable_area = R(num),
			outline_edges = num2,
			areas = sortedDictionary,
			bytes = array.Length,
			hash = Convert.ToHexString(SHA256.HashData(array)).Substring(0, 16),
			lowest = ((tile.Vertices.Length != 0) ? new float?(R(tile.Vertices.Min((Vector3 v) => v.Z))) : ((float?)null)),
			highest = ((tile.Vertices.Length != 0) ? new float?(R(tile.Vertices.Max((Vector3 v) => v.Z))) : ((float?)null))
		};
	}

	private async Task<object> NavigationOp(StudioSession s, string op, JsonElement c)
	{
		if (s.Index == null)
		{
			throw new InvalidOperationException("Open the game first.");
		}
		switch (op)
		{
		case "api.nav.status":
			var (tiles, triangles, changed) = s.NavigationStats;
			return new
			{
				ok = true,
				layer = s.Layer.ToString(),
				shown = (s.ShowNavigation || s.Layer == StudioSession.EditLayer.Navigation),
				agent = ((s.NavigationAgent == NavAgent.Vehicle) ? "vehicles" : "people"),
				range = R(s.NavigationRange),
				triangle_edges = s.ShowNavigationTriangles,
				drawn = new
				{
					tiles = tiles,
					triangles = triangles,
					changed = changed,
					lines = s.NavigationLinesDrawn
				},
				reading = s.NavigationLoading,
				busy = s.NavigationBusy,
				waiting = s.NavigationWaiting,
				settled = s.NavigationSettled,
				error = s.NavigationError,
				zones = s.Document.NavZones.Count,
				changed_tiles = s.Document.NavTiles.Keys.Order(StringComparer.Ordinal).ToArray(),
				selected = s.SelectedNavZoneId
			};
		case "api.nav.view":
		{
			if (c.TryGetProperty("on", out var value2))
			{
				_window.SetNavigationOverlay(value2.GetBoolean());
			}
			if (Str(c, "agent") != null)
			{
				s.NavigationAgent = AgentOf(c, s.NavigationAgent);
			}
			float? num = OptFloat(c, "range");
			if (num.HasValue)
			{
				float valueOrDefault2 = num.GetValueOrDefault();
				s.NavigationRange = Math.Clamp(valueOrDefault2, 20f, 250f);
			}
			if (c.TryGetProperty("triangles", out var value3))
			{
				s.ShowNavigationTriangles = value3.GetBoolean();
			}
			if (c.TryGetProperty("xray", out var value4))
			{
				s.NavigationXray = value4.GetBoolean();
			}
			s.NavigationDisplayVersion++;
			return new
			{
				ok = true,
				shown = (s.ShowNavigation || s.Layer == StudioSession.EditLayer.Navigation),
				agent = ((s.NavigationAgent == NavAgent.Vehicle) ? "vehicles" : "people"),
				range = R(s.NavigationRange)
			};
		}
		case "api.nav.zones":
			return new
			{
				ok = true,
				zones = s.Document.NavZones.Values.OrderBy((NavZone z) => z.Name, StringComparer.Ordinal).Select(ZoneJson).ToArray()
			};
		case "api.nav.add":
		{
			NavZoneKind kind = ZoneKindOf(Str(c, "kind") ?? throw new ArgumentException("kind: rebuild, block, walkable or area"));
			Vector3? vector2 = OptV3(c, "at");
			string text2;
			if (vector2.HasValue)
			{
				Vector3 valueOrDefault3 = vector2.GetValueOrDefault();
				NavZone navZone = s.NewNavZoneAt(kind, valueOrDefault3);
				float bottom = navZone.Bottom;
				NavZone navZone2 = WithArguments(navZone, c) with
				{
					Position = navZone.Position
				};
				NavZone navZone3 = navZone2 with { };
				Vector3 position2 = navZone2.Position;
				position2.Z = bottom + MathF.Abs(navZone2.Size.Z) / 2f;
				navZone3.Position = position2;
				text2 = s.AddNavZone(navZone3);
			}
			else
			{
				NavZone zone = WithArguments(new NavZone(NavZone.NewId(), kind.ToString(), kind, OptV3(c, "position") ?? throw new ArgumentException("position or at: [x, y, z]"), OptV3(c, "size") ?? new Vector3(4f, 4f, 3f), 0f), c);
				text2 = s.AddNavZone(zone);
			}
			if (text2 == null)
			{
				throw new InvalidOperationException(s.Error);
			}
			return new
			{
				ok = true,
				zone = ZoneJson(s.Document.NavZones[text2])
			};
		}
		case "api.nav.edit":
		{
			string text = Str(c, "id") ?? throw new ArgumentException("id");
			if (!s.Document.NavZones.TryGetValue(text, out NavZone value))
			{
				throw new ArgumentException("Unknown navigation zone: " + text);
			}
			if (!s.UpdateNavZone(WithArguments(value, c)))
			{
				throw new InvalidOperationException(s.Error);
			}
			return new
			{
				ok = true,
				zone = ZoneJson(s.Document.NavZones[text])
			};
		}
		case "api.nav.select":
			s.SelectNavZone(Str(c, "id"));
			return new
			{
				ok = true,
				selected = s.SelectedNavZoneId
			};
		case "api.nav.delete":
		{
			string[] array = Ids(c, "ids").ToArray();
			return new
			{
				ok = true,
				deleted = (s.DeleteNavZones(array) ? array.Length : 0)
			};
		}
		case "api.nav.rebuild":
			return new
			{
				ok = true,
				tiles = s.RebuildNavigation(Str(c, "id"))
			};
		case "api.nav.auto":
			return new
			{
				ok = true,
				added = s.AddNavZonesForChanges(),
				zones = s.Document.NavZones.Count
			};
		case "api.nav.wait":
		{
			DateTime limit = DateTime.UtcNow.AddSeconds(Math.Clamp(Float(c, "seconds", 120f), 1f, 900f));
			int calm = 0;
			while (DateTime.UtcNow < limit && calm < 3)
			{
				calm = (s.NavigationSettled ? (calm + 1) : 0);
				await Task.Delay(120);
			}
			return new
			{
				ok = true,
				settled = s.NavigationSettled,
				error = s.NavigationError,
				changed_tiles = s.Document.NavTiles.Count
			};
		}
		case "api.nav.tiles":
		{
			Vector3 vector = OptV3(c, "position") ?? throw new ArgumentException("position: [x, y, z]");
			NavAgent agent2 = AgentOf(c, s.NavigationAgent);
			(int, int) tuple3 = NavTile.At(vector.X, vector.Y);
			int calm = tuple3.Item1;
			int y = tuple3.Item2;
			IReadOnlyList<(NavTileKey, NavTile, NavTile, bool)> source = await s.NavigationTilesAsync(agent2, calm, y);
			return new
			{
				ok = true,
				tile = new int[2] { calm, y },
				tiles = source.Select(((NavTileKey Key, NavTile Now, NavTile Game, bool Changed) t) => new
				{
					now = TileJson(t.Key, t.Now, t.Changed),
					game = ((t.Game == null) ? null : TileJson(t.Key, t.Game, changed: false))
				}).ToArray()
			};
		}
		case "api.nav.outline":
		{
			Vector3 position = OptV3(c, "position") ?? throw new ArgumentException("position: [x, y, z]");
			float radius = Float(c, "radius", 10f);
			NavAgent agent = AgentOf(c, s.NavigationAgent);
			(int, int) tuple3 = NavTile.At(position.X - radius, position.Y - radius);
			int y = tuple3.Item1;
			int item = tuple3.Item2;
			tuple3 = NavTile.At(position.X + radius, position.Y + radius);
			int calm = tuple3.Item1;
			int y2 = tuple3.Item2;
			List<object> open = new List<object>();
			for (int i = item; i <= y2; i++)
			{
				for (int x = y; x <= calm; x++)
				{
					foreach (var item3 in await s.NavigationTilesAsync(agent, x, i))
					{
						NavTile item2 = item3.Item2;
						for (int j = 0; j < item2.GroundCount; j++)
						{
							for (int k = 0; k < 3; k++)
							{
								if (item2.Polys[j].Neighbour(k) == 0)
								{
									Vector3 v = item2.Vertices[item2.Polys[j].Vertex(k)];
									Vector3 v2 = item2.Vertices[item2.Polys[j].Vertex((k + 1) % 3)];
									if (Vector2.Distance(new Vector2((v.X + v2.X) / 2f, (v.Y + v2.Y) / 2f), new Vector2(position.X, position.Y)) <= radius)
									{
										open.Add(new
										{
											from = A(v),
											to = A(v2)
										});
									}
								}
							}
						}
					}
				}
			}
			return new
			{
				ok = true,
				edges = open
			};
		}
		case "api.nav.at":
		{
			Vector3 origin = OptV3(c, "position") ?? throw new ArgumentException("position: [x, y, z]");
			(NavTileKey, NavArea, Vector3, bool)? tuple = s.NavigationHit(origin, -Vector3.UnitZ);
			if (tuple.HasValue)
			{
				(NavTileKey, NavArea, Vector3, bool) valueOrDefault = tuple.GetValueOrDefault();
				return new
				{
					ok = true,
					walkable = true,
					point = A(valueOrDefault.Item3),
					area = valueOrDefault.Item2.ToString().ToLowerInvariant(),
					tile = new int[2]
					{
						valueOrDefault.Item1.X,
						valueOrDefault.Item1.Y
					},
					changed = valueOrDefault.Item4
				};
			}
			return new
			{
				ok = true,
				walkable = false
			};
		}
		default:
			throw new ArgumentException("Unknown navigation operation: " + op);
		}
	}

	private static object NoteJson(ProjectNote note)
	{
		return new
		{
			id = note.Id,
			number = note.Number,
			kind = note.Kind.ToString().ToLowerInvariant(),
			text = note.Text,
			points = note.Points.Select((Vector3 p) => new float[3] { p.X, p.Y, p.Z }).ToArray(),
			object_ids = note.ObjectIds.ToArray(),
			resolved = note.Resolved,
			reply = note.Reply
		};
	}

	private static object Notes(StudioSession s, string op, JsonElement c)
	{
		switch (op)
		{
		case "api.notes.list":
		{
			bool includeResolved = !c.TryGetProperty("include_resolved", out var value) || value.ValueKind != JsonValueKind.False;
			object[] array = (from n in s.Document.Notes.Values
				where includeResolved || !n.Resolved
				orderby n.Resolved, n.Number
				select n).Select(NoteJson).ToArray();
			return new
			{
				ok = true,
				count = array.Length,
				open = s.Document.Notes.Values.Count((ProjectNote n) => !n.Resolved),
				notes = array
			};
		}
		case "api.notes.resolve":
		{
			string text2 = Str(c, "id") ?? throw new InvalidDataException("resolve_note needs the note id (for example n3).");
			string reply = Str(c, "reply") ?? throw new InvalidDataException("resolve_note needs a reply for the user.");
			s.Document.ResolveNote(text2, reply);
			return new
			{
				ok = true,
				note = NoteJson(s.Document.Notes[text2])
			};
		}
		case "api.notes.add":
		{
			NoteKind kind = Enum.Parse<NoteKind>(Str(c, "kind") ?? "point", ignoreCase: true);
			string text = Str(c, "text") ?? throw new InvalidDataException("A note needs a text.");
			Vector3[] points = (from p in c.GetProperty("points").EnumerateArray()
				select new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle())).ToArray();
			ProjectNote note = s.Document.AddNote(kind, text, points);
			return new
			{
				ok = true,
				note = NoteJson(note)
			};
		}
		default:
			throw new InvalidDataException("Unknown notes operation " + op + ".");
		}
	}

	private object ExecutePopulation(string op, JsonElement c, StudioSession s)
	{
		switch (op)
		{
		case "api.population.catalog":
		{
			s.LoadPopulationDataAsync();
			string query2 = Str(c, "query") ?? "";
			int count = Math.Clamp(Int(c, "limit", 100), 1, 500);
			return new
			{
				ok = true,
				ready = ((object)s.PopulationLibrary != null),
				characters = s.PopulationLibrary?.Characters.Where((PopulationCharacter x) => x.Record.Contains(query2, StringComparison.OrdinalIgnoreCase)).Take(count),
				workspots = s.PopulationLibrary?.Workspots.Where((PopulationWorkspot x) => x.Path.Contains(query2, StringComparison.OrdinalIgnoreCase)).Take(count)
			};
		}
		case "api.population.crowd.catalog":
		{
			s.LoadPopulationDataAsync();
			string query3 = Str(c, "query") ?? "";
			return new
			{
				ok = true,
				ready = !s.NativeCrowdProfiles.IsEmpty,
				profiles = s.NativeCrowdProfiles.Where((NativeCrowdProfile p) => p.Kind == "Pedestrian" && p.Label.Contains(query3, StringComparison.OrdinalIgnoreCase)).Take(Math.Clamp(Int(c, "limit", 100), 1, 1000)),
				project = s.Document.Project.Changes.CrowdProfiles.Values
			};
		}
		case "api.population.crowd.set":
		{
			CrowdProfile profile2 = c.GetProperty("profile").Deserialize<CrowdProfile>(PopulationJson) ?? throw new InvalidDataException("Missing crowd profile.");
			s.Document.UpdateCrowdProfile(profile2);
			return new
			{
				ok = true,
				profile = profile2
			};
		}
		case "api.population.crowd.duplicate":
		{
			if (Str(c, "id") == null && s.NativeCrowdProfiles.IsEmpty)
			{
				throw new InvalidOperationException("The population library is still loading. Query the crowd catalog until ready.");
			}
			string text3 = Str(c, "id");
			CrowdProfile crowdProfile = ((text3 != null) ? s.Document.Project.Changes.CrowdProfiles[text3] : s.NativeCrowdProfiles.First((NativeCrowdProfile p) => p.Index == Int(c, "index", -1) && p.Kind == "Pedestrian").Profile);
			CrowdProfile profile = crowdProfile with
			{
				Id = "crowd:" + Guid.NewGuid().ToString("N"),
				Name = (Str(c, "name") ?? (crowdProfile.Name + " copy")),
				SourceIndex = null,
				TemplateIndex = (crowdProfile.SourceIndex ?? crowdProfile.TemplateIndex)
			};
			s.Document.UpdateCrowdProfile(profile);
			return new
			{
				ok = true,
				profile = profile
			};
		}
		case "api.population.crowd.remove":
			s.Document.RemoveCrowdProfile(c.GetProperty("id").GetString());
			return new
			{
				ok = true
			};
		case "api.population.crowd.assign":
		{
			string text4 = Str(c, "lane");
			if (text4 != null)
			{
				s.SelectLane(text4);
			}
			string text5 = Str(c, "id");
			uint native = ((text5 != null) ? ((uint)s.Document.Project.Changes.CrowdProfiles[text5].TemplateIndex) : checked((uint)Int(c, "index", 0)));
			if (text5 == null && !s.NativeCrowdProfiles.Any((NativeCrowdProfile p) => p.Index == native && p.Kind == "Pedestrian"))
			{
				throw new InvalidDataException("Unknown pedestrian crowd profile.");
			}
			if (!s.AssignCrowdProfile(native, text5, Int(c, "fragment", -1)))
			{
				throw new InvalidOperationException("Select an editable pedestrian route.");
			}
			return new
			{
				ok = true,
				lane = s.SelectedLane,
				crowd = s.SelectedLaneState?.Crowd
			};
		}
		case "api.population.crowd.count":
		{
			string text = Str(c, "lane");
			if (text != null)
			{
				s.SelectLane(text);
			}
			if (!s.SetCrowdSlots(Int(c, "period", 0), c.GetProperty("count").GetSingle()))
			{
				throw new InvalidOperationException("Select a populated pedestrian route.");
			}
			return new
			{
				ok = true,
				crowd = s.SelectedLaneState?.Crowd
			};
		}
		case "api.population.list":
		{
			bool city = c.TryGetProperty("include_city", out var value) && value.GetBoolean();
			string query = Str(c, "query") ?? "";
			return new
			{
				ok = true,
				elements = from e in (from e in s.PopulationSceneObjects()
						where (city || (object)e.Element != null) && (query.Length == 0 || e.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
						select e).Take(Math.Clamp(Int(c, "limit", 1000), 1, 5000))
					select new
					{
						Id = e.Id,
						Name = e.Name,
						kind = e.ElementProperties.Kind.ToString(),
						Transform = e.Transform,
						properties = e.ElementProperties,
						native = ((object)e.Original != null),
						nodeRef = (((object)e.Element != null) ? NodeReferences.Of(s.Document.Project, e.Id) : $"NodeRef.x{e.Original.PopulationId:X}")
					},
				linking = s.PopulationLinking
			};
		}
		case "api.population.preview":
		{
			string id = Str(c, "id") ?? s.SelectedId ?? throw new InvalidOperationException("Select a community.");
			s.Select(id);
			s.PreviewPopulationActivity(id, Int(c, "entry", 0), Int(c, "phase", 0), Int(c, "period", 0), Str(c, "spot"));
			s.RefreshPuppet();
			return new
			{
				ok = true,
				preview = s.PuppetState()
			};
		}
		case "api.population.link":
		{
			string text6 = c.GetProperty("id").GetString();
			string spotId = c.GetProperty("target").GetString();
			if (c.TryGetProperty("remove", out var value2) && value2.GetBoolean())
			{
				s.Document.LinkCommunityWorkspot(text6, Int(c, "entry", 0), Int(c, "phase", 0), Int(c, "period", 0), spotId, remove: true);
			}
			else
			{
				text6 = s.Document.AssignPopulationWorkspot(text6, spotId, Int(c, "entry", 0), Int(c, "phase", 0), Int(c, "period", 0));
			}
			s.Select(text6);
			return new
			{
				ok = true,
				id = text6
			};
		}
		case "api.population.link_mode":
		{
			string text2 = Str(c, "id");
			if (text2 != null)
			{
				s.BeginPopulationLink(text2, Int(c, "entry", 0), Int(c, "phase", 0), Int(c, "period", 0));
			}
			else
			{
				s.CancelPopulationLink();
			}
			return new
			{
				ok = true,
				linking = s.PopulationLinking
			};
		}
		case "api.population.validate":
		{
			ImmutableArray<PreparedNode> immutableArray = PopulationNodes.Build(s.Document.Project);
			return new
			{
				ok = true,
				nodes = immutableArray.Select((PreparedNode n) => new
				{
					Id = n.Id,
					type = n.Node.GetType().Name,
					GlobalReference = n.GlobalReference,
					AlwaysLoaded = n.AlwaysLoaded,
					PopulationRegistry = n.PopulationRegistry
				})
			};
		}
		default:
			throw new InvalidDataException("Unknown population operation: " + op);
		}
	}

	private static ElementProperties PopulationFromJson(JsonElement json, ElementProperties properties)
	{
		if (json.TryGetProperty("workspot", out var value))
		{
			properties = properties with
			{
				Workspot = value.Deserialize<WorkspotSettings>(PopulationJson)
			};
		}
		if (json.TryGetProperty("npc", out var value2))
		{
			properties = properties with
			{
				Npc = value2.Deserialize<NpcSpawnSettings>(PopulationJson)
			};
		}
		if (json.TryGetProperty("community", out var value3))
		{
			properties = properties with
			{
				Community = value3.Deserialize<CommunitySettings>(PopulationJson)
			};
		}
		if (json.TryGetProperty("crowdExclusion", out var value4))
		{
			properties = properties with
			{
				CrowdExclusion = value4.Deserialize<CrowdExclusionSettings>(PopulationJson)
			};
		}
		return properties;
	}

	private static object ExecutePuppet(JsonElement c, StudioSession s)
	{
		PuppetBody? puppetBody = null;
		if (c.TryGetProperty("body", out var value))
		{
			if (!Enum.TryParse<PuppetBody>(value.GetString(), ignoreCase: true, out var result) || !Enum.IsDefined(result))
			{
				throw new ArgumentException("Body must be Male or Female.");
			}
			puppetBody = result;
		}
		double? num = (c.TryGetProperty("speed", out var value2) ? new double?(value2.GetDouble()) : ((double?)null));
		double valueOrDefault = default;
		int num2;
		if (num.HasValue)
		{
			valueOrDefault = num.GetValueOrDefault();
			num2 = 1;
		}
		else
		{
			num2 = 0;
		}
		bool flag = (byte)num2 != 0;
		if (flag)
		{
			bool flag2 = !double.IsFinite(valueOrDefault);
			if (!flag2)
			{
				bool flag3 = ((valueOrDefault < 0.05 || valueOrDefault > 4.0) ? true : false);
				flag2 = flag3;
			}
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentOutOfRangeException("speed");
		}
		double? num3 = (c.TryGetProperty("opacity", out var value3) ? new double?(value3.GetDouble()) : ((double?)null));
		double valueOrDefault2 = default;
		int num4;
		if (num3.HasValue)
		{
			valueOrDefault2 = num3.GetValueOrDefault();
			num4 = 1;
		}
		else
		{
			num4 = 0;
		}
		flag = (byte)num4 != 0;
		if (flag)
		{
			bool flag2 = !double.IsFinite(valueOrDefault2);
			if (!flag2)
			{
				bool flag3 = ((valueOrDefault2 < 0.0 || valueOrDefault2 > 1.0) ? true : false);
				flag2 = flag3;
			}
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentOutOfRangeException("opacity");
		}
		if (puppetBody.HasValue)
		{
			PuppetBody valueOrDefault3 = puppetBody.GetValueOrDefault();
			s.PuppetBody = valueOrDefault3;
		}
		if (num.HasValue)
		{
			double valueOrDefault4 = num.GetValueOrDefault();
			s.PuppetPlayback.Speed = valueOrDefault4;
		}
		if (num3.HasValue)
		{
			double valueOrDefault5 = num3.GetValueOrDefault();
			s.PuppetOpacity = (float)valueOrDefault5;
		}
		if (c.TryGetProperty("enabled", out var value4))
		{
			s.PuppetEnabled = value4.GetBoolean();
		}
		if (c.TryGetProperty("animation", out var value5))
		{
			s.ChoosePuppetAnimation(value5.GetString());
		}
		s.RefreshPuppet();
		if (c.TryGetProperty("time", out var value6))
		{
			s.SeekPuppet(value6.GetDouble());
		}
		if (c.TryGetProperty("playing", out var value7))
		{
			s.PuppetPlayback.Playing = value7.GetBoolean();
		}
		if (c.TryGetProperty("loop", out var value8))
		{
			s.PuppetPlayback.Loop = value8.GetBoolean();
		}
		if (c.TryGetProperty("skeleton", out var value9))
		{
			s.PuppetSkeletonVisible = value9.GetBoolean();
		}
		if (c.TryGetProperty("xray", out var value10))
		{
			s.PuppetXray = value10.GetBoolean();
		}
		if (c.TryGetProperty("frame", out var value11) && value11.GetBoolean())
		{
			s.FramePuppet();
		}
		return new
		{
			ok = true,
			preview = s.PuppetState()
		};
	}

	private static object SoundInfo(StudioSession s, CustomSoundInfo info)
	{
		return new
		{
			id = info.Id,
			name = info.Name,
			file = info.File,
			source = info.SourceFile,
			duration = info.Duration,
			sample_rate = info.SampleRate,
			channels = info.Channels,
			kb = info.Bytes / 1024,
			converted = info.Converted,
			warnings = info.Warnings,
			published = info.PublishedPath,
			uses_in_project = s.CustomSoundUses(info.Id)
		};
	}

	private async Task<object> Sounds(StudioSession s, string op, JsonElement c)
	{
		CustomSoundLibrary library = s.CustomSounds;
		switch (op)
		{
		case "api.sounds.list":
			return new
			{
				ok = true,
				folder = library.Directory,
				sounds = (from i in library.List()
					select SoundInfo(s, i)).ToArray()
			};
		case "api.sounds.import":
		{
			string path = Str(c, "path") ?? throw new ArgumentException("path is required.");
			CustomSoundInfo info2 = await Task.Run(() => library.Import(path, Str(c, "name")));
			_window.CustomSoundsChanged();
			return new
			{
				ok = true,
				sound = SoundInfo(s, info2),
				hint = "Place it with api.elements.add: kind customsound, sound = its id."
			};
		}
		case "api.sounds.rename":
		{
			CustomSoundInfo info = library.Rename(Item().Id, Str(c, "name") ?? throw new ArgumentException("name is required."));
			_window.CustomSoundsChanged();
			return new
			{
				ok = true,
				sound = SoundInfo(s, info)
			};
		}
		case "api.sounds.delete":
		{
			CustomSoundInfo customSoundInfo = Item();
			library.Delete(customSoundInfo.Id);
			_window.CustomSoundsChanged();
			return new
			{
				ok = true,
				deleted = customSoundInfo.Id
			};
		}
		case "api.sounds.preview":
		{
			if (c.TryGetProperty("stop", out var value2) && value2.GetBoolean())
			{
				_window.PreviewSound(null);
				return new
				{
					ok = true
				};
			}
			_window.PreviewSound(Item());
			return new
			{
				ok = true
			};
		}
		case "api.sounds.state":
			var (previewing, spatial_voices, error) = _window.AudioState();
			return new
			{
				ok = true,
				previewing = previewing,
				spatial_voices = spatial_voices,
				error = error
			};
		case "api.sounds.hear":
		{
			_window.SetHearSounds(!c.TryGetProperty("on", out var value) || value.GetBoolean());
			return new
			{
				ok = true
			};
		}
		case "api.sounds.open77":
		{
			Open77SoundSet open77SoundSet = s.SoundsForOpen77();
			return new
			{
				ok = true,
				files = open77SoundSet.Files.Select((Open77SoundFile f) => f.PublishedPath).ToArray(),
				emitters = open77SoundSet.Emitters.Count,
				synced = open77SoundSet.Synced,
				manifest = (open77SoundSet.IsEmpty ? "" : Open77Sounds.ManifestBlock(open77SoundSet)),
				client = Open77Sounds.Client(open77SoundSet, s.Document.Project.Name),
				server = ((open77SoundSet.Synced > 0) ? Open77Sounds.Server(open77SoundSet, s.Document.Project.Name) : null)
			};
		}
		default:
			throw new ArgumentException("Unknown command " + op);
		}
		CustomSoundInfo Item()
		{
			return library.Get(Str(c, "id") ?? throw new ArgumentException("id is required.")) ?? throw new KeyNotFoundException("No custom sound " + Str(c, "id") + " (api.sounds.list lists them).");
		}
	}

	private static Vector2[] Points2(JsonElement c, string name)
	{
		if (!c.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return Array.Empty<Vector2>();
		}
		return value.EnumerateArray().Select((JsonElement e) =>
		{
			if (e.ValueKind != JsonValueKind.Array || e.GetArrayLength() < 2)
			{
				throw new ArgumentException(name + ": [x, y] pairs in game space");
			}
			return new Vector2(e[0].GetSingle(), e[1].GetSingle());
		}).ToArray();
	}

	private static TerrainBrush BrushFrom(JsonElement c, TerrainBrush current)
	{
		TerrainBrush terrainBrush = current;
		string text = Str(c, "brush");
		if (text != null)
		{
			TerrainBrush terrainBrush2 = terrainBrush with { };
			TerrainBrush terrainBrush3 = terrainBrush2;
			TerrainBrushKind kind;
			switch (text.ToLowerInvariant())
			{
			case "dig":
				kind = TerrainBrushKind.Lower;
				break;
			case "mountains":
				kind = TerrainBrushKind.Mountain;
				break;
			case "cut":
				kind = TerrainBrushKind.Hole;
				break;
			case "terraces":
				kind = TerrainBrushKind.Terrace;
				break;
			case "erosion":
				kind = TerrainBrushKind.Erode;
				break;
			case "clear_plants":
			case "plants":
				kind = TerrainBrushKind.ClearPlants;
				break;
			default:
				kind = Enum.Parse<TerrainBrushKind>(text, ignoreCase: true);
				break;
			}
			terrainBrush3.Kind = kind;
			terrainBrush2.Erase = false;
			terrainBrush = terrainBrush2;
		}
		float? num = OptFloat(c, "radius");
		if (num.HasValue)
		{
			float valueOrDefault = num.GetValueOrDefault();
			terrainBrush = terrainBrush with
			{
				Radius = valueOrDefault
			};
		}
		num = OptFloat(c, "strength");
		if (num.HasValue)
		{
			float valueOrDefault2 = num.GetValueOrDefault();
			terrainBrush = terrainBrush with
			{
				Strength = valueOrDefault2
			};
		}
		num = OptFloat(c, "hardness");
		if (num.HasValue)
		{
			float valueOrDefault3 = num.GetValueOrDefault();
			terrainBrush = terrainBrush with
			{
				Hardness = valueOrDefault3
			};
		}
		if (c.TryGetProperty("layer", out var value))
		{
			terrainBrush = terrainBrush with
			{
				Layer = value.GetInt32()
			};
		}
		if (c.TryGetProperty("level", out var value2))
		{
			terrainBrush = terrainBrush with
			{
				TargetHeight = ((value2.ValueKind == JsonValueKind.Null) ? ((float?)null) : new float?(value2.GetSingle()))
			};
		}
		num = OptFloat(c, "feature_size");
		if (num.HasValue)
		{
			float valueOrDefault4 = num.GetValueOrDefault();
			terrainBrush = terrainBrush with
			{
				NoiseScale = valueOrDefault4
			};
		}
		if (c.TryGetProperty("seed", out var value3))
		{
			terrainBrush = terrainBrush with
			{
				Seed = value3.GetInt32()
			};
		}
		if (c.TryGetProperty("erase", out var value4))
		{
			terrainBrush = terrainBrush with
			{
				Erase = value4.GetBoolean()
			};
		}
		num = OptFloat(c, "slope");
		if (num.HasValue)
		{
			float valueOrDefault5 = num.GetValueOrDefault();
			terrainBrush = terrainBrush with
			{
				PaintSlope = valueOrDefault5
			};
		}
		num = OptFloat(c, "step");
		if (num.HasValue)
		{
			float valueOrDefault6 = num.GetValueOrDefault();
			terrainBrush = terrainBrush with
			{
				NoiseScale = valueOrDefault6
			};
		}
		return terrainBrush.Validated();
	}

	private static object BrushJson(TerrainBrush b)
	{
		return new
		{
			brush = b.Kind.ToString(),
			radius = b.Radius,
			strength = b.Strength,
			hardness = b.Hardness,
			layer = b.Layer,
			level = b.TargetHeight,
			feature_size = b.NoiseScale,
			seed = b.Seed,
			erase = b.Erase,
			slope = b.PaintSlope
		};
	}

	private async Task<object> TerrainOp(StudioSession s, ViewportController v, string op, JsonElement c)
	{
		TerrainSculptor sculptor = s.Terrain;
		if (sculptor == null)
		{
			throw new InvalidOperationException("Open the game first.");
		}
		switch (op)
		{
		case "api.terrain.drag":
		{
			Vector2 from = Pixel(c, "from") ?? throw new ArgumentException("from: [x, y] viewport pixel");
			Vector2 to = Pixel(c, "to") ?? from;
			float seconds = OptFloat(c, "seconds") ?? 1f;
			bool alternate = c.TryGetProperty("alt", out var value3) && value3.GetBoolean();
			List<(double At, string Path)> shots = ((c.TryGetProperty("shots", out var value4) && value4.ValueKind == JsonValueKind.Array) ? (from e in value4.EnumerateArray()
				select (At: e[0].GetDouble(), Path: e[1].GetString()) into e
				orderby e.At
				select e).ToList() : new List<(double, string)>());
			_window.SetTool(EditorTool.Terrain);
			v.SimulatePointer(from);
			for (int i = 0; i < 300; i++)
			{
				if (s.TerrainCursor.HasValue)
				{
					break;
				}
				await Task.Delay(30);
				v.SimulatePointer(from);
			}
			if (!v.SimulateTerrainButton(down: true, alternate))
			{
				throw new InvalidOperationException("No terrain under that pixel.");
			}
			Stopwatch watch = Stopwatch.StartNew();
			List<object[]> surfaces = new List<object[]>();
			while (watch.Elapsed.TotalSeconds < (double)seconds)
			{
				v.SimulatePointer(Vector2.Lerp(from, to, (float)Math.Min(1.0, watch.Elapsed.TotalSeconds / Math.Max(0.01, seconds))));
				await Task.Delay(16);
				if (shots.Count != 0 && watch.Elapsed.TotalSeconds >= shots[0].At)
				{
					Capture(_window, shots[0].Path);
					shots.RemoveAt(0);
					surfaces.Add(sculptor.EditedCells.Select((Func<TerrainCell, object>)((TerrainCell cell) => new
					{
						cell = cell.ToString(),
						surface = v.Renderer.SurfaceDiagnostic(StudioSession.TerrainMeshHash(cell), null)
					})).ToArray());
				}
			}
			v.SimulatePointer(to);
			await Task.Delay(32);
			v.SimulateTerrainButton(down: false);
			string undoName = s.Document.UndoName;
			int item5 = s.TerrainSummary().Cells;
			Vector3? vector = s.TerrainCursor;
			object cursor2;
			if (vector.HasValue)
			{
				Vector3 valueOrDefault3 = vector.GetValueOrDefault();
				cursor2 = new float[3]
				{
					R(valueOrDefault3.X),
					R(valueOrDefault3.Y),
					R(valueOrDefault3.Z)
				};
			}
			else
			{
				cursor2 = null;
			}
			return new
			{
				ok = true,
				undo = undoName,
				edited = item5,
				cursor = (float[])cursor2,
				surfaces = surfaces
			};
		}
		case "api.terrain.status":
		{
			(int Cells, int Sculpted, int Painted, int Cut) tuple = s.TerrainSummary();
			int item = tuple.Cells;
			int item2 = tuple.Sculpted;
			int item3 = tuple.Painted;
			int item4 = tuple.Cut;
			int loaded = sculptor.LoadedCells.Count();
			bool pending = sculptor.Pending;
			bool terrainStroking = s.TerrainStroking;
			Vector3? vector = s.TerrainCursor;
			object cursor;
			if (vector.HasValue)
			{
				Vector3 valueOrDefault2 = vector.GetValueOrDefault();
				cursor = new float[3]
				{
					R(valueOrDefault2.X),
					R(valueOrDefault2.Y),
					R(valueOrDefault2.Z)
				};
			}
			else
			{
				cursor = null;
			}
			return new
			{
				ok = true,
				edited = item,
				sculpted = item2,
				painted = item3,
				cut = item4,
				loaded = loaded,
				pending = pending,
				stroking = terrainStroking,
				cursor = (float[])cursor,
				interactive = BrushJson(s.TerrainBrush),
				cells = sculptor.EditedCells.Select((TerrainCell cell) => cell.ToString()).Order().ToArray()
			};
		}
		case "api.terrain.surface":
		{
			ulong num = StudioSession.TerrainMeshHash(TerrainCell.Parse(Str(c, "cell") ?? throw new ArgumentException("cell: \"x_y\"")));
			return new
			{
				ok = true,
				mesh = num.ToString("x16"),
				edited = s.TerrainSurfaces.ContainsKey(num),
				surface = v.Renderer.SurfaceDiagnostic(num, null)
			};
		}
		case "api.terrain.layers":
			return new
			{
				ok = true,
				layers = s.TerrainLayerNames.Select((string name, int layer) => new { layer, name }).ToArray()
			};
		case "api.terrain.brush":
		{
			s.TerrainBrush = BrushFrom(c, s.TerrainBrush);
			if (c.TryGetProperty("objects_follow", out var value2))
			{
				s.TerrainObjectsFollow = value2.GetBoolean();
			}
			return new
			{
				ok = true,
				interactive = BrushJson(s.TerrainBrush),
				objects_follow = s.TerrainObjectsFollow
			};
		}
		case "api.terrain.height":
		{
			Vector2[] points = Points2(c, "points");
			TerrainCell[] cells2 = points.SelectMany((Vector2 p) => TerrainCell.Covering(p, 2f)).Distinct().ToArray();
			await Task.Run(() =>
			{
				sculptor.Load(cells2);
			});
			return new
			{
				ok = true,
				heights = points.Select((Vector2 p) =>
				{
					float? num2 = sculptor.HeightAt(p);
					if (!num2.HasValue)
					{
						return (float?)null;
					}
					float valueOrDefault4 = num2.GetValueOrDefault();
					return R(valueOrDefault4);
				}).ToArray(),
				holes = points.Select(sculptor.IsHole).ToArray()
			};
		}
		case "api.terrain.stroke":
		{
			Vector2[] points = Points2(c, "points");
			if (points.Length == 0)
			{
				Vector3? vector = OptV3(c, "center");
				if (vector.HasValue)
				{
					Vector3 valueOrDefault = vector.GetValueOrDefault();
					points = new Vector2[1]
					{
						new Vector2(valueOrDefault.X, valueOrDefault.Y)
					};
				}
			}
			if (points.Length == 0)
			{
				throw new ArgumentException("points: [[x, y], ...] (or center) in game space");
			}
			if (points.Length > 4096)
			{
				throw new ArgumentException("A stroke has 4,096 stamps at most.");
			}
			TerrainBrush brush = BrushFrom(c, new TerrainBrush(TerrainBrushKind.Raise));
			float seconds = OptFloat(c, "amount") ?? 1f;
			TerrainCell[] cells = points.SelectMany((Vector2 p) => TerrainCell.Covering(p, brush.Radius + 8f)).Distinct().ToArray();
			await Task.Run(() =>
			{
				sculptor.Load(cells);
			});
			bool terrainObjectsFollow = s.TerrainObjectsFollow;
			if (c.TryGetProperty("objects_follow", out var value))
			{
				s.TerrainObjectsFollow = value.GetBoolean();
			}
			int edited_cells;
			try
			{
				edited_cells = s.TerrainStroke(brush, points, seconds);
			}
			finally
			{
				s.TerrainObjectsFollow = terrainObjectsFollow;
			}
			return new
			{
				ok = true,
				edited_cells = edited_cells,
				brush = BrushJson(brush),
				stamps = points.Length,
				undo = s.Document.UndoName,
				objects_moved = s.LastTerrainFollowers,
				heights = points.Take(16).Select((Vector2 p) =>
				{
					float? num2 = sculptor.HeightAt(p);
					if (!num2.HasValue)
					{
						return (float?)null;
					}
					float valueOrDefault4 = num2.GetValueOrDefault();
					return R(valueOrDefault4);
				}).ToArray()
			};
		}
		case "api.terrain.clear":
			s.ClearTerrain();
			return new
			{
				ok = true,
				edited = s.TerrainSummary().Cells
			};
		default:
			throw new ArgumentException("Unknown terrain operation: " + op);
		}
		static Vector2? Pixel(JsonElement jsonElement, string name)
		{
			if (!jsonElement.TryGetProperty(name, out var value5) || value5.ValueKind != JsonValueKind.Array || value5.GetArrayLength() < 2)
			{
				return null;
			}
			return new Vector2(value5[0].GetSingle(), value5[1].GetSingle());
		}
	}

	private static object LaneJson(StudioSession s, string key, TrafficLaneState lane, bool detail)
	{
		string kind = StudioSession.LaneKind(lane.Flags);
		string flags = lane.Flags.ToString();
		float width = lane.Width;
		byte maxSpeed = lane.MaxSpeed;
		float length = MathF.Round(lane.Length, 2);
		float[][] points = (detail ? lane.Outline.Select((Vector3 p) => new float[3]
		{
			R(p.X),
			R(p.Y),
			R(p.Z)
		}).ToArray() : null);
		int length2 = lane.Outline.Length;
		float[] start = A(lane.Outline[0]);
		ImmutableArray<Vector3> outline = lane.Outline;
		return new
		{
			key = key,
			kind = kind,
			flags = flags,
			width = width,
			speed = maxSpeed,
			length = length,
			points = points,
			point_count = length2,
			start = start,
			end = A(outline[outline.Length - 1]),
			leads_to = lane.Out.Select((TrafficLink l) => (!detail) ? ((object)l.Lane) : ((object)new
			{
				lane = l.Lane,
				exit = l.ExitPosition,
				entry = l.EntryPosition,
				sharp = l.Sharp
			})).ToArray(),
			comes_from = lane.In.ToArray(),
			twin = s.TwinOf(key),
			changed = ((object)s.LaneEdit(key) != null),
			deleted = s.IsLaneDeleted(key),
			crowd = (detail ? lane.Crowd : null)
		};
	}

	private static TrafficLaneFlags? FlagsFrom(JsonElement c)
	{
		if (!c.TryGetProperty("flags", out var value))
		{
			return null;
		}
		if (value.ValueKind == JsonValueKind.Number)
		{
			return (TrafficLaneFlags)value.GetUInt16();
		}
		TrafficLaneFlags trafficLaneFlags = TrafficLaneFlags.None;
		IEnumerable<string?> enumerable2;
		if (value.ValueKind != JsonValueKind.Array)
		{
			IEnumerable<string> enumerable = value.GetString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			enumerable2 = enumerable;
		}
		else
		{
			enumerable2 = from e in value.EnumerateArray()
				select e.GetString();
		}
		foreach (string item in enumerable2)
		{
			trafficLaneFlags |= Enum.Parse<TrafficLaneFlags>(item, ignoreCase: true);
		}
		return trafficLaneFlags;
	}

	private static ImmutableArray<Vector3>? PointsFrom(JsonElement c)
	{
		if (!c.TryGetProperty("points", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return null;
		}
		return ImmutableCollectionsMarshal.AsImmutableArray(value.EnumerateArray().Select(V3).ToArray());
	}

	private async Task<object> TrafficOp(StudioSession s, string op, JsonElement c)
	{
		s.EnsureTraffic();
		for (int i = 0; i < 600; i++)
		{
			if (!s.TrafficLoading)
			{
				break;
			}
			await Task.Delay(50);
		}
		TrafficNetwork traffic = s.Traffic;
		if (traffic == null)
		{
			throw new InvalidOperationException("Traffic lanes unavailable: " + ((s.TrafficError.Length > 0) ? s.TrafficError : "open the game first."));
		}
		switch (op)
		{
		case "api.traffic.status":
			return new
			{
				ok = true,
				lanes = traffic.Count,
				changed = s.TrafficEditCount,
				shown = s.TrafficShown,
				range = s.TrafficRange,
				selected = s.SelectedLane,
				point = s.SelectedLanePoint
			};
		case "api.traffic.query":
		{
			Vector3 center = OptV3(c, "center") ?? Coordinates.ViewToGame(s.Camera.Eye);
			float radius = OptFloat(c, "radius") ?? 40f;
			int count = Int(c, "limit", 100);
			string kind = Str(c, "kind");
			List<(string, TrafficLaneState)> list = (from k in s.LanesNear(center, radius)
				select (Key: k, Lane: s.Lane(k)) into x
				where (object)x.Lane != null
				where kind == null || StudioSession.LaneKind(x.Lane.Flags).Contains(kind, StringComparison.OrdinalIgnoreCase)
				orderby DistanceTo(x.Lane.Outline, center)
				select x).Take(count).ToList();
			return new
			{
				ok = true,
				count = list.Count,
				lanes = list.Select(((string Key, TrafficLaneState Lane) x) => LaneJson(s, x.Key, x.Lane, detail: false)).ToArray()
			};
		}
		case "api.traffic.lane":
			return new
			{
				ok = true,
				lane = LaneJson(s, Key(), Lane(Key()), detail: true)
			};
		case "api.traffic.select":
			s.SelectLane(Str(c, "key"), Int(c, "point", -1));
			return new
			{
				ok = true,
				selected = s.SelectedLane
			};
		case "api.traffic.edit":
		{
			string key2 = Key();
			Lane(key2);
			byte? speed = (c.TryGetProperty("speed", out var value5) ? new byte?((byte)Math.Clamp(value5.GetDouble(), 1.0, 255.0)) : ((byte?)null));
			bool flag2 = s.EditLane(key2, PointsFrom(c), OptFloat(c, "width"), speed, FlagsFrom(c), !c.TryGetProperty("both_ways", out var value6) || value6.GetBoolean());
			return new
			{
				ok = flag2,
				error = (flag2 ? "" : s.Error),
				lane = LaneJson(s, key2, Lane(key2), detail: true)
			};
		}
		case "api.traffic.link":
		{
			string text = Str(c, "from") ?? throw new ArgumentException("from is required.");
			string text2 = Str(c, "to") ?? throw new ArgumentException("to is required.");
			StudioSession studioSession = s;
			float? num = OptFloat(c, "entry");
			return new
			{
				ok = studioSession.LinkLanes(text, text2, null, null, num),
				status = s.Status,
				from = LaneJson(s, text, Lane(text), detail: false),
				to = LaneJson(s, text2, Lane(text2), detail: false)
			};
		}
		case "api.traffic.unlink":
		{
			string fromKey = Str(c, "from") ?? throw new ArgumentException("from is required.");
			string toKey = Str(c, "to") ?? throw new ArgumentException("to is required.");
			return new
			{
				ok = s.UnlinkLanes(fromKey, toKey)
			};
		}
		case "api.traffic.delete":
		{
			string key = Key();
			Lane(key);
			s.DeleteLane(key, c.TryGetProperty("both_ways", out var value2) && value2.GetBoolean());
			return new
			{
				ok = true,
				status = s.Status,
				exists = ((object)s.Lane(key) != null),
				deleted = s.IsLaneDeleted(key)
			};
		}
		case "api.traffic.revert":
			s.RevertLane(Key());
			return new
			{
				ok = true,
				changed = ((object)s.LaneEdit(Key()) != null)
			};
		case "api.traffic.create":
		{
			ImmutableArray<Vector3> immutableArray = PointsFrom(c) ?? throw new ArgumentException("points are required: [[x,y,z], …] in the direction of travel.");
			TrafficLaneFlags trafficLaneFlags = (Str(c, "kind") ?? "road").ToLowerInvariant() switch
			{
				"pavement" => TrafficLaneFlags.FromRoadSpline | TrafficLaneFlags.Pavement | TrafficLaneFlags.NoAIDriving | TrafficLaneFlags.NoAutodrive, 
				"crosswalk" => TrafficLaneFlags.Pavement | TrafficLaneFlags.Intersection | TrafficLaneFlags.CrossWalk | TrafficLaneFlags.NoAIDriving | TrafficLaneFlags.NoAutodrive, 
				"highway" => TrafficLaneFlags.FromRoadSpline | TrafficLaneFlags.Road | TrafficLaneFlags.Highway, 
				"intersection" => TrafficLaneFlags.FromRoadSpline | TrafficLaneFlags.Road | TrafficLaneFlags.Intersection, 
				_ => TrafficLaneFlags.FromRoadSpline | TrafficLaneFlags.Road, 
			};
			bool flag = (trafficLaneFlags & TrafficLaneFlags.Pavement) != 0;
			StudioSession.TrafficDrawSettings settings = new StudioSession.TrafficDrawSettings(FlagsFrom(c) ?? trafficLaneFlags, OptFloat(c, "width") ?? (flag ? 3f : 3.5f), (byte)Math.Clamp(OptFloat(c, "speed") ?? ((float)(flag ? 1 : 15)), 1f, 255f), c.TryGetProperty("both_ways", out var value3) && value3.GetBoolean(), !c.TryGetProperty("auto_connect", out var value4) || value4.GetBoolean());
			string text3 = s.CreateLane(new _003C_003Ez__ReadOnlyArray<Vector3>(immutableArray.AsSpan().ToArray()), settings, Str(c, "name"));
			if (text3 == null)
			{
				return new
				{
					ok = false,
					error = s.Error
				};
			}
			return new
			{
				ok = true,
				status = s.Status,
				lane = LaneJson(s, text3, Lane(text3), detail: true)
			};
		}
		case "api.traffic.along_road":
		{
			string roadId = Str(c, "road") ?? s.SelectedRoadId ?? throw new ArgumentException("road (an editor road id) is required.");
			int num2 = s.CreateLanesAlongRoad(roadId, Int(c, "forward", 1), Int(c, "backward", 1), OptFloat(c, "width") ?? 3.5f, (byte)Math.Clamp(OptFloat(c, "speed") ?? 15f, 1f, 255f));
			return new
			{
				ok = (num2 > 0),
				lanes = num2,
				status = s.Status,
				error = s.Error
			};
		}
		case "api.traffic.show":
		{
			if (c.TryGetProperty("on", out var value))
			{
				s.ShowTrafficOverlay = value.GetBoolean();
			}
			float? num = OptFloat(c, "range");
			if (num.HasValue)
			{
				float valueOrDefault = num.GetValueOrDefault();
				s.TrafficRange = valueOrDefault;
			}
			return new
			{
				ok = true,
				shown = s.TrafficShown,
				range = s.TrafficRange
			};
		}
		default:
			throw new ArgumentException("Unknown command " + op);
		}
		string Key()
		{
			return Str(c, "key") ?? throw new ArgumentException("key is required (g:<index> for game lanes, t:<id> for drawn ones).");
		}
		TrafficLaneState Lane(string text4)
		{
			return s.Lane(text4) ?? throw new KeyNotFoundException("No traffic lane " + text4);
		}
	}

	private static float DistanceTo(ImmutableArray<Vector3> outline, Vector3 p)
	{
		float num = float.MaxValue;
		for (int i = 0; i + 1 < outline.Length; i++)
		{
			Vector3 vector = outline[i];
			Vector3 vector2 = outline[i + 1] - vector;
			float num2 = ((vector2.LengthSquared() < 1E-08f) ? 0f : Math.Clamp(Vector3.Dot(p - vector, vector2) / vector2.LengthSquared(), 0f, 1f));
			num = Math.Min(num, Vector3.Distance(vector + vector2 * num2, p));
		}
		return num;
	}

	private async Task<object> Uv(StudioSession s, ViewportController v, string op, JsonElement c)
	{
		if (op == "api.uv.close")
		{
			_window.SetUvEditorOpen(open: false);
			return new
			{
				ok = true
			};
		}
		string text = Str(c, "id");
		if (text != null && text != s.MeshEditId && !s.BeginMeshEditing(text))
		{
			return new
			{
				ok = false,
				error = s.Error
			};
		}
		if (s.MeshEditId == null)
		{
			throw new InvalidOperationException("Edit a mesh first: api.meshedit.begin {id}, or pass id.");
		}
		await WaitEdited(s);
		if (c.TryGetProperty("select", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			Select(s, value);
		}
		if (c.TryGetProperty("channel", out var value2) && value2.ValueKind == JsonValueKind.Number)
		{
			s.UvChannel = value2.GetInt32();
		}
		bool flag = c.TryGetProperty("sync", out var value3);
		if (flag)
		{
			JsonValueKind valueKind = value3.ValueKind;
			bool flag2 = valueKind - 5 <= JsonValueKind.Object;
			flag = flag2;
		}
		if (flag)
		{
			s.UvSync = value3.GetBoolean();
		}
		string text2 = Str(c, "uv_mode");
		if (text2 != null)
		{
			s.UvSelectMode = Enum.Parse<UvSelectMode>(text2, ignoreCase: true);
		}
		string text3 = Str(c, "pivot");
		if (text3 != null)
		{
			StudioSession studioSession = s;
			studioSession.UvPivot = text3.ToLowerInvariant() switch
			{
				"median" => UvPivot.Median, 
				"cursor" => UvPivot.Cursor, 
				"individual" => UvPivot.Individual, 
				_ => UvPivot.BoundingBox, 
			};
		}
		if (c.TryGetProperty("cursor", out var value4) && value4.ValueKind == JsonValueKind.Array)
		{
			s.UvCursor = new Vector2(value4[0].GetSingle(), value4[1].GetSingle());
		}
		flag = c.TryGetProperty("material", out var material);
		if (flag)
		{
			JsonValueKind valueKind = material.ValueKind;
			bool flag2 = valueKind - 3 <= JsonValueKind.Object;
			flag = flag2;
		}
		if (flag)
		{
			IReadOnlyList<StudioSession.UvMaterialEntry> readOnlyList = s.UvMaterials();
			StudioSession studioSession = s;
			string uvMaterial;
			if (material.ValueKind == JsonValueKind.Number)
			{
				int @int = material.GetInt32();
				if (@int < 0 || @int >= readOnlyList.Count)
				{
					throw new ArgumentException($"material: 0 to {readOnlyList.Count - 1}, or a name");
				}
				uvMaterial = readOnlyList[@int].Name;
			}
			else
			{
				string text4 = material.GetString();
				flag = ((text4 == "all" || (text4 != null && text4.Length == 0)) ? true : false);
				uvMaterial = (flag ? null : (readOnlyList.FirstOrDefault((StudioSession.UvMaterialEntry m) => string.Equals(m.Name, material.GetString(), StringComparison.OrdinalIgnoreCase))?.Name ?? throw new ArgumentException("material: one of " + string.Join(", ", readOnlyList.Select((StudioSession.UvMaterialEntry m) => m.Name)) + ", or all")));
			}
			studioSession.UvMaterial = uvMaterial;
		}
		UvMap map = s.UvMap ?? throw new InvalidOperationException("The mesh is still loading: try again.");
		if (c.TryGetProperty("uv_select", out var value5) && value5.ValueKind == JsonValueKind.Object)
		{
			UvSelectBy(s, map, value5);
		}
		int textureSize = Int(c, "texture_size", _window.UvPane.TextureSize);
		switch (op)
		{
		case "api.uv.open":
			_window.SetUvEditorOpen(open: true);
			return await Done(ok: true);
		case "api.uv.info":
			return new
			{
				ok = true,
				info = UvInfo(s, map, textureSize)
			};
		case "api.uv.select":
			if (_window.UvPane.IsOpen)
			{
				_window.UvPane.Redraw(force: true);
			}
			return new
			{
				ok = true,
				info = UvInfo(s, map, textureSize)
			};
		case "api.uv.get":
		{
			int val = Int(c, "limit", 200);
			Vector2[] uv = map.Uv;
			return new
			{
				ok = true,
				faces = map.FaceCount,
				corners = (from f in Enumerable.Range(0, Math.Min(val, map.FaceCount))
					select new
					{
						part = map.Faces[f].Part,
						face = map.Faces[f].Face,
						island = map.Island[f],
						uv = new float[3][]
						{
							new float[2]
							{
								R(uv[f * 3].X),
								R(uv[f * 3].Y)
							},
							new float[2]
							{
								R(uv[f * 3 + 1].X),
								R(uv[f * 3 + 1].Y)
							},
							new float[2]
							{
								R(uv[f * 3 + 2].X),
								R(uv[f * 3 + 2].Y)
							}
						}
					}).ToArray()
			};
		}
		case "api.uv.unwrap":
		{
			UnwrapOptions options = new UnwrapOptions
			{
				CutAtIslands = (!c.TryGetProperty("cut_at_islands", out var value6) || value6.GetBoolean()),
				Pack = (!c.TryGetProperty("pack", out var value7) || value7.GetBoolean()),
				Margin = (OptFloat(c, "margin") ?? 0.005f)
			};
			List<int> faces = s.UvTargetFaces(map);
			return await Done(Run("Unwrap", (UvMap m, Vector2[] array) =>
			{
				if (faces.Count == m.FaceCount)
				{
					Array.Copy(UvUnwrap.Unwrap(m, options), array, array.Length);
				}
				else
				{
					Vector2[] array2 = UvUnwrap.Unwrap(new UvMap(s.UvMesh, faces.Select((int f) => (Part: m.Faces[f].Part, Face: m.Faces[f].Face)), m.Channel), options);
					for (int num6 = 0; num6 < faces.Count; num6++)
					{
						for (int num7 = 0; num7 < 3; num7++)
						{
							array[faces[num6] * 3 + num7] = array2[num6 * 3 + num7];
						}
					}
				}
			}));
		}
		case "api.uv.smart":
			return await Done(Run("Smart UV project", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.Smart(m, s.UvTargetFaces(m), uv2, OptFloat(c, "angle") ?? 66f, OptFloat(c, "margin") ?? 0.005f);
			}));
		case "api.uv.fit":
			return await Done(Run("Fit to texture", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.FitToTile(s.UvTargetCorners(m), uv2, !c.TryGetProperty("stretch", out var value14) || !value14.GetBoolean(), OptFloat(c, "margin").GetValueOrDefault());
			}));
		case "api.uv.project":
		{
			string kind = (Str(c, "kind") ?? "planar").ToLowerInvariant();
			List<int> faces2 = s.UvTargetFaces(map);
			float density = map.Density(faces2);
			if (density < 1E-06f)
			{
				density = 1f;
			}
			Vector3? vector4 = OptV3(c, "axis");
			Vector3? vector5;
			if (vector4.HasValue)
			{
				Vector3 valueOrDefault2 = vector4.GetValueOrDefault();
				vector5 = EditablePart.Unit(Vector3.TransformNormal(Coordinates.GameToView(valueOrDefault2), Inverse(s)));
			}
			else
			{
				vector5 = null;
			}
			Vector3? axis = vector5;
			Vector3 centre = Center3(map, faces2);
			switch (kind)
			{
			case "planar":
				return await Done(Run("Planar projection", (UvMap m, Vector2[] uv2) =>
				{
					UvTools.Planar(m, faces2, uv2, axis, OptFloat(c, "density").GetValueOrDefault(density));
				}));
			case "cube":
				return await Done(Run("Cube projection", (UvMap m, Vector2[] uv2) =>
				{
					UvTools.Cube(m, faces2, uv2, OptFloat(c, "size") ?? (1f / density));
				}));
			case "cylinder":
				return await Done(Run("Cylinder projection", (UvMap m, Vector2[] uv2) =>
				{
					UvTools.Cylinder(m, faces2, uv2, axis ?? Vector3.UnitY, centre, c.TryGetProperty("fit", out var value14) && value14.GetBoolean());
				}));
			case "sphere":
				return await Done(Run("Sphere projection", (UvMap m, Vector2[] uv2) =>
				{
					UvTools.Sphere(m, faces2, uv2, axis ?? Vector3.UnitY, centre);
				}));
			case "view":
			case "view_fit":
			{
				Matrix4x4? matrix4x = s.UvMeshToClip();
				if (matrix4x.HasValue)
				{
					Matrix4x4 matrix2 = matrix4x.GetValueOrDefault();
					return await Done(Run((kind == "view") ? "Project from view" : "Project from view (fit)", (UvMap m, Vector2[] uv2) =>
					{
						UvTools.FromView(m, faces2, uv2, matrix2, kind == "view_fit");
					}));
				}
				return new
				{
					ok = false,
					error = "The 3D view has not drawn yet."
				};
			}
			default:
				throw new ArgumentException("kind: planar, cube, cylinder, sphere, view or view_fit");
			}
		}
		case "api.uv.reset":
			return await Done(Run("Reset UVs", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.Reset(m, s.UvTargetFaces(m), uv2);
			}));
		case "api.uv.pack":
			return await Done(Run("Pack islands", (UvMap m, Vector2[] uv2) =>
			{
				UvPack.Pack(m, UvTools.Islands(m, s.UvTargetFaces(m)), uv2, OptFloat(c, "margin") ?? 0.005f, !c.TryGetProperty("rotate", out var value14) || value14.GetBoolean());
			}));
		case "api.uv.average_scale":
			return await Done(Run("Average islands scale", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.AverageScale(m, UvTools.Islands(m, s.UvTargetFaces(m)), uv2);
			}));
		case "api.uv.density":
		{
			float ppm = OptFloat(c, "pixels_per_metre") ?? throw new ArgumentException("pixels_per_metre: the texel density wanted");
			return await Done(Run("Set texel density", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.SetDensity(m, UvTools.Islands(m, s.UvTargetFaces(m)), uv2, ppm, textureSize);
			}));
		}
		case "api.uv.transform":
		{
			List<int> corners4 = Sticky(s, map);
			Vector2 vector2 = ((c.TryGetProperty("offset", out var value8) && value8.ValueKind == JsonValueKind.Array) ? new Vector2(value8[0].GetSingle(), value8[1].GetSingle()) : Vector2.Zero);
			float valueOrDefault = OptFloat(c, "rotation").GetValueOrDefault();
			Vector2 scales;
			if (c.TryGetProperty("scale", out var value9))
			{
				scales = ((value9.ValueKind == JsonValueKind.Number) ? new Vector2(value9.GetSingle()) : new Vector2(value9[0].GetSingle(), value9[1].GetSingle()));
			}
			else
			{
				scales = Vector2.One;
			}
			Vector2 vector3 = ((c.TryGetProperty("pivot_uv", out var value10) && value10.ValueKind == JsonValueKind.Array) ? new Vector2(value10[0].GetSingle(), value10[1].GetSingle()) : s.UvPivotOf(map, corners4, map.Uv));
			Matrix3x2 matrix = Matrix3x2.CreateTranslation(-vector3) * Matrix3x2.CreateScale(scales) * Matrix3x2.CreateRotation(valueOrDefault * (float)Math.PI / 180f) * Matrix3x2.CreateTranslation(vector3 + vector2);
			return await Done(Run("Transform UVs", (UvMap _, Vector2[] uv2) =>
			{
				UvTools.Transform(corners4, uv2, matrix);
			}));
		}
		case "api.uv.align":
		{
			UvAlign to2 = (Str(c, "to") ?? "left").ToLowerInvariant() switch
			{
				"right" => UvAlign.Right, 
				"top" => UvAlign.Top, 
				"bottom" => UvAlign.Bottom, 
				"center_u" => UvAlign.CenterU, 
				"center_v" => UvAlign.CenterV, 
				_ => UvAlign.Left, 
			};
			List<int> corners = Sticky(s, map);
			return await Done(Run("Align UVs", (UvMap _, Vector2[] uv2) =>
			{
				UvTools.Align(corners, uv2, to2);
			}));
		}
		case "api.uv.mirror":
		{
			bool u = !string.Equals(Str(c, "axis"), "v", StringComparison.OrdinalIgnoreCase);
			List<int> corners5 = Sticky(s, map);
			Vector2 p = s.UvPivotOf(map, corners5, map.Uv);
			return await Done(Run(u ? "Mirror UVs along U" : "Mirror UVs along V", (UvMap _, Vector2[] uv2) =>
			{
				UvTools.Mirror(corners5, uv2, u, p);
			}));
		}
		case "api.uv.weld":
		{
			List<int> corners6 = Sticky(s, map);
			return await Done(Run("Weld UVs", (UvMap _, Vector2[] uv2) =>
			{
				UvTools.Weld(corners6, uv2);
			}));
		}
		case "api.uv.merge":
		{
			List<int> corners3 = Sticky(s, map);
			float d = OptFloat(c, "distance") ?? (0.5f / (float)textureSize);
			return await Done(Run("Merge UVs by distance", (UvMap _, Vector2[] uv2) =>
			{
				UvTools.MergeByDistance(corners3, uv2, d);
			}));
		}
		case "api.uv.stitch":
		{
			if (s.UvSelected.Count == 0)
			{
				return new
				{
					ok = false,
					error = "Select the border UVs to stitch first (uv_select)."
				};
			}
			HashSet<int> withPartners = new HashSet<int>(s.UvSelected);
			HashSet<int> hashSet = s.UvSelected.Select((int x) => map.PositionVertex[x]).ToHashSet();
			for (int num5 = 0; num5 < map.CornerCount; num5++)
			{
				if (hashSet.Contains(map.PositionVertex[num5]))
				{
					withPartners.Add(num5);
				}
			}
			bool snap = !c.TryGetProperty("snap", out var value13) || value13.GetBoolean();
			return await Done(Run("Stitch", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.Stitch(m, withPartners, uv2, snap);
			}));
		}
		case "api.uv.relax":
		{
			List<int> corners2 = s.UvTargetCorners(map);
			int it = Int(c, "iterations", 40);
			return await Done(Run("Minimize stretch", (UvMap m, Vector2[] uv2) =>
			{
				UvTools.Relax(m, corners2, uv2, it);
			}));
		}
		case "api.uv.snap_pixels":
		{
			List<int> corners7 = Sticky(s, map);
			bool centers = c.TryGetProperty("centers", out var value12) && value12.GetBoolean();
			return await Done(Run("Snap UVs to pixels", (UvMap _, Vector2[] uv2) =>
			{
				UvTools.SnapToPixels(corners7, uv2, textureSize, centers);
			}));
		}
		case "api.uv.seams_from_islands":
			return await Done(s.UvSeams(UvTools.SeamsFromIslands(map), clear: false, "Seams from islands"));
		case "api.uv.clear_seams":
		case "api.uv.mark_seams":
		{
			bool flag4 = op == "api.uv.clear_seams";
			return await Done(s.UvSeams(UvTools.SelectedEdges(map, s.UvSelected), flag4, flag4 ? "Clear seams" : "Mark seams"));
		}
		case "api.uv.pin":
		case "api.uv.unpin":
		{
			bool flag3 = op == "api.uv.unpin";
			return await Done(s.UvPins(s.UvSelected.Select((int x) => map.Position[x]), flag3, flag3 ? "Unpin UVs" : "Pin UVs"));
		}
		case "api.uv.view":
		{
			if (!_window.UvPane.IsOpen)
			{
				_window.SetUvEditorOpen(open: true);
			}
			UvEditorPane pane = _window.UvPane;
			string text5 = Str(c, "background");
			if (text5 != null)
			{
				if (text5.Contains('\\') || text5.Contains('/'))
				{
					UvEditorPane uvEditorPane = pane;
					uvEditorPane.SetBackgroundImage(await UvEditorPane.LoadImage(text5));
				}
				else
				{
					pane.SetBackgroundMode(Enum.Parse<UvBackground>(text5, ignoreCase: true));
				}
			}
			string text6 = Str(c, "stretch");
			if (text6 != null)
			{
				pane.SetStretchMode(Enum.Parse<UvStretchView>(text6, ignoreCase: true));
			}
			if (c.TryGetProperty("texture_size", out var value11) && value11.ValueKind == JsonValueKind.Number)
			{
				pane.SetTextureSize(value11.GetInt32());
			}
			string text7 = Str(c, "frame");
			if (text7 != null)
			{
				pane.FrameAll(text7 == "selected");
			}
			pane.Redraw(force: true);
			return new
			{
				ok = true,
				info = UvInfo(s, map, textureSize)
			};
		}
		case "api.uv.capture":
		{
			if (!_window.UvPane.IsOpen)
			{
				_window.SetUvEditorOpen(open: true);
			}
			await Task.Delay(150);
			_window.UvPane.Redraw(force: true);
			(byte[] Pixels, int Width, int Height) tuple = _window.UvPane.Capture();
			byte[] item = tuple.Pixels;
			int item2 = tuple.Width;
			int item3 = tuple.Height;
			string path = Str(c, "path") ?? Path.Combine(Path.GetTempPath(), "ncwe-uv-editor.png");
			WritePng(path, item, item2, item3);
			return new
			{
				ok = true,
				path = path,
				width = item2,
				height = item3
			};
		}
		case "api.uv.bench":
		{
			if (!_window.UvPane.IsOpen)
			{
				_window.SetUvEditorOpen(open: true);
			}
			int num = Int(c, "n", 20);
			UvEditorPane.BenchBands = Int(c, "bands", 0);
			_window.UvPane.Redraw(force: true);
			FrameProfile.Snapshot(reset: true);
			Stopwatch stopwatch = Stopwatch.StartNew();
			for (int num2 = 0; num2 < num; num2++)
			{
				_window.UvPane.Redraw(force: true);
			}
			double redraw_ms = stopwatch.Elapsed.TotalMilliseconds / (double)num;
			stopwatch.Restart();
			object parts = FrameProfile.Snapshot(reset: true);
			UvEditorPane.BenchBands = 0;
			for (int num3 = 0; num3 < num; num3++)
			{
				_ = s.UvMap;
			}
			double map_access_ms = stopwatch.Elapsed.TotalMilliseconds / (double)num;
			stopwatch.Restart();
			for (int num4 = 0; num4 < num; num4++)
			{
				_window.UvPane.Refresh();
			}
			double refresh_ms = stopwatch.Elapsed.TotalMilliseconds / (double)num;
			return new
			{
				ok = true,
				redraw_ms = redraw_ms,
				map_access_ms = map_access_ms,
				refresh_ms = refresh_ms,
				faces = map.FaceCount,
				parts = parts
			};
		}
		case "api.uv.transform_modal":
		{
			if (!_window.UvPane.IsOpen)
			{
				_window.SetUvEditorOpen(open: true);
			}
			Vector2 viewSize = _window.UvPane.ViewSize;
			Vector2 vector = Pixel("from", viewSize / 2f);
			Vector2 to = Pixel("to", vector + new Vector2(40f, 0f));
			if (!_window.UvPane.DriveTransform((Str(c, "kind") ?? "G").ToUpperInvariant()[0], vector, to))
			{
				return new
				{
					ok = false,
					error = s.Status
				};
			}
			return await Done(ok: true);
		}
		default:
			throw new InvalidOperationException("Unknown UV command: " + op);
		}
		async Task<object> Done(bool ok, string? note = null)
		{
			await WaitEdited(s);
			if (_window.UvPane.IsOpen)
			{
				_window.UvPane.Redraw(force: true);
			}
			UvMap uvMap = s.UvMap;
			bool ok2 = ok;
			string error;
			if (ok)
			{
				error = null;
			}
			else
			{
				error = ((s.Error.Length > 0) ? s.Error : (note ?? "Nothing changed."));
			}
			return new
			{
				ok = ok2,
				error = error,
				status = s.Status,
				info = ((uvMap == null) ? null : UvInfo(s, uvMap, textureSize))
			};
		}
		Vector2 Pixel(string key, Vector2 fallback)
		{
			if (!c.TryGetProperty(key, out var value14) || value14.ValueKind != JsonValueKind.Array)
			{
				return fallback;
			}
			return new Vector2(value14[0].GetSingle(), value14[1].GetSingle());
		}
		bool Run(string label, Action<UvMap, Vector2[]> tool)
		{
			return s.UvRun(label, tool);
		}
	}

	private static List<int> Sticky(StudioSession s, UvMap map)
	{
		return map.Sticky(s.UvTargetCorners(map)).ToList();
	}

	private static Vector3 Center3(UvMap map, IEnumerable<int> faces)
	{
		Vector3 vector = new Vector3(float.PositiveInfinity);
		Vector3 vector2 = new Vector3(float.NegativeInfinity);
		foreach (int item in UvTools.Corners(faces))
		{
			vector = Vector3.Min(vector, map.Position[item]);
			vector2 = Vector3.Max(vector2, map.Position[item]);
		}
		if (!float.IsFinite(vector.X))
		{
			return Vector3.Zero;
		}
		return (vector + vector2) / 2f;
	}

	private static void UvSelectBy(StudioSession s, UvMap map, JsonElement select)
	{
		string text = (Str(select, "by") ?? "all").ToLowerInvariant();
		bool additive = select.TryGetProperty("additive", out var value) && value.GetBoolean();
		bool subtract = select.TryGetProperty("subtract", out var value2) && value2.GetBoolean();
		IEnumerable<int> corners = text switch
		{
			"all" => Enumerable.Range(0, map.CornerCount), 
			"none" => Array.Empty<int>(), 
			"flipped" => UvTools.Corners(UvTools.Flipped(map)), 
			"overlapping" => UvTools.Corners(UvTools.Overlapping(map)), 
			"pinned" => Enumerable.Range(0, map.CornerCount).Where(map.IsPinned), 
			"island" => UvTools.Corners(map.IslandFaces(UvMap.FacesOfCorners(s.UvSelected))), 
			"box" => Box(), 
			"items" => UvTools.Corners(Items()), 
			_ => throw new ArgumentException("uv_select by: all, none, invert, flipped, overlapping, pinned, island, box (min, max [u, v]), items ([[part, face]...])"), 
		};
		if (text == "invert")
		{
			s.UvSelectInvert(map);
		}
		else
		{
			s.UvSelect(corners, additive, subtract);
		}
		IEnumerable<int> Box()
		{
			JsonElement property = select.GetProperty("min");
			JsonElement property2 = select.GetProperty("max");
			Vector2 lo = new Vector2(property[0].GetSingle(), property[1].GetSingle());
			Vector2 hi = new Vector2(property2[0].GetSingle(), property2[1].GetSingle());
			return map.Sticky(from c in Enumerable.Range(0, map.CornerCount)
				where map.Uv[c].X >= lo.X && map.Uv[c].Y >= lo.Y && map.Uv[c].X <= hi.X && map.Uv[c].Y <= hi.Y
				select c);
		}
		IEnumerable<int> Items()
		{
			HashSet<(int, int)> wanted = (from i in @select.GetProperty("items").EnumerateArray()
				select (i[0].GetInt32(), i[1].GetInt32())).ToHashSet();
			return from f in Enumerable.Range(0, map.FaceCount)
				where wanted.Contains((map.Faces[f].Part, map.Faces[f].Face))
				select f;
		}
	}

	private static object UvInfo(StudioSession s, UvMap map, int textureSize)
	{
		List<int> faces = Enumerable.Range(0, map.FaceCount).ToList();
		(Vector2, Vector2) tuple = UvMap.Bounds(map.Uv);
		int num = Math.Min(40, map.IslandCount);
		Vector2[] islandMin = Enumerable.Repeat(new Vector2(float.PositiveInfinity), num).ToArray();
		Vector2[] islandMax = Enumerable.Repeat(new Vector2(float.NegativeInfinity), num).ToArray();
		int[] islandFaces = new int[num];
		for (int i = 0; i < map.FaceCount; i++)
		{
			int num2 = map.Island[i];
			if (num2 < num)
			{
				islandFaces[num2]++;
				for (int j = 0; j < 3; j++)
				{
					islandMin[num2] = Vector2.Min(islandMin[num2], map.Uv[i * 3 + j]);
					islandMax[num2] = Vector2.Max(islandMax[num2], map.Uv[i * 3 + j]);
				}
			}
		}
		return new
		{
			mesh = s.MeshEditId,
			channel = map.Channel,
			faces = map.FaceCount,
			islands = map.IslandCount,
			uv_vertices = map.UvVertexCount,
			bounds = new
			{
				min = new float[2]
				{
					R(tuple.Item1.X),
					R(tuple.Item1.Y)
				},
				max = new float[2]
				{
					R(tuple.Item2.X),
					R(tuple.Item2.Y)
				}
			},
			pixels_per_metre = R(UvTools.PixelsPerMetre(map, faces, map.Uv, textureSize)),
			texture_size = textureSize,
			flipped = UvTools.Flipped(map).Count,
			overlapping = UvTools.Overlapping(map).Count,
			seams = map.Seams.Count,
			pins = map.Pins.Count,
			orientation = map.Orientation,
			selected = new
			{
				corners = s.UvSelected.Count,
				uv_vertices = s.UvSelected.Select((int c) => map.UvVertex[c]).Distinct().Count(),
				faces = Enumerable.Count(s.UvTargetFaces(map), (int f) => s.UvSelected.Contains(f * 3))
			},
			material = (s.UvMaterial ?? "all"),
			materials = (from m in s.UvMaterials()
				select new
				{
					name = m.Name,
					parts = m.Parts,
					faces = m.Faces
				}).ToArray(),
			mode = s.UvSelectMode.ToString().ToLowerInvariant(),
			sync = s.UvSync,
			editor_open = s.UvEditorOpen,
			cursor = new float[2]
			{
				R(s.UvCursor.X),
				R(s.UvCursor.Y)
			},
			island_bounds = (from num3 in Enumerable.Range(0, num)
				select new
				{
					faces = islandFaces[num3],
					min = new float[2]
					{
						R(islandMin[num3].X),
						R(islandMin[num3].Y)
					},
					max = new float[2]
					{
						R(islandMax[num3].X),
						R(islandMax[num3].Y)
					}
				}).ToArray()
		};
	}

	private async Task<object> VfxApi(StudioSession s, string op, JsonElement c)
	{
		VfxWorkspace vfx = _window.Vfx;
		bool flag;
		switch (op)
		{
		case "api.vfx.catalog":
		case "api.vfx.state":
		case "api.vfx.library":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag && !vfx.IsOpen && (!(op == "api.vfx.open") || !c.TryGetProperty("on", out var value) || value.GetBoolean()) && !_window.SetVfxOpen(open: true))
		{
			throw new InvalidOperationException("Open the game first: the VFX editor needs its pictures.");
		}
		VfxDocument document = vfx.Document;
		VfxTarget vfxTarget2;
		string text3;
		bool color;
		int channels2;
		JsonElement value2;
		VfxSelection owner2;
		switch (op)
		{
		case "api.vfx.state":
			return VfxState(vfx);
		case "api.vfx.open":
		{
			_window.SetVfxOpen(!c.TryGetProperty("on", out var value16) || value16.GetBoolean());
			return VfxState(vfx);
		}
		case "api.vfx.catalog":
			return VfxCatalogJson();
		case "api.vfx.library":
			return new
			{
				ok = true,
				effects = (from a in s.Vfx.List()
					select new
					{
						id = a.Id,
						name = a.Name,
						emitters = a.Emitters.Count,
						seconds = a.Length,
						loops = a.Loop,
						source = a.Source,
						modified = a.Modified
					}).ToArray()
			};
		case "api.vfx.new":
		{
			VfxAsset vfxAsset3 = (VfxPresets.Effect(Str(c, "preset") ?? "empty") ?? throw new ArgumentException("preset: " + string.Join(", ", VfxPresets.Effects.Select((VfxPresets.EffectPreset p) => p.Key)))).Make();
			string text2 = Str(c, "name");
			if (text2 != null && text2.Length > 0)
			{
				vfxAsset3.Name = text2;
			}
			if (c.TryGetProperty("effect", out var value6))
			{
				vfxAsset3 = ParseAsset(value6);
			}
			vfx.NewEffect(vfxAsset3);
			return VfxState(vfx);
		}
		case "api.vfx.load":
		{
			string text = Str(c, "id") ?? Str(c, "name") ?? throw new ArgumentException("id (or name) of an effect of the library is required.");
			VfxAsset asset = s.Vfx.Find(text) ?? throw new KeyNotFoundException("No effect " + text + " in the library (api.vfx.library lists them).");
			if (document.Dirty && document.Asset.Emitters.Count > 0)
			{
				vfx.Save();
			}
			vfx.Open(asset);
			return VfxState(vfx);
		}
		case "api.vfx.from_game":
		{
			string text8 = Str(c, "path") ?? throw new ArgumentException("path of a .effect or .particle of the game is required.");
			if (s.Index == null || !s.Index.Contains(text8))
			{
				throw new FileNotFoundException("The game has no " + text8 + " (search_assets kind effect/particle finds them).");
			}
			if (!vfx.OpenGame(text8))
			{
				throw new InvalidDataException(text8 + " could not be read.");
			}
			return VfxState(vfx);
		}
		case "api.vfx.import":
		{
			string text5 = Str(c, "path") ?? throw new ArgumentException("path of a folder of .vfx.json effects (or one .vfx.json) is required.");
			if (!File.Exists(text5) && !Directory.Exists(text5))
			{
				throw new FileNotFoundException("No such file or folder: " + text5);
			}
			IReadOnlyList<VfxAsset> readOnlyList = s.Vfx.ImportPackage(text5, Str(c, "prefix"));
			if (readOnlyList.Count > 0)
			{
				vfx.Open(readOnlyList[0]);
			}
			return new
			{
				ok = true,
				imported = readOnlyList.Select((VfxAsset a) => new
				{
					id = a.Id,
					name = a.Name,
					emitters = a.Emitters.Count
				}).ToArray(),
				open = readOnlyList.FirstOrDefault()?.Id
			};
		}
		case "api.vfx.texture":
		{
			string file = Str(c, "path") ?? throw new ArgumentException("path of an image file is required.");
			return new
			{
				ok = true,
				path = vfx.ImportTexture(file, Str(c, "name"))
			};
		}
		case "api.vfx.textures":
			return new
			{
				ok = true,
				textures = (from name2 in s.Vfx.Textures()
					select new
					{
						name = name2,
						path = VfxPaths.Texture(name2)
					}).ToArray()
			};
		case "api.vfx.get":
			return new
			{
				ok = true,
				effect = JsonNode.Parse(document.Asset.ToJson(indented: false)),
				selection = Selection(document.Selection)
			};
		case "api.vfx.put":
		{
			if (!c.TryGetProperty("effect", out var value24))
			{
				throw new ArgumentException("effect (the whole effect as api.vfx.get returns it) is required.");
			}
			document.Replace(ParseAsset(value24));
			return VfxState(vfx);
		}
		case "api.vfx.edit":
		{
			VfxTarget t = Target(document.Asset, Str(c, "target") ?? "effect");
			if (!c.TryGetProperty("set", out var value9) || value9.ValueKind != JsonValueKind.Object)
			{
				throw new ArgumentException("set (an object of the fields to change) is required.");
			}
			Apply(document, t, JsonNode.Parse(value9.GetRawText()).AsObject());
			document.Select(t.Selection);
			return new
			{
				ok = true,
				target = t.Name,
				selection = Selection(document.Selection),
				part = Part(document.Asset, t)
			};
		}
		case "api.vfx.add":
		{
			VfxTarget t2;
			switch (Str(c, "what") ?? throw new ArgumentException("what: emitter, module, light, sound or burst."))
			{
			case "emitter":
			{
				VfxEmitter vfxEmitter = ((c.TryGetProperty("emitter", out var value25) && value25.ValueKind == JsonValueKind.Object) ? ParseNode<VfxEmitter>(JsonNode.Parse(value25.GetRawText())) : (VfxPresets.Emitter(Str(c, "preset") ?? "empty") ?? throw new ArgumentException("preset: " + string.Join(", ", VfxPresets.Emitters.Select((VfxPresets.Preset p) => p.Key)))).Make());
				string text6 = Str(c, "name");
				if (text6 != null && text6.Length > 0)
				{
					vfxEmitter.Name = text6;
				}
				int num5 = document.AddEmitter(vfxEmitter, Int(c, "at", -1));
				t2 = Target(document.Asset, "emitter:" + num5);
				break;
			}
			case "module":
			{
				VfxTarget vfxTarget3 = Target(document.Asset, "emitter:" + (Str(c, "emitter") ?? Int(c, "emitter", 0).ToString()));
				string text7 = Str(c, "kind") ?? throw new ArgumentException("kind: a module key of api.vfx.catalog.");
				VfxModuleDef vfxModuleDef = VfxCatalog.Module(text7) ?? throw new ArgumentException("No module " + text7 + ": " + string.Join(", ", VfxCatalog.Modules.Select((VfxModuleDef m) => m.Key)));
				int value26 = document.AddModule(vfxTarget3.Emitter, vfxModuleDef.Kind);
				t2 = Target(document.Asset, $"module:{vfxTarget3.Emitter}/{value26}");
				break;
			}
			case "light":
				document.Edit((VfxAsset a) =>
				{
					a.Lights.Add(new VfxLight
					{
						Name = (Str(c, "name") ?? ("Light " + (a.Lights.Count + 1)))
					});
				}, structure: true);
				t2 = Target(document.Asset, "light:" + (document.Asset.Lights.Count - 1));
				break;
			case "sound":
				document.Edit((VfxAsset a) =>
				{
					a.Sounds.Add(new VfxSound
					{
						Event = (Str(c, "event") ?? "")
					});
				}, structure: true);
				t2 = Target(document.Asset, "sound:" + (document.Asset.Sounds.Count - 1));
				break;
			case "burst":
			{
				VfxTarget owner = Target(document.Asset, "emitter:" + (Str(c, "emitter") ?? Int(c, "emitter", 0).ToString()));
				document.Edit((VfxAsset a) =>
				{
					a.Emitters[owner.Emitter].Bursts.Add(new VfxBurst
					{
						Time = Float(c, "time", 0f),
						Count = Int(c, "count", 10),
						TimeRange = Float(c, "time_range", 0f),
						Repeat = Float(c, "repeat", 0f)
					});
				}, structure: true);
				t2 = owner with
				{
					Selection = new VfxSelection(VfxPart.Emission, owner.Emitter)
				};
				break;
			}
			default:
				throw new ArgumentException("what: emitter, module, light, sound or burst.");
			}
			if (c.TryGetProperty("set", out var value27) && value27.ValueKind == JsonValueKind.Object)
			{
				Apply(document, t2, JsonNode.Parse(value27.GetRawText()).AsObject());
			}
			document.Select(t2.Selection);
			return new
			{
				ok = true,
				target = t2.Name,
				selection = Selection(document.Selection),
				part = Part(document.Asset, t2)
			};
		}
		case "api.vfx.remove":
		{
			VfxTarget target = Target(document.Asset, Str(c, "target") ?? throw new ArgumentException("target is required."));
			switch (target.Kind)
			{
			case "emitter":
				document.RemoveEmitter(target.Emitter);
				break;
			case "module":
				document.RemoveModule(target.Emitter, target.Index);
				break;
			case "light":
				document.Edit((VfxAsset a) =>
				{
					a.Lights.RemoveAt(target.Index);
				}, structure: true);
				break;
			case "sound":
				document.Edit((VfxAsset a) =>
				{
					a.Sounds.RemoveAt(target.Index);
				}, structure: true);
				break;
			case "burst":
				document.Edit((VfxAsset a) =>
				{
					a.Emitters[target.Emitter].Bursts.RemoveAt(Int(c, "index", 0));
				}, structure: true);
				break;
			default:
				throw new ArgumentException("Only emitters, modules, lights and sounds are removed.");
			}
			return VfxState(vfx);
		}
		case "api.vfx.move":
		{
			VfxTarget vfxTarget = Target(document.Asset, Str(c, "target") ?? throw new ArgumentException("target is required."));
			int to = Int(c, "to", -1);
			if (vfxTarget.Kind == "emitter")
			{
				document.MoveEmitter(vfxTarget.Emitter, to);
			}
			else
			{
				if (!(vfxTarget.Kind == "module"))
				{
					throw new ArgumentException("Emitters and modules are moved.");
				}
				document.MoveModule(vfxTarget.Emitter, vfxTarget.Index, to);
			}
			return VfxState(vfx);
		}
		case "api.vfx.select":
			vfxTarget2 = Target(document.Asset, Str(c, "target") ?? "effect");
			document.Select(vfxTarget2.Selection);
			text3 = Str(c, "curve");
			if (text3 != null)
			{
				if (vfxTarget2.Kind == "module")
				{
					VfxParam vfxParam = document.Asset.Emitters[vfxTarget2.Emitter].Modules[vfxTarget2.Index].Def.Param(text3);
					if ((object)vfxParam != null && vfxParam.Type == VfxParamType.Value)
					{
						int channels = vfxParam.Channels;
						flag = vfxParam.Color;
						color = flag;
						channels2 = channels;
						goto IL_11d4;
					}
				}
				switch (text3)
				{
				case "rate":
				case "radius":
				case "intensity":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (!flag)
				{
					throw new ArgumentException("curve: a value parameter of the target.");
				}
				channels2 = 1;
				color = false;
				goto IL_11d4;
			}
			goto IL_1210;
		case "api.vfx.undo":
		{
			int num3 = Math.Max(1, Int(c, "steps", 1));
			int num4;
			for (num4 = 0; num4 < num3; num4++)
			{
				if (!document.Undo())
				{
					break;
				}
			}
			return new
			{
				ok = true,
				undone = num4
			};
		}
		case "api.vfx.redo":
		{
			int num = Math.Max(1, Int(c, "steps", 1));
			int num2;
			for (num2 = 0; num2 < num; num2++)
			{
				if (!document.Redo())
				{
					break;
				}
			}
			return new
			{
				ok = true,
				redone = num2
			};
		}
		case "api.vfx.save":
		{
			string name = Str(c, "name");
			if (name != null && name.Length > 0)
			{
				document.Edit((VfxAsset a) =>
				{
					a.Name = name;
				}, structure: true);
			}
			VfxAsset vfxAsset = vfx.Save() ?? throw new InvalidOperationException("The library is not available.");
			return new
			{
				ok = true,
				id = vfxAsset.Id,
				name = vfxAsset.Name,
				effect_path = VfxPaths.Effect(vfxAsset.Id)
			};
		}
		case "api.vfx.place":
		{
			Vector3? gamePosition = ((c.TryGetProperty("position", out var value15) && value15.ValueKind == JsonValueKind.Array && value15.GetArrayLength() == 3) ? new Vector3?(new Vector3(value15[0].GetSingle(), value15[1].GetSingle(), value15[2].GetSingle())) : ((Vector3?)null));
			string id = _window.PlaceVfx(gamePosition) ?? throw new InvalidOperationException("The effect could not be placed (save it first, open the game).");
			return new
			{
				ok = true,
				id = id,
				resource = VfxPaths.Effect(document.Asset.Id),
				hint = "An Effect element of the project: it plays in the 3D view and an export (ArchiveXL or Open77) writes its game files."
			};
		}
		case "api.vfx.export":
		{
			List<string> ids = new List<string>();
			if (c.TryGetProperty("ids", out var value7) && value7.ValueKind == JsonValueKind.Array)
			{
				ids.AddRange(from x in value7.EnumerateArray()
					select x.GetString() ?? "" into x
					where x.Length > 0
					select x);
			}
			if (c.TryGetProperty("names", out var value8) && value8.ValueKind == JsonValueKind.Array)
			{
				foreach (string item in from x in value8.EnumerateArray()
					select x.GetString() ?? "")
				{
					ids.Add((s.Vfx.Find(item) ?? throw new ArgumentException("No effect " + item + " in the library.")).Id);
				}
			}
			foreach (string item2 in ids)
			{
				if (s.Vfx.Get(item2) == null)
				{
					throw new ArgumentException("No effect with id " + item2 + " in the library.");
				}
			}
			string folder = Str(c, "path") ?? throw new ArgumentException("path (an export folder outside the game) is required.");
			ExportResult exportResult = (await s.ExportLibraryEffectsAsync(ids.Distinct().ToArray(), folder, Str(c, "name") ?? "VFX library effects")) ?? throw new InvalidOperationException((s.Error.Length > 0) ? s.Error : "Export failed.");
			return new
			{
				ok = true,
				directory = exportResult.Directory,
				effects = (from i in ids.Distinct()
					select new
					{
						id = i,
						effect = VfxPaths.Effect(i)
					}).ToArray(),
				hint = "archive\\pc\\mod of the directory goes into the game (or zipped as an Open77 resource's preload_mod); the effects play by their effect paths."
			};
		}
		case "api.vfx.rename":
		{
			VfxAsset vfxAsset4 = s.Vfx.Rename(Str(c, "id") ?? throw new ArgumentException("id is required."), Str(c, "name") ?? "");
			return new
			{
				ok = true,
				id = vfxAsset4.Id,
				name = vfxAsset4.Name
			};
		}
		case "api.vfx.duplicate":
		{
			VfxAsset vfxAsset2 = s.Vfx.Duplicate(Str(c, "id") ?? document.Asset.Id);
			return new
			{
				ok = true,
				id = vfxAsset2.Id,
				name = vfxAsset2.Name
			};
		}
		case "api.vfx.delete":
			s.Vfx.Delete(Str(c, "id") ?? throw new ArgumentException("id is required."));
			return new
			{
				ok = true
			};
		case "api.vfx.play":
		{
			VfxViewport vfxViewport = vfx.Scene3D ?? throw new InvalidOperationException("The VFX scene is not ready.");
			if (c.TryGetProperty("playing", out var value10))
			{
				vfx.SetPlaying(value10.GetBoolean());
			}
			if (c.TryGetProperty("speed", out var value11))
			{
				vfxViewport.Speed = Math.Clamp(value11.GetSingle(), 0.01f, 10f);
			}
			if (c.TryGetProperty("loop", out var value12))
			{
				vfxViewport.LoopPlayback = value12.GetBoolean();
			}
			string text4 = Str(c, "motion");
			if (text4 != null)
			{
				vfxViewport.Motion = Enum.Parse<VfxViewport.MotionKind>(text4, ignoreCase: true);
			}
			if (c.TryGetProperty("restart", out var value13) && value13.GetBoolean())
			{
				vfxViewport.Restart();
			}
			if (c.TryGetProperty("seek", out var value14))
			{
				vfxViewport.Seek(value14.GetSingle());
			}
			return VfxState(vfx);
		}
		case "api.vfx.view":
		{
			VfxViewport vfxViewport2 = vfx.Scene3D ?? throw new InvalidOperationException("The VFX scene is not ready.");
			if (c.TryGetProperty("frame", out var value17) && value17.GetBoolean())
			{
				vfxViewport2.FrameEffect();
			}
			if (c.TryGetProperty("yaw", out value2) || c.TryGetProperty("pitch", out value2) || c.TryGetProperty("distance", out value2))
			{
				(float, float, float) view2 = vfxViewport2.View;
				vfxViewport2.SetView(Float(c, "yaw", view2.Item1), Float(c, "pitch", view2.Item2), c.TryGetProperty("distance", out var value18) ? new float?(value18.GetSingle()) : ((float?)null));
			}
			if (c.TryGetProperty("grid", out var value19))
			{
				vfxViewport2.ShowGrid = value19.GetBoolean();
			}
			if (c.TryGetProperty("shapes", out var value20))
			{
				vfxViewport2.ShowShapes = value20.GetBoolean();
			}
			if (c.TryGetProperty("bounds", out var value21))
			{
				vfxViewport2.ShowBounds = value21.GetBoolean();
			}
			if (c.TryGetProperty("background", out var value22) && value22.ValueKind == JsonValueKind.Array)
			{
				vfxViewport2.Background = new Vector3(value22[0].GetSingle(), value22[1].GetSingle(), value22[2].GetSingle());
			}
			if (c.TryGetProperty("exposure", out var value23))
			{
				vfxViewport2.Exposure = value23.GetSingle();
			}
			return new
			{
				ok = true,
				view = new
				{
					yaw = vfxViewport2.View.Yaw,
					pitch = vfxViewport2.View.Pitch,
					distance = vfxViewport2.View.Distance
				},
				grid = vfxViewport2.ShowGrid,
				shapes = vfxViewport2.ShowShapes,
				bounds = vfxViewport2.ShowBounds,
				exposure = vfxViewport2.Exposure
			};
		}
		case "api.vfx.screenshot":
		{
			VfxViewport v = vfx.Scene3D ?? throw new InvalidOperationException("The VFX scene is not ready.");
			if (c.TryGetProperty("yaw", out value2) || c.TryGetProperty("pitch", out value2) || c.TryGetProperty("distance", out value2))
			{
				(float, float, float) view = v.View;
				v.SetView(Float(c, "yaw", view.Item1), Float(c, "pitch", view.Item2), c.TryGetProperty("distance", out var value3) ? new float?(value3.GetSingle()) : ((float?)null));
			}
			if (c.TryGetProperty("frame", out var value4) && value4.GetBoolean())
			{
				v.FrameEffect();
			}
			if (c.TryGetProperty("time", out var value5))
			{
				vfx.SetPlaying(playing: false);
				v.Seek(value5.GetSingle());
			}
			await Task.Delay(Math.Clamp(Int(c, "settle_ms", 400), 50, 5000));
			(byte[], int, int) tuple = v.Capture() ?? throw new InvalidOperationException("The VFX scene could not be captured.");
			string fullPath = Path.GetFullPath(Str(c, "path") ?? Path.Combine(Path.GetTempPath(), "ncwe-vfx.png"));
			Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
			File.WriteAllBytes(fullPath, VfxImages.Png(tuple.Item1, tuple.Item2, tuple.Item3, Math.Clamp(Int(c, "max_width", 1100), 160, 3840)));
			return new
			{
				ok = true,
				path = fullPath,
				time = v.Time,
				particles = v.Particles,
				emitters_drawn = v.Emitters.Shown,
				emitters = v.Emitters.Total,
				renderer = v.Diagnostic()
			};
		}
		default:
			{
				throw new ArgumentException("Unknown command " + op);
			}
			IL_1210:
			return new
			{
				ok = true,
				selection = Selection(document.Selection)
			};
			IL_11d4:
			owner2 = ((vfxTarget2.Kind == "emitter") ? new VfxSelection(VfxPart.Emission, vfxTarget2.Emitter) : vfxTarget2.Selection);
			vfx.EditCurve(owner2, text3, channels2, color, text3);
			goto IL_1210;
		}
	}

	private static object Selection(VfxSelection s)
	{
		return new
		{
			part = s.Part.ToString().ToLowerInvariant(),
			emitter = s.Emitter,
			index = s.Index
		};
	}

	private static object VfxState(VfxWorkspace w)
	{
		VfxDocument document = w.Document;
		VfxAsset asset = document.Asset;
		VfxViewport scene3D = w.Scene3D;
		return new
		{
			ok = true,
			open = w.IsOpen,
			id = asset.Id,
			name = asset.Name,
			saved = document.IsSaved,
			dirty = document.Dirty,
			seconds = asset.Length,
			loops = asset.Loop,
			source = asset.Source,
			emitters = asset.Emitters.Select((VfxEmitter e, int i) => new
			{
				index = i,
				name = e.Name,
				enabled = e.Enabled,
				solo = e.Solo,
				drawn = VfxCompiler.ToEmitter(e, 1u).Drawable,
				drawer = e.Renderer.Drawer.ToString(),
				shader = e.Renderer.Shader.ToString(),
				modules = e.Modules.Select((VfxModule m, int k) => new
				{
					index = k,
					kind = m.Def.Key,
					enabled = m.Enabled
				}).ToArray()
			}).ToArray(),
			lights = asset.Lights.Count,
			sounds = asset.Sounds.Count,
			selection = Selection(document.Selection),
			can_undo = document.CanUndo,
			can_redo = document.CanRedo,
			scene = ((scene3D == null) ? null : new
			{
				time = scene3D.Time,
				playing = scene3D.Playing,
				particles = scene3D.Particles,
				fps = Math.Round(scene3D.Fps),
				failed = scene3D.Failed,
				view = new
				{
					yaw = scene3D.View.Yaw,
					pitch = scene3D.View.Pitch,
					distance = scene3D.View.Distance
				}
			})
		};
	}

	private static object VfxCatalogJson()
	{
		return new
		{
			ok = true,
			modules = VfxCatalog.Modules.Select((VfxModuleDef m) => new
			{
				key = m.Key,
				label = m.Label,
				stage = m.Stage.ToString().ToLowerInvariant(),
				description = m.Description,
				played_in_editor = m.Simulated,
				parameters = m.Params.Select((VfxParam p) => new
				{
					key = p.Key,
					label = p.Label,
					type = p.Type.ToString().ToLowerInvariant(),
					channels = p.Channels,
					color = p.Color,
					unit = p.Unit,
					hint = p.Hint,
					@default = ((p.Type == VfxParamType.Value) ? ((object)JsonNode.Parse(JsonSerializer.Serialize(p.DefaultValue, VfxAsset.CompactJson))) : ((object)p.Default)),
					min = p.Min,
					max = p.Max
				}).ToArray()
			}).ToArray(),
			drawers = VfxCatalog.Drawers.Select(((FxDrawer Drawer, string Label, string Hint) d) => new
			{
				drawer = JsonNamingPolicy.SnakeCaseLower.ConvertName(d.Drawer.ToString()),
				label = d.Label,
				hint = d.Hint
			}).ToArray(),
			materials = new
			{
				blackbody = new
				{
					template = "base\\fx\\shaders\\blackbodyradiation.mt",
					textures = VfxCatalog.TextureSlots(FxShader.Blackbody),
					parameters = VfxCatalog.BlackbodyParams
				},
				generic = new
				{
					template = "base\\fx\\shaders\\particles_generic_expanded.mt",
					textures = VfxCatalog.TextureSlots(FxShader.Generic),
					parameters = VfxCatalog.GenericParams
				},
				mesh = new
				{
					template = "engine\\materials\\metal_base.remt",
					parameters = VfxCatalog.MeshParams
				}
			},
			textures = VfxCatalog.SuggestedTextures.Select(((string Path, string Label, FxShader Shader, int Columns, int Rows) t) => new
			{
				path = t.Path,
				label = t.Label,
				shader = t.Shader.ToString().ToLowerInvariant(),
				columns = t.Columns,
				rows = t.Rows
			}).ToArray(),
			emitter_presets = VfxPresets.Emitters.Select((VfxPresets.Preset p) => new
			{
				key = p.Key,
				label = p.Label,
				description = p.Description
			}).ToArray(),
			effect_presets = VfxPresets.Effects.Select((VfxPresets.EffectPreset p) => new
			{
				key = p.Key,
				label = p.Label,
				description = p.Description
			}).ToArray(),
			values = "A value: a number or [x,y,z] (constant), {\"random\":[min,max]}, {\"ramp\":[start,end]}, {\"curve\":[[t,v],...]} (t 0..1 over the life; v a number or [x,y,z]), or {\"mode\":\"random\",\"a\":[...],\"b\":[...],\"uniform\":true}.",
			units = "Sizes are half extents in metres; rotations in turns (1 = 360°); colors 0..1; game space Z up."
		};
	}

	private static VfxTarget Target(VfxAsset a, string text)
	{
		string text2 = text;
		string rest = "";
		int num = text.IndexOf(':');
		if (num >= 0)
		{
			text2 = text.Substring(0, num).Trim().ToLowerInvariant();
			rest = text.Substring(num + 1).Trim();
		}
		switch (text2)
		{
		case "effect":
			return new VfxTarget("effect", "effect", -1, -1, VfxSelection.Effect);
		case "emission":
		case "emitter":
		{
			int emitter2 = Emitter(rest);
			return new VfxTarget("emitter", "emitter:" + emitter2, emitter2, -1, new VfxSelection((!(text2 == "emission")) ? VfxPart.Emitter : VfxPart.Emission, emitter2));
		}
		case "render":
		case "renderer":
		{
			int emitter = Emitter(rest);
			return new VfxTarget("renderer", "renderer:" + emitter, emitter, -1, new VfxSelection(VfxPart.Renderer, emitter));
		}
		case "burst":
		{
			int emitter3 = Emitter(rest);
			return new VfxTarget("burst", "burst:" + emitter3, emitter3, -1, new VfxSelection(VfxPart.Emission, emitter3));
		}
		case "module":
		{
			int num3 = rest.LastIndexOf('/');
			if (num3 < 0)
			{
				throw new ArgumentException("module:<emitter>/<index or kind>, e.g. module:0/lifetime.");
			}
			int num4 = Emitter(rest.Substring(0, num3));
			string m = rest.Substring(num3 + 1);
			List<VfxModule> modules = a.Emitters[num4].Modules;
			int num5 = ((int.TryParse(m, out var result2) && result2 >= 0 && result2 < modules.Count) ? result2 : modules.FindIndex((VfxModule x) => x.Def.Key.Equals(m, StringComparison.OrdinalIgnoreCase) || x.Kind.ToString().Equals(m, StringComparison.OrdinalIgnoreCase)));
			if (num5 < 0)
			{
				throw new KeyNotFoundException($"Emitter {a.Emitters[num4].Name} has no module {m}: " + string.Join(", ", modules.Select((VfxModule x, int n) => $"{n} {x.Def.Key}")));
			}
			return new VfxTarget("module", $"module:{num4}/{num5}", num4, num5, new VfxSelection(VfxPart.Module, num4, num5));
		}
		case "light":
		{
			int num6 = (int.TryParse(rest, out var result3) ? result3 : a.Lights.FindIndex((VfxLight l) => l.Name.Equals(rest, StringComparison.OrdinalIgnoreCase)));
			if (num6 < 0 || num6 >= a.Lights.Count)
			{
				throw new KeyNotFoundException("No light " + rest);
			}
			return new VfxTarget("light", "light:" + num6, -1, num6, new VfxSelection(VfxPart.Light, -1, num6));
		}
		case "sound":
		{
			int num2 = (int.TryParse(rest, out var result) ? result : a.Sounds.FindIndex((VfxSound x) => x.Event.Equals(rest, StringComparison.OrdinalIgnoreCase)));
			if (num2 < 0 || num2 >= a.Sounds.Count)
			{
				throw new KeyNotFoundException("No sound " + rest);
			}
			return new VfxTarget("sound", "sound:" + num2, -1, num2, new VfxSelection(VfxPart.Sound, -1, num2));
		}
		default:
			throw new ArgumentException("target: effect, emitter:<i|name>, emission:<emitter>, module:<emitter>/<i|kind>, renderer:<emitter>, light:<i|name>, sound:<i>.");
		}
		int Emitter(string name)
		{
			if (int.TryParse(name, out var result4) && result4 >= 0 && result4 < a.Emitters.Count)
			{
				return result4;
			}
			int num7 = a.Emitters.FindIndex((VfxEmitter e) => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
			if (num7 < 0)
			{
				throw new KeyNotFoundException("No emitter " + name + ": " + string.Join(", ", a.Emitters.Select((VfxEmitter e, int k) => $"{k} {e.Name}")));
			}
			return num7;
		}
	}

	private static object? Part(VfxAsset a, VfxTarget t)
	{
		switch (t.Kind)
		{
		case "emitter":
		case "burst":
			return JsonNode.Parse(JsonSerializer.Serialize(a.Emitters[t.Emitter], VfxAsset.CompactJson));
		case "renderer":
			return JsonNode.Parse(JsonSerializer.Serialize(a.Emitters[t.Emitter].Renderer, VfxAsset.CompactJson));
		case "module":
			return JsonNode.Parse(JsonSerializer.Serialize(a.Emitters[t.Emitter].Modules[t.Index], VfxAsset.CompactJson));
		case "light":
			return JsonNode.Parse(JsonSerializer.Serialize(a.Lights[t.Index], VfxAsset.CompactJson));
		case "sound":
			return JsonNode.Parse(JsonSerializer.Serialize(a.Sounds[t.Index], VfxAsset.CompactJson));
		default:
			return new
			{
				name = a.Name,
				length = a.Length,
				loop = a.Loop,
				prewarm = a.Prewarm,
				emitters = a.Emitters.Count
			};
		}
	}

	private static void Apply(VfxDocument d, VfxTarget t, JsonObject set)
	{
		d.Edit((VfxAsset a) =>
		{
			switch (t.Kind)
			{
			case "effect":
			{
				JsonObject jsonObject4 = JsonNode.Parse(a.ToJson(indented: false)).AsObject();
				string[] array = new string[4] { "emitters", "lights", "sounds", "id" };
				foreach (string text in array)
				{
					if (set.ContainsKey(text))
					{
						throw new ArgumentException(text + ": edit them through their own targets (or api.vfx.put the whole effect).");
					}
				}
				Merge(jsonObject4, set);
				VfxAsset vfxAsset = VfxAsset.FromJson(jsonObject4.ToJsonString());
				a.Name = vfxAsset.Name;
				a.Length = vfxAsset.Length;
				a.Loop = vfxAsset.Loop;
				a.LoopStart = vfxAsset.LoopStart;
				a.LoopEnd = vfxAsset.LoopEnd;
				a.Prewarm = vfxAsset.Prewarm;
				a.AutoHideDistance = vfxAsset.AutoHideDistance;
				a.Notes = vfxAsset.Notes;
				a.Source = vfxAsset.Source;
				break;
			}
			case "emitter":
			{
				JsonObject jsonObject3 = JsonNode.Parse(JsonSerializer.Serialize(a.Emitters[t.Emitter], VfxAsset.CompactJson)).AsObject();
				JsonNode jsonNode2 = set["spawn_rate"];
				if (jsonNode2 != null)
				{
					set["spawn_rate"] = ValueNode(jsonNode2);
				}
				Merge(jsonObject3, set);
				VfxEmitter vfxEmitter = ParseNode<VfxEmitter>(jsonObject3);
				if (!vfxEmitter.Name.Equals(a.Emitters[t.Emitter].Name, StringComparison.Ordinal))
				{
					vfxEmitter.Name = a.UniqueEmitterName(vfxEmitter.Name, a.Emitters[t.Emitter]);
				}
				a.Emitters[t.Emitter] = vfxEmitter;
				break;
			}
			case "renderer":
			{
				JsonObject jsonObject9 = JsonNode.Parse(JsonSerializer.Serialize(a.Emitters[t.Emitter].Renderer, VfxAsset.CompactJson)).AsObject();
				Merge(jsonObject9, set);
				a.Emitters[t.Emitter].Renderer = ParseNode<VfxRenderer>(jsonObject9);
				break;
			}
			case "module":
			{
				VfxModule vfxModule = a.Emitters[t.Emitter].Modules[t.Index];
				VfxModuleDef def = vfxModule.Def;
				JsonObject jsonObject5 = JsonNode.Parse(JsonSerializer.Serialize(vfxModule, VfxAsset.CompactJson)).AsObject();
				JsonObject jsonObject6 = new JsonObject();
				string key;
				JsonNode value2;
				foreach (KeyValuePair<string, JsonNode> item in set.ToList())
				{
					item.Deconstruct(out key, out var value);
					string text2 = key;
					JsonNode jsonNode3 = value;
					VfxParam vfxParam = def.Param(text2);
					if ((object)vfxParam == null)
					{
						jsonObject6[text2] = jsonNode3?.DeepClone();
					}
					else
					{
						key = vfxParam.Type switch
						{
							VfxParamType.Value => "values", 
							VfxParamType.Toggle => "flags", 
							_ => "numbers", 
						};
						string text3 = key;
						JsonObject jsonObject7 = jsonObject5;
						key = text3;
						if (jsonObject7[key] == null)
						{
							value = (jsonObject7[key] = new JsonObject());
						}
						value = jsonObject5[text3];
						key = vfxParam.Key;
						VfxParamType type = vfxParam.Type;
						value2 = (value[key] = type switch
						{
							VfxParamType.Value => ValueNode(jsonNode3), 
							VfxParamType.Toggle => JsonValue.Create(jsonNode3.GetValueKind() == JsonValueKind.True || (jsonNode3.GetValueKind() == JsonValueKind.Number && jsonNode3.GetValue<double>() != 0.0)), 
							_ => (jsonNode3 is JsonArray jsonArray) ? jsonArray.DeepClone() : new JsonArray(jsonNode3.DeepClone()), 
						});
					}
				}
				foreach (string item2 in jsonObject6.Select((KeyValuePair<string, JsonNode> p) => p.Key).ToList())
				{
					bool flag;
					switch (item2)
					{
					case "enabled":
					case "values":
					case "numbers":
					case "flags":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (!flag)
					{
						throw new ArgumentException(def.Key + " has no parameter " + item2 + ": " + string.Join(", ", def.Params.Select((VfxParam p) => p.Key)));
					}
				}
				if (jsonObject6["values"] is JsonObject jsonObject8)
				{
					foreach (KeyValuePair<string, JsonNode> item3 in jsonObject8.ToList())
					{
						item3.Deconstruct(out key, out value2);
						string propertyName2 = key;
						JsonNode value3 = value2;
						jsonObject8[propertyName2] = ValueNode(value3);
					}
				}
				Merge(jsonObject5, jsonObject6);
				jsonObject5["kind"] = JsonValue.Create(JsonNamingPolicy.SnakeCaseLower.ConvertName(vfxModule.Kind.ToString()));
				a.Emitters[t.Emitter].Modules[t.Index] = ParseNode<VfxModule>(jsonObject5);
				break;
			}
			case "light":
			{
				JsonObject jsonObject2 = JsonNode.Parse(JsonSerializer.Serialize(a.Lights[t.Index], VfxAsset.CompactJson)).AsObject();
				string[] array = new string[2] { "radius", "intensity" };
				foreach (string propertyName in array)
				{
					JsonNode jsonNode = set[propertyName];
					if (jsonNode != null)
					{
						set[propertyName] = ValueNode(jsonNode);
					}
				}
				Merge(jsonObject2, set);
				a.Lights[t.Index] = ParseNode<VfxLight>(jsonObject2);
				break;
			}
			case "sound":
			{
				JsonObject jsonObject = JsonNode.Parse(JsonSerializer.Serialize(a.Sounds[t.Index], VfxAsset.CompactJson)).AsObject();
				Merge(jsonObject, set);
				a.Sounds[t.Index] = ParseNode<VfxSound>(jsonObject);
				break;
			}
			default:
				throw new ArgumentException("This target is not edited with set.");
			}
		}, structure: true);
	}

	private static T ParseNode<T>(JsonNode node)
	{
		T val = JsonSerializer.Deserialize<T>(node.ToJsonString(), VfxAsset.Json);
		if (val == null)
		{
			throw new JsonException("Empty " + typeof(T).Name);
		}
		return val;
	}

	private static VfxAsset ParseAsset(JsonElement e)
	{
		return VfxAsset.FromJson((e.ValueKind == JsonValueKind.String) ? e.GetString() : e.GetRawText());
	}

	private static void Merge(JsonObject target, JsonObject patch)
	{
		foreach (var (propertyName, jsonNode2) in patch.ToList())
		{
			if (jsonNode2 is JsonObject jsonObject && target[propertyName] is JsonObject target2 && !LooksLikeValue(jsonObject))
			{
				Merge(target2, jsonObject);
			}
			else
			{
				target[propertyName] = jsonNode2?.DeepClone();
			}
		}
	}

	private static bool LooksLikeValue(JsonObject o)
	{
		if (!o.ContainsKey("mode") && !o.ContainsKey("random") && !o.ContainsKey("ramp"))
		{
			return o.ContainsKey("curve");
		}
		return true;
	}

	private static JsonNode ValueNode(JsonNode value)
	{
		bool flag = value is JsonValue;
		if (!(value is JsonValue) && !(value is JsonArray))
		{
			if (value is JsonObject jsonObject)
			{
				if (jsonObject["random"] is JsonArray { Count: 2 } jsonArray)
				{
					return new JsonObject
					{
						["mode"] = "random",
						["a"] = Arr(Four(jsonArray[0])),
						["b"] = Arr(Four(jsonArray[1])),
						["uniform"] = jsonObject["uniform"]?.GetValue<bool>() ?? (jsonArray[0] is JsonValue),
						["per_channel"] = jsonObject["per_channel"]?.GetValue<bool>() ?? true
					};
				}
				JsonObject jsonObject2 = jsonObject;
				if (jsonObject2["ramp"] is JsonArray { Count: 2 } jsonArray2)
				{
					return new JsonObject
					{
						["mode"] = "start_end",
						["a"] = Arr(Four(jsonArray2[0])),
						["b"] = Arr(Four(jsonArray2[1])),
						["uniform"] = jsonObject2["uniform"]?.GetValue<bool>() ?? (jsonArray2[0] is JsonValue)
					};
				}
				JsonObject jsonObject3 = jsonObject;
				if (jsonObject3["curve"] is JsonArray jsonArray3)
				{
					JsonArray jsonArray4 = new JsonArray();
					bool flag2 = true;
					foreach (JsonNode item in jsonArray3)
					{
						if (!(item is JsonArray { Count: >=2 } jsonArray5))
						{
							throw new ArgumentException("curve keys are [time, value] pairs (time 0..1).");
						}
						JsonNode jsonNode = ((jsonArray5.Count == 2) ? jsonArray5[1] : new JsonArray((from x in jsonArray5.Skip(1)
							select x.DeepClone()).ToArray()));
						flag2 &= jsonNode is JsonValue;
						jsonArray4.Add(new JsonObject
						{
							["time"] = jsonArray5[0].GetValue<float>(),
							["value"] = Arr(Four(jsonNode))
						});
					}
					return new JsonObject
					{
						["mode"] = "curve",
						["keys"] = jsonArray4,
						["uniform"] = jsonObject3["uniform"]?.GetValue<bool>() ?? flag2
					};
				}
				JsonObject jsonObject4 = jsonObject;
				if (jsonObject4.ContainsKey("mode"))
				{
					JsonObject jsonObject5 = jsonObject4.DeepClone().AsObject();
					bool flag3;
					switch (jsonObject5["mode"]?.GetValue<string>())
					{
					case "ramp":
					case "startend":
					case "start-end":
						flag3 = true;
						break;
					default:
						flag3 = false;
						break;
					}
					if (flag3)
					{
						jsonObject5["mode"] = "start_end";
					}
					string[] array = new string[2] { "a", "b" };
					foreach (string propertyName in array)
					{
						JsonNode jsonNode2 = jsonObject5[propertyName];
						if (jsonNode2 != null && !(jsonNode2 is JsonArray))
						{
							jsonObject5[propertyName] = Arr(Four(jsonNode2));
						}
						else if (jsonObject5[propertyName] is JsonArray n)
						{
							jsonObject5[propertyName] = Arr(Four(n));
						}
					}
					return jsonObject5;
				}
			}
			throw new ArgumentException("A value: a number, [x,y,z], {\"random\":[a,b]}, {\"ramp\":[a,b]}, {\"curve\":[[t,v],...]} or {\"mode\",\"a\",\"b\"}.");
		}
		float[] v = Four(value);
		return new JsonObject
		{
			["mode"] = "constant",
			["a"] = Arr(v),
			["b"] = Arr(v),
			["uniform"] = flag
		};
		static JsonArray Arr(float[] source)
		{
			return new JsonArray(((IEnumerable<float>)source).Select((Func<float, JsonNode>)((float x) => JsonValue.Create(x))).ToArray());
		}
		static float[] Four(JsonNode jsonNode3)
		{
			JsonArray a = jsonNode3 as JsonArray;
			if (a == null)
			{
				return Enumerable.Repeat(jsonNode3.GetValue<float>(), 4).ToArray();
			}
			return (from i in Enumerable.Range(0, 4)
				select (a.Count != 0) ? a[Math.Min(i, a.Count - 1)].GetValue<float>() : 0f).ToArray();
		}
	}
}
