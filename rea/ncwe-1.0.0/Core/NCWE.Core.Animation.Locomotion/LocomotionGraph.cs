using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;

namespace NCWE.Core.Animation.Locomotion;

public sealed record LocomotionGraph
{
	public string Schema { get; init; } = "open77.locomotion/1";

	public string Id { get; init; } = "custom_walk";

	public string Name { get; init; } = "Custom walk style";

	public string Entry { get; init; } = "idle";

	public LocomotionParameter[] Parameters { get; init; } = Array.Empty<LocomotionParameter>();

	public LocomotionClip[] Clips { get; init; } = Array.Empty<LocomotionClip>();

	public LocomotionState[] States { get; init; } = Array.Empty<LocomotionState>();

	public LocomotionTransition[] Transitions { get; init; } = Array.Empty<LocomotionTransition>();

	public const string SchemaId = "open77.locomotion/1";

	public static readonly string[] RuntimeParameters = new string[7] { "speed", "directionX", "directionY", "grounded", "crouched", "sprinting", "mounted" };

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.Never
	};

	public string ToJson()
	{
		return JsonSerializer.Serialize(this, Json);
	}

	public static LocomotionGraph FromJson(string json)
	{
		return JsonSerializer.Deserialize<LocomotionGraph>(json, Json) ?? throw new InvalidDataException("Empty locomotion graph.");
	}

	[GeneratedRegex("^[A-Za-z_][A-Za-z0-9_-]{0,63}$", RegexOptions.CultureInvariant)]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex Identifier()
	{
		return _003CRegexGenerator_g_003EF50AF54F6F6F30281979F91EE458C56712E65A4C056269483360531E051C9DB8D__Identifier_2.Instance;
	}

	public static bool IsIdentifier(string? id)
	{
		if (id != null)
		{
			return Identifier().IsMatch(id);
		}
		return false;
	}

	public static LocomotionGraph Starter(string id = "custom_walk", string name = "Custom walk style")
	{
		return new LocomotionGraph
		{
			Id = id,
			Name = name,
			Entry = "idle",
			Parameters = new LocomotionParameter[7]
			{
				new LocomotionParameter("speed"),
				new LocomotionParameter("directionX"),
				new LocomotionParameter("directionY", "float", 1.0),
				new LocomotionParameter("grounded", "bool", 1.0),
				new LocomotionParameter("crouched", "bool"),
				new LocomotionParameter("sprinting", "bool"),
				new LocomotionParameter("mounted", "bool")
			},
			States = new LocomotionState[4]
			{
				State("idle", "Idle", 40.0, 100.0),
				State("move", "Walk / Run", 300.0, 100.0),
				State("crouch", "Crouch", 300.0, 200.0),
				State("native", "Native fallback", 560.0, 20.0)
			},
			Transitions = new LocomotionTransition[8]
			{
				new LocomotionTransition
				{
					Id = "air",
					From = "*",
					To = "native",
					Conditions = new LocomotionCondition[1] { C("grounded", "eq", 0.0) },
					Duration = 0.0,
					Interrupt = true,
					Priority = 100
				},
				new LocomotionTransition
				{
					Id = "vehicle",
					From = "*",
					To = "native",
					Conditions = new LocomotionCondition[1] { C("mounted", "eq", 1.0) },
					Duration = 0.0,
					Interrupt = true,
					Priority = 100
				},
				new LocomotionTransition
				{
					Id = "resume",
					From = "native",
					To = "idle",
					Conditions = new LocomotionCondition[2]
					{
						C("grounded", "eq", 1.0),
						C("mounted", "eq", 0.0)
					}
				},
				new LocomotionTransition
				{
					Id = "start",
					From = "idle",
					To = "move",
					Conditions = new LocomotionCondition[2]
					{
						C("speed", "gt", 0.15),
						C("crouched", "eq", 0.0)
					}
				},
				new LocomotionTransition
				{
					Id = "stop",
					From = "move",
					To = "idle",
					Conditions = new LocomotionCondition[1] { C("speed", "lt", 0.08) }
				},
				new LocomotionTransition
				{
					Id = "crouch_idle",
					From = "idle",
					To = "crouch",
					Conditions = new LocomotionCondition[1] { C("crouched", "eq", 1.0) }
				},
				new LocomotionTransition
				{
					Id = "crouch_move",
					From = "move",
					To = "crouch",
					Conditions = new LocomotionCondition[1] { C("crouched", "eq", 1.0) },
					SyncPhase = true
				},
				new LocomotionTransition
				{
					Id = "stand",
					From = "crouch",
					To = "idle",
					Conditions = new LocomotionCondition[1] { C("crouched", "eq", 0.0) }
				}
			}
		};
		static LocomotionCondition C(string p, string op, double v)
		{
			return new LocomotionCondition(p, op, v);
		}
		static LocomotionState State(string id2, string name2, double x, double y)
		{
			return new LocomotionState
			{
				Id = id2,
				Name = name2,
				X = x,
				Y = y
			};
		}
	}

	public static LocomotionGraph ClipsOnly(string id, string name, IEnumerable<LocomotionClip> clips)
	{
		return new LocomotionGraph
		{
			Id = id,
			Name = name,
			Entry = "native",
			Parameters = new LocomotionParameter[1]
			{
				new LocomotionParameter("speed")
			},
			Clips = clips.ToArray(),
			States = new LocomotionState[1]
			{
				new LocomotionState
				{
					Id = "native",
					Name = "Native",
					X = 80.0,
					Y = 80.0
				}
			},
			Transitions = Array.Empty<LocomotionTransition>()
		};
	}

	public string[] Validate()
	{
		List<string> errors = new List<string>();
		if (Schema != "open77.locomotion/1")
		{
			errors.Add("Unsupported locomotion schema.");
		}
		if (!IsIdentifier(Id))
		{
			errors.Add("A style's id must start with a letter or an underscore and hold at most 64 letters, digits, underscores or hyphens.");
		}
		if (string.IsNullOrWhiteSpace(Name) || Name.Length > 120)
		{
			errors.Add("A style's name must have 1 to 120 characters.");
		}
		if (Parameters == null || Clips == null || States == null || Transitions == null)
		{
			List<string> list = errors;
			int num = 0;
			string[] array = new string[1 + list.Count];
			Span<string> span = CollectionsMarshal.AsSpan(list);
			span.CopyTo(new Span<string>(array).Slice(num, span.Length));
			num += span.Length;
			array[num] = "The graph's lists cannot be empty values.";
			return array;
		}
		bool flag = Parameters.Length > 64 || Clips.Length > 128;
		if (!flag)
		{
			int num = States.Length;
			bool flag2 = ((num < 1 || num > 128) ? true : false);
			flag = flag2;
		}
		if (flag || Transitions.Length > 512)
		{
			errors.Add("The graph is over Open77's limits (64 parameters, 128 clips and states, 512 transitions).");
		}
		if (Parameters.Any((LocomotionParameter p) => (object)p == null) || Clips.Any((LocomotionClip c) => (object)c == null) || States.Any((LocomotionState s) => (object)s == null) || Transitions.Any((LocomotionTransition t) => (object)t == null))
		{
			List<string> list = errors;
			int num = 0;
			string[] array = new string[1 + list.Count];
			Span<string> span = CollectionsMarshal.AsSpan(list);
			span.CopyTo(new Span<string>(array).Slice(num, span.Length));
			num += span.Length;
			array[num] = "The graph holds an empty entry.";
			return array;
		}
		HashSet<string> hashSet = Ids(Parameters.Select((LocomotionParameter p) => p.Name), "parameter");
		HashSet<string> hashSet2 = Ids(Clips.Select((LocomotionClip c) => c.Id), "clip");
		HashSet<string> hashSet3 = Ids(States.Select((LocomotionState s) => s.Id), "state");
		Ids(Transitions.Select((LocomotionTransition t) => t.Id), "transition");
		if (!hashSet3.Contains(Entry))
		{
			errors.Add("The entry state does not exist.");
		}
		LocomotionParameter[] parameters = Parameters;
		foreach (LocomotionParameter locomotionParameter in parameters)
		{
			switch (locomotionParameter.Type)
			{
			case "float":
			case "bool":
			case "trigger":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			bool flag2 = !flag || !Finite(locomotionParameter.Default);
			if (!flag2)
			{
				bool flag3 = locomotionParameter.Type != "float";
				if (flag3)
				{
					double num2 = locomotionParameter.Default;
					bool flag4 = ((num2 == 0.0 || num2 == 1.0) ? true : false);
					flag3 = !flag4;
				}
				flag2 = flag3;
			}
			if (flag2)
			{
				errors.Add("Invalid parameter: " + locomotionParameter.Name);
			}
		}
		LocomotionClip[] clips = Clips;
		foreach (LocomotionClip locomotionClip in clips)
		{
			bool flag2 = !Finite(locomotionClip.Duration) || locomotionClip.Duration <= 0.0 || locomotionClip.Duration > 3600.0 || string.IsNullOrWhiteSpace(locomotionClip.Name);
			if (!flag2)
			{
				int cycles = locomotionClip.Cycles;
				bool flag3 = ((cycles < 1 || cycles > 64) ? true : false);
				flag2 = flag3;
			}
			flag = flag2 || !Finite(locomotionClip.PhaseOffset);
			if (!flag)
			{
				double num2 = locomotionClip.PhaseOffset;
				bool flag3 = ((num2 < 0.0 || num2 >= 1.0) ? true : false);
				flag = flag3;
			}
			if (flag)
			{
				errors.Add("Invalid clip: " + locomotionClip.Id);
			}
		}
		LocomotionState[] states = States;
		foreach (LocomotionState locomotionState in states)
		{
			flag = string.IsNullOrWhiteSpace(locomotionState.Name) || locomotionState.Name.Length > 120 || !Finite(locomotionState.X) || !Finite(locomotionState.Y) || !Finite(locomotionState.Speed);
			if (!flag)
			{
				double num2 = locomotionState.Speed;
				bool flag2 = ((num2 <= 0.0 || num2 > 10.0) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				errors.Add("Invalid state: " + locomotionState.Id);
			}
			LocomotionMotion motion = locomotionState.Motion;
			if ((object)motion == null)
			{
				errors.Add("The state " + locomotionState.Id + " has no motion.");
			}
			else
			{
				if (motion.Type == "native")
				{
					continue;
				}
				if (motion.Type == "clip")
				{
					if (!hashSet2.Contains(motion.Clip))
					{
						errors.Add("The state " + locomotionState.Id + " plays a missing clip: " + motion.Clip);
					}
					continue;
				}
				string type = motion.Type;
				if ((!(type == "blend1d") && !(type == "blend2d")) || 1 == 0)
				{
					errors.Add("Unknown motion: " + motion.Type);
					continue;
				}
				if (!hashSet.Contains(motion.Parameter) || (motion.Type == "blend2d" && !hashSet.Contains(motion.ParameterY)))
				{
					errors.Add("The state " + locomotionState.Id + " blends on a missing parameter.");
				}
				flag = motion.Points == null;
				if (!flag)
				{
					int cycles = motion.Points.Length;
					bool flag2 = ((cycles < 2 || cycles > 32) ? true : false);
					flag = flag2;
				}
				if (flag || motion.Points.Any((MotionPoint p) => (object)p == null))
				{
					errors.Add("The state " + locomotionState.Id + " needs 2 to 32 blend points.");
					continue;
				}
				HashSet<(double, double)> hashSet4 = new HashSet<(double, double)>();
				MotionPoint[] points = motion.Points;
				foreach (MotionPoint motionPoint in points)
				{
					flag = !hashSet2.Contains(motionPoint.Clip) || !Finite(motionPoint.X) || !Finite(motionPoint.Y) || !Finite(motionPoint.Speed);
					if (!flag)
					{
						double num2 = motionPoint.Speed;
						bool flag2 = ((num2 <= 0.0 || num2 > 10.0) ? true : false);
						flag = flag2;
					}
					if (flag)
					{
						errors.Add("Invalid blend point in " + locomotionState.Id + ".");
					}
					if (!hashSet4.Add((motionPoint.X, (motion.Type == "blend2d") ? motionPoint.Y : 0.0)))
					{
						errors.Add("Two blend points of " + locomotionState.Id + " are at the same place.");
					}
				}
			}
		}
		LocomotionTransition[] transitions = Transitions;
		double valueOrDefault = default;
		foreach (LocomotionTransition locomotionTransition in transitions)
		{
			if ((locomotionTransition.From != "*" && !hashSet3.Contains(locomotionTransition.From)) || !hashSet3.Contains(locomotionTransition.To) || locomotionTransition.From == locomotionTransition.To)
			{
				errors.Add("Invalid states for the transition " + locomotionTransition.Id + ".");
			}
			flag = !Finite(locomotionTransition.Duration);
			if (!flag)
			{
				double num2 = locomotionTransition.Duration;
				bool flag3 = ((num2 < 0.0 || num2 > 10.0) ? true : false);
				flag = flag3;
			}
			bool flag2 = flag;
			if (!flag2)
			{
				double? exitTime = locomotionTransition.ExitTime;
				int num3;
				if (exitTime.HasValue)
				{
					valueOrDefault = exitTime.GetValueOrDefault();
					num3 = 1;
				}
				else
				{
					num3 = 0;
				}
				bool flag3 = (byte)num3 != 0;
				if (flag3)
				{
					bool flag4 = !Finite(valueOrDefault);
					if (!flag4)
					{
						bool flag5 = ((valueOrDefault < 0.0 || valueOrDefault > 1.0) ? true : false);
						flag4 = flag5;
					}
					flag3 = flag4;
				}
				flag2 = flag3;
			}
			if (flag2)
			{
				errors.Add("Invalid timing for the transition " + locomotionTransition.Id + ".");
			}
			if (locomotionTransition.From == "*" && locomotionTransition.ExitTime.HasValue)
			{
				errors.Add("The any-state transition " + locomotionTransition.Id + " cannot have an exit time.");
			}
			if (locomotionTransition.Conditions == null || locomotionTransition.Conditions.Length > 16 || locomotionTransition.Conditions.Any((LocomotionCondition c) => (object)c == null))
			{
				errors.Add("Invalid conditions for the transition " + locomotionTransition.Id + ".");
				continue;
			}
			LocomotionCondition[] conditions = locomotionTransition.Conditions;
			foreach (LocomotionCondition locomotionCondition in conditions)
			{
				flag2 = !hashSet.Contains(locomotionCondition.Parameter);
				if (!flag2)
				{
					switch (locomotionCondition.Operator)
					{
					case "gt":
					case "gte":
					case "lt":
					case "lte":
					case "eq":
					case "ne":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					flag2 = !flag;
				}
				if (flag2 || !Finite(locomotionCondition.Value))
				{
					errors.Add("Invalid condition in " + locomotionTransition.Id + ".");
				}
			}
		}
		return errors.ToArray();
		static bool Finite(double n)
		{
			return double.IsFinite(n);
		}
		HashSet<string> Ids(IEnumerable<string> ids, string label)
		{
			HashSet<string> hashSet5 = new HashSet<string>(StringComparer.Ordinal);
			foreach (string id in ids)
			{
				if (!IsIdentifier(id) || !hashSet5.Add(id))
				{
					errors.Add("Invalid or duplicate " + label + " identifier: " + id);
				}
			}
			return hashSet5;
		}
	}

	public void RequireValid()
	{
		string[] array = Validate();
		if (array.Length != 0)
		{
			throw new InvalidDataException(string.Join("\n", array));
		}
	}
}
