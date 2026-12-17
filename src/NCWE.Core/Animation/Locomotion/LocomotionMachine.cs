// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Core.Animation.Locomotion;

public sealed class LocomotionMachine
{
	private sealed class Cursor
	{
		public string State = "";

		public double Phase;

		public Cursor Copy()
		{
			return new Cursor
			{
				State = State,
				Phase = Phase
			};
		}
	}

	private sealed record Weighted(string Clip, double Weight, double Speed);

	private sealed record Layer(Cursor Cursor, Weighted[] Weights, double Weight);

	private readonly LocomotionGraph _graph;

	private readonly Dictionary<string, LocomotionState> _states;

	private readonly Dictionary<string, LocomotionClip> _clips;

	private readonly LocomotionTransition[] _transitions;

	private readonly Dictionary<string, double> _parameters;

	private Cursor _current;

	private Cursor? _previous;

	private List<Layer> _outgoing = new List<Layer>();

	private LocomotionTransition? _transition;

	private double _fade;

	private string? _lastTransition;

	public LocomotionMachine(LocomotionGraph graph)
	{
		graph.RequireValid();
		_graph = graph;
		_states = graph.States.ToDictionary((LocomotionState s) => s.Id, StringComparer.Ordinal);
		_clips = graph.Clips.ToDictionary((LocomotionClip c) => c.Id, StringComparer.Ordinal);
		_parameters = graph.Parameters.ToDictionary((LocomotionParameter p) => p.Name, (LocomotionParameter p) => p.Default, StringComparer.Ordinal);
		_transitions = (from x in graph.Transitions.Select((LocomotionTransition t, int i) => (t: t, i: i))
			orderby x.t.Priority descending, x.i
			select x.t).ToArray();
		_current = new Cursor
		{
			State = graph.Entry
		};
	}

	public static double Ease(double t)
	{
		t = Math.Clamp(t, 0.0, 1.0);
		return t * t * (3.0 - 2.0 * t);
	}

	private static double EaseIntegral(double time, double duration)
	{
		if (time >= duration)
		{
			return time - duration * 0.5;
		}
		double num = Math.Max(0.0, time / duration);
		return duration * (num * num * num - 0.5 * num * num * num * num);
	}

	public void Set(string name, double value)
	{
		LocomotionParameter locomotionParameter = _graph.Parameters.FirstOrDefault((LocomotionParameter p) => p.Name == name) ?? throw new ArgumentException("Unknown parameter: " + name);
		bool flag = !double.IsFinite(value);
		if (!flag)
		{
			bool flag2 = locomotionParameter.Type != "float";
			if (flag2)
			{
				bool flag3 = ((value == 0.0 || value == 1.0) ? true : false);
				flag2 = !flag3;
			}
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentException("Invalid " + locomotionParameter.Type + " parameter: " + name);
		}
		_parameters[name] = value;
	}

