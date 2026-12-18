using System;
using System.Collections.Generic;
using System.Linq;

namespace NCWE.Studio;

internal sealed class BridgeActivity
{
	public enum BridgeState
	{
		Stopped,
		Listening,
		Waiting
	}

	public sealed record Entry(DateTime Time, string Client, string Op, double Milliseconds, bool Ok, string? Error)
	{
		public bool IsPoll => IsPollOp(Op);
	}

	private const int Capacity = 500;

	private readonly object _gate = new object();

	private readonly LinkedList<Entry> _entries = new LinkedList<Entry>();

	private readonly Dictionary<string, DateTime> _clients = new Dictionary<string, DateTime>(StringComparer.Ordinal);

	public string Pipe { get; private set; } = "ncwe-studio";

	public BridgeState State { get; private set; }

	public int Requests { get; private set; }

	public int Errors { get; private set; }

	public DateTime Started { get; } = DateTime.Now;

	public int Version { get; private set; }

	public static bool IsPollOp(string op)
	{
		switch (op)
		{
		case "status":
		case "api.status":
		case "streaming-idle":
		case "api.wait":
		case "materials":
		case "home":
		case "outliner-ui":
			return true;
		default:
			return false;
		}
	}

	public void SetState(BridgeState state, string pipe)
	{
		lock (_gate)
		{
			if (State != state || !(Pipe == pipe))
			{
				State = state;
				Pipe = pipe;
				Version++;
			}
		}
	}

	public void Record(string client, string op, double milliseconds, bool ok, string? error)
	{
		lock (_gate)
		{
			_entries.AddFirst(new Entry(DateTime.Now, client, op, milliseconds, ok, error));
			if (_entries.Count > 500)
			{
				_entries.RemoveLast();
			}
			Requests++;
			if (!ok)
			{
				Errors++;
			}
			_clients[client] = DateTime.Now;
			Version++;
		}
	}

	public void Clear()
	{
		lock (_gate)
		{
			_entries.Clear();
			int requests = (Errors = 0);
			Requests = requests;
			_clients.Clear();
			Version++;
		}
	}

	public Entry[] Entries()
	{
		lock (_gate)
		{
			return _entries.ToArray();
		}
	}

	public (string Client, DateTime Seen)[] Clients()
	{
		lock (_gate)
		{
			return (from c in _clients
				select (Key: c.Key, Value: c.Value) into c
				orderby c.Value descending
				select c).ToArray();
		}
	}

	public Entry? Last(bool includePolls = false)
	{
		lock (_gate)
		{
			return _entries.FirstOrDefault((Entry e) => includePolls || !e.IsPoll);
		}
	}
}