	private Weighted[] Weights(LocomotionState state)
	{
		LocomotionMotion motion = state.Motion;
		if (motion.Type == "native")
		{
			return Array.Empty<Weighted>();
		}
		if (motion.Type == "clip")
		{
			return new Weighted[1]
			{
				new Weighted(motion.Clip, 1.0, 1.0)
			};
		}
		double x = _parameters[motion.Parameter];
		if (motion.Type == "blend1d")
		{
			MotionPoint[] array = motion.Points.OrderBy((MotionPoint p) => p.X).ToArray();
			if (x <= array[0].X)
			{
				return new Weighted[1]
				{
					new Weighted(array[0].Clip, 1.0, array[0].Speed)
				};
			}
			if (x >= array[^1].X)
			{
				return new Weighted[1]
				{
					new Weighted(array[^1].Clip, 1.0, array[^1].Speed)
				};
			}
			int num = Array.FindIndex(array, (MotionPoint p) => p.X >= x);
			MotionPoint motionPoint = array[num - 1];
			MotionPoint motionPoint2 = array[num];
			double num2 = Math.Max(1.0, Math.Max(Math.Abs(x), Math.Max(Math.Abs(motionPoint.X), Math.Abs(motionPoint2.X))));
			double num3 = (x / num2 - motionPoint.X / num2) / (motionPoint2.X / num2 - motionPoint.X / num2);
			return new Weighted[2]
			{
				new Weighted(motionPoint.Clip, 1.0 - num3, motionPoint.Speed),
				new Weighted(motionPoint2.Clip, num3, motionPoint2.Speed)
			}.Where((Weighted p) => p.Weight > 1E-09).ToArray();
		}
		double y = _parameters[motion.ParameterY];
		(MotionPoint, double, int)[] array2 = (from t in motion.Points.Select((MotionPoint p, int i) => (p: p, d: Math.Sqrt((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y)), i: i))
			orderby t.d, t.i
			select t).Take(4).ToArray();
		if (array2[0].Item2 < 1E-06)
		{
			return new Weighted[1]
			{
				new Weighted(array2[0].Item1.Clip, 1.0, array2[0].Item1.Speed)
			};
		}
		if (!double.IsFinite(array2[0].Item2))
		{
			double scale = Math.Max(1.0, Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), motion.Points.Max((MotionPoint p) => Math.Max(Math.Abs(p.X), Math.Abs(p.Y))))));
			array2 = (from t in motion.Points.Select((MotionPoint p, int i) => (p: p, d: Math.Sqrt(Math.Pow(p.X / scale - x / scale, 2.0) + Math.Pow(p.Y / scale - y / scale, 2.0)), i: i))
				orderby t.d, t.i
				select t).Take(4).ToArray();
		}
		double nearest = array2[0].Item2;
		double total = array2.Sum(((MotionPoint p, double d, int i) t) => Math.Pow(nearest / t.d, 2.0));
		return array2.Select(((MotionPoint p, double d, int i) t) => new Weighted(t.p.Clip, Math.Pow(nearest / t.d, 2.0) / total, t.p.Speed)).ToArray();
	}

	private double Rate(Cursor cursor, Weighted[] weights)
	{
		LocomotionState state = _states[cursor.State];
		double num = weights.Sum((Weighted p) =>
		{
			LocomotionClip locomotionClip = _clips[p.Clip];
			return p.Weight * locomotionClip.Duration / (double)((!state.Loop) ? 1 : locomotionClip.Cycles) / p.Speed;
		});
		if (!(num > 0.0))
		{
			return state.Speed;
		}
		return state.Speed / num;
	}

	private void Advance(Cursor cursor, double amount)
	{
		cursor.Phase += amount;
		if (!_states[cursor.State].Loop)
		{
			cursor.Phase = Math.Min(1.0, cursor.Phase);
		}
	}

	private IEnumerable<LocomotionSample> Sample(Cursor? cursor, double weight, Weighted[]? weights = null)
	{
		if (cursor != null && !(weight <= 0.0))
		{
			LocomotionState state = _states[cursor.State];
			Weighted[] array = weights ?? Weights(state);
			foreach (Weighted weighted in array)
			{
				LocomotionClip locomotionClip = _clips[weighted.Clip];
				double num = (state.Loop ? ((cursor.Phase + locomotionClip.PhaseOffset) / (double)locomotionClip.Cycles % 1.0) : Math.Min(1.0, cursor.Phase));
				yield return new LocomotionSample(weighted.Clip, num * locomotionClip.Duration, weight * weighted.Weight, state.Id);
			}
		}
	}

	private List<Layer> VisibleLayers()
	{
		double mix = (((object)_transition != null) ? Ease(_fade / _transition.Duration) : 1.0);
		List<Layer> list = (((object)_transition != null) ? (from l in _outgoing
			select l with
			{
				Cursor = l.Cursor.Copy(),
				Weight = l.Weight * (1.0 - mix)
			} into l
			where l.Weight > 1E-09
			select l).ToList() : new List<Layer>());
		Weighted[] array = Weights(_states[_current.State]);
		if (mix > 1E-09 && array.Length != 0)
		{
			list.Add(new Layer(_current.Copy(), array, mix));
		}
		return list;
	}

	public LocomotionSnapshot Step(double dt, IReadOnlyDictionary<string, double>? inputs = null, bool suspended = false)
	{
		bool flag = !double.IsFinite(dt);
		if (!flag)
		{
			bool flag2 = ((dt < 0.0 || dt > 1.0) ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			throw new ArgumentException("A step lasts 0 to 1 second.");
		}
		if (inputs != null)
		{
			foreach (var (name, value) in inputs)
			{
				Set(name, value);
			}
		}
		if (suspended)
		{
			_current = new Cursor
			{
				State = _graph.Entry
			};
			_previous = null;
			_outgoing = new List<Layer>();
			_transition = null;
			_fade = 0.0;
			return Snapshot(suspended: true);
		}
		double num2 = Rate(_current, Weights(_states[_current.State]));
		double num3 = num2;
		LocomotionTransition transition = _transition;
		bool flag3 = (object)transition != null && transition.SyncPhase && _states[_current.State].Loop && _outgoing.Count > 0 && _outgoing.All((Layer l) => _states[l.Cursor.State].Loop);
		if (flag3)
		{
			double num4 = _outgoing.Sum((Layer l) => l.Weight);
			double num5 = _outgoing.Sum((Layer l) => l.Weight * Rate(l.Cursor, l.Weights));
			double duration = _transition.Duration;
			double num6 = ((dt > 0.0) ? ((EaseIntegral(_fade + dt, duration) - EaseIntegral(_fade, duration)) / dt) : Ease(_fade / duration));
			if (num4 > 0.0)
			{
				num3 = (1.0 - num6) * num5 / num4 + num6 * num2;
			}
		}
		Advance(_current, dt * num3);
		foreach (Layer item in _outgoing)
		{
			Advance(item.Cursor, dt * (flag3 ? num3 : Rate(item.Cursor, item.Weights)));
		}
		if ((object)_transition != null)
		{
			_fade += dt;
			if (_fade >= _transition.Duration)
			{
				_previous = null;
				_outgoing = new List<Layer>();
				_transition = null;
			}
		}
		LocomotionTransition locomotionTransition = _transitions.FirstOrDefault((LocomotionTransition t) => (t.From == "*" || t.From == _current.State) && t.To != _current.State && ((object)_transition == null || t.Interrupt) && (!t.ExitTime.HasValue || _current.Phase >= t.ExitTime) && t.Conditions.All((LocomotionCondition locomotionCondition) => Compare(_parameters[locomotionCondition.Parameter], locomotionCondition.Operator, locomotionCondition.Value)));
		if ((object)locomotionTransition != null)
		{
			List<Layer> list = ((locomotionTransition.Duration > 0.0) ? VisibleLayers() : new List<Layer>());
			LocomotionMotion motion = _states[locomotionTransition.To].Motion;
			int num7 = ((!(motion.Type == "native")) ? ((motion.Type == "clip") ? 1 : ((motion.Type == "blend1d") ? 2 : Math.Min(4, motion.Points.Length))) : 0);
			if (locomotionTransition.Duration == 0.0 || list.Sum((Layer l) => l.Weights.Length) + num7 <= 8)
			{
				_outgoing = list;
				_previous = _current.Copy();
				_current = new Cursor
				{
					State = locomotionTransition.To,
					Phase = (locomotionTransition.SyncPhase ? (_current.Phase % 1.0) : 0.0)
				};
				_transition = ((locomotionTransition.Duration > 0.0) ? locomotionTransition : null);
				_fade = 0.0;
				_lastTransition = locomotionTransition.Id;
				if ((object)_transition == null)
				{
					_previous = null;
					_outgoing = new List<Layer>();
				}
				LocomotionCondition[] conditions = locomotionTransition.Conditions;
				foreach (LocomotionCondition c in conditions)
				{
					if (_graph.Parameters.FirstOrDefault((LocomotionParameter p) => p.Name == c.Parameter)?.Type == "trigger")
					{
						_parameters[c.Parameter] = 0.0;
					}
				}
			}
		}
		return Snapshot();
	}

	private static bool Compare(double a, string op, double b)
	{
		return op switch
		{
			"gt" => a > b, 
			"gte" => a >= b, 
			"lt" => a < b, 
			"lte" => a <= b, 
			"eq" => a == b, 
			"ne" => a != b, 
			_ => false, 
		};
	}

	public LocomotionSnapshot Snapshot(bool suspended = false)
	{
		double mix = (((object)_transition != null) ? Ease(_fade / _transition.Duration) : 1.0);
		LocomotionSample[] array;
		if (!suspended)
		{
			IEnumerable<LocomotionSample> first;
			if ((object)_transition == null)
			{
				IEnumerable<LocomotionSample> enumerable = Array.Empty<LocomotionSample>();
				first = enumerable;
			}
			else
			{
				first = _outgoing.SelectMany((Layer l) => Sample(l.Cursor, l.Weight * (1.0 - mix), l.Weights));
			}
			array = (from s in first.Concat(Sample(_current, mix))
				where s.Weight > 1E-09
				select s).ToArray();
		}
		else
		{
			array = Array.Empty<LocomotionSample>();
		}
		LocomotionSample[] array2 = array;
		double num = array2.Sum((LocomotionSample s) => s.Weight);
		return new LocomotionSnapshot(_current.State, _current.Phase, _previous?.State, _transition?.Id, _lastTransition, mix, num, 1.0 - num, array2, new Dictionary<string, double>(_parameters), suspended);
	}
}
