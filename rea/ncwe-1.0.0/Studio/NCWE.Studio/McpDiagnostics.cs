using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Export;

namespace NCWE.Studio;

internal static class McpDiagnostics
{
	public enum Level
	{
		Ok,
		Warning,
		Error,
		Info
	}

	public sealed record Check(string Title, Level Level, string Detail);

	public sealed record Context(BridgeActivity Bridge, bool BridgeRunning, string Pipe, bool GameLoaded, string ProjectName, McpServerFiles Server, IReadOnlyList<McpClientState> Clients);

	public sealed record ServerProcess(int Id, DateTime? Started, string Parent, string Path);

	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct ProcessEntry
	{
		public uint Size;

		public uint Usage;

		public uint ProcessId;

		public nint DefaultHeapId;

		public uint ModuleId;

		public uint Threads;

		public uint ParentProcessId;

		public int PriorityBase;

		public uint Flags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
		public string ExeFile;
	}

	public static string LogPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NCWE", "mcp.log");

	public static async Task<List<Check>> RunAsync(Context c, CancellationToken cancellation)
	{
		List<Check> checks = new List<Check>();
		if (!c.BridgeRunning)
		{
			checks.Add(new Check(Loc.T("AI bridge"), Level.Error, Loc.T("Off: agents cannot reach this Studio. Start it on the Overview page.")));
		}
		else if (c.Bridge.State == BridgeActivity.BridgeState.Waiting)
		{
			checks.Add(new Check(Loc.T("AI bridge"), Level.Warning, Loc.F("Waiting: another NCWE Studio holds the pipe \"{0}\". Agents talk to that one; close it to use this one.", c.Pipe)));
		}
		else
		{
			var (flag, text) = await PingAsync(c.Pipe, cancellation);
			checks.Add(new Check(Loc.T("AI bridge"), (!flag) ? Level.Error : Level.Ok, flag ? Loc.F("Listening on pipe \"{0}\" and answering ({1}).", c.Pipe, text) : Loc.F("Pipe \"{0}\" does not answer: {1}", c.Pipe, text)));
		}
		checks.Add(c.GameLoaded ? new Check(Loc.T("Game"), Level.Ok, Loc.F("Loaded. Project: {0}.", c.ProjectName)) : new Check(Loc.T("Game"), Level.Warning, Loc.T("Not loaded yet: agents' commands wait until it is (choose the installation if Studio asks).")));
		McpServerFiles server = c.Server;
		if (!server.StableExists)
		{
			checks.Add(new Check(Loc.T("Server program"), Level.Error, Loc.F("Not found at {0}. {1}", server.Stable, (server.Bundled == null) ? Loc.T("This build has no NCWE.Mcp.exe either.") : Loc.T("Use “Install / update” on the Overview page."))));
		}
		else
		{
			checks.Add(new Check(Loc.T("Server program"), server.UpdateAvailable ? Level.Warning : Level.Ok, Loc.F("{0} ({1} MB, {2:yyyy-MM-dd HH:mm}){3}", server.Stable, server.StableBytes / 1048576, server.StableDate, server.UpdateAvailable ? Loc.T(". This Studio build carries a newer one: update it.") : ".")));
		}
		if (server.StableExists && c.BridgeRunning && c.Bridge.State == BridgeActivity.BridgeState.Listening)
		{
			List<Check> list = checks;
			list.AddRange(await SelfTestAsync(server.Stable, c.Pipe, cancellation));
		}
		else if (server.StableExists)
		{
			checks.Add(new Check(Loc.T("Round trip"), Level.Info, Loc.T("Skipped: the bridge is not listening.")));
		}
		string[] array = (from x in c.Clients
			where x.State == McpRegistration.Registered
			select x.Name).ToArray();
		McpClientState[] array2 = c.Clients.Where((McpClientState x) => x.State == McpRegistration.Outdated).ToArray();
		if (array2.Length != 0)
		{
			checks.Add(new Check(Loc.T("AI clients"), Level.Warning, string.Join(" ", array2.Select((McpClientState o) => Loc.F("{0} runs another program ({1}): register it again.", o.Name, o.RegisteredCommand)))));
		}
		if (array.Length != 0)
		{
			checks.Add(new Check(Loc.T("AI clients"), Level.Ok, Loc.F("Connected: {0}.", string.Join(", ", array))));
		}
		else if (array2.Length == 0)
		{
			checks.Add(new Check(Loc.T("AI clients"), Level.Warning, Loc.T("No AI client is connected yet: see “Connect an AI”.")));
		}
		int num = Process.GetProcessesByName("NCWE.Studio").Length;
		if (num > 1)
		{
			checks.Add(new Check(Loc.T("Other Studios"), Level.Warning, Loc.F("{0} NCWE Studio windows are running: agents talk to the one holding \"{1}\" (the first opened).", num, c.Pipe)));
		}
		List<string> list2 = ReadLog(400);
		int num2 = Enumerable.Count(list2, (string l) => l.Contains(" failed", StringComparison.Ordinal));
		checks.Add((list2.Count == 0) ? new Check(Loc.T("Server log"), Level.Info, Loc.T("Empty: no agent has used the server yet on this PC.")) : new Check(Loc.T("Server log"), (num2 > 0) ? Level.Warning : Level.Ok, (num2 > 0) ? Loc.F("{0} failure(s) in the last {1} lines (see below).", num2, list2.Count) : Loc.F("No failure in the last {0} lines.", list2.Count)));
		return checks;
	}

	private static async Task<(bool, string)> PingAsync(string pipe, CancellationToken cancellation)
	{
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			using NamedPipeClientStream client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
			await client.ConnectAsync(15000, cancellation);
			using StreamWriter writer = new StreamWriter(client, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), -1, leaveOpen: true)
			{
				AutoFlush = true
			};
			using StreamReader reader = new StreamReader(client, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), detectEncodingFromByteOrderMarks: true, -1, leaveOpen: true);
			await writer.WriteLineAsync("{\"op\":\"api.status\",\"client\":\"diagnostics\"}");
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
			limit.CancelAfter(8000);
			string text = await reader.ReadLineAsync(limit.Token);
			(bool, string) result;
			if (text != null)
			{
				JsonNode? jsonNode = JsonNode.Parse(text);
				if (jsonNode != null && jsonNode["ok"]?.GetValue<bool>() == true)
				{
					result = (true, Loc.F("{0} ms", watch.ElapsedMilliseconds));
					goto IL_028a;
				}
			}
			result = (false, text ?? Loc.T("no reply"));
			goto IL_028a;
			IL_028a:
			return result;
		}
		catch (TimeoutException)
		{
			return (false, Loc.T("no connection within 15 s (Studio busy with a long command, or frozen)"));
		}
		catch (Exception ex2) when ((ex2 is IOException || ex2 is OperationCanceledException) ? true : false)
		{
			return (false, ex2.Message);
		}
	}

	private static async Task<List<Check>> SelfTestAsync(string exe, string pipe, CancellationToken cancellation)
	{
		List<Check> checks = new List<Check>();
		string text = Path.Combine(Path.GetTempPath(), "ncwe-mcp-selftest.log");
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true
		};
		string[] array = new string[5] { "--attach-only", "--pipe", pipe, "--log", text };
		foreach (string item in array)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		Process process = null;
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			process = Process.Start(processStartInfo) ?? throw new InvalidOperationException("Could not start the server.");
			Task<string> errors = process.StandardError.ReadToEndAsync(cancellation);
			JsonObject init = await Ask(1, "initialize", new JsonObject
			{
				["protocolVersion"] = "2025-06-18",
				["capabilities"] = new JsonObject(),
				["clientInfo"] = new JsonObject
				{
					["name"] = "ncwe-diagnostics",
					["version"] = "1"
				}
			}, 15000);
			JsonNode jsonNode = init?["result"]?["serverInfo"];
			if (!(jsonNode is JsonObject info))
			{
				List<Check> list = checks;
				string title = Loc.T("Server starts");
				string text2 = await Tail(errors);
				list.Add(new Check(title, Level.Error, Loc.F("It did not answer the MCP handshake. {0}", text2)));
				return checks;
			}
			await process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
			int num = ((await Ask(2, "tools/list", new JsonObject(), 10000))?["result"]?["tools"] as JsonArray)?.Count ?? 0;
			checks.Add(new Check(Loc.T("Server starts"), (num <= 0) ? Level.Error : Level.Ok, Loc.F("{0} {1} answered in {2} ms with {3} tools (protocol {4}).", info["name"], info["version"], watch.ElapsedMilliseconds, num, init["result"]?["protocolVersion"])));
			watch.Restart();
			JsonObject jsonObject = await Ask(3, "tools/call", new JsonObject
			{
				["name"] = "studio_status",
				["arguments"] = new JsonObject()
			}, 30000);
			JsonNode jsonNode2 = jsonObject?["result"];
			JsonArray obj = jsonNode2?["content"] as JsonArray;
			string text3 = ((obj != null) ? (from x in obj.OfType<JsonObject>()
				select x["text"]?.ToString()).FirstOrDefault((string t) => t != null) : null) ?? "";
			bool flag = jsonNode2 == null || (jsonNode2["isError"]?.GetValue<bool>() ?? false);
			checks.Add(new Check(Loc.T("Round trip"), flag ? Level.Error : Level.Ok, flag ? Loc.F("studio_status failed: {0}", (text3.Length > 0) ? text3 : (jsonObject?["error"]?["message"]?.ToString() ?? Loc.T("no reply"))) : Loc.F("studio_status reached this Studio through the pipe in {0} ms.", watch.ElapsedMilliseconds)));
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidOperationException || ex is Win32Exception || ex is OperationCanceledException || ex is JsonException) ? true : false)
		{
			checks.Add(new Check(Loc.T("Server starts"), Level.Error, ex.Message));
		}
		finally
		{
			if (process != null)
			{
				try
				{
					process.StandardInput.Close();
				}
				catch (Exception)
				{
				}
				try
				{
					if (!process.WaitForExit(3000))
					{
						process.Kill(entireProcessTree: true);
					}
				}
				catch (Exception)
				{
				}
				process.Dispose();
			}
		}
		return checks;
		async Task<JsonObject?> Ask(int id, string method, JsonObject parameters, int timeoutMs)
		{
			await process.StandardInput.WriteLineAsync(new JsonObject
			{
				["jsonrpc"] = "2.0",
				["id"] = id,
				["method"] = method,
				["params"] = parameters
			}.ToJsonString());
			await process.StandardInput.FlushAsync(cancellation);
			using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
			limit.CancelAfter(timeoutMs);
			while (true)
			{
				string text4 = await process.StandardOutput.ReadLineAsync(limit.Token);
				if (text4 == null)
				{
					break;
				}
				if (JsonNode.Parse(text4) is JsonObject jsonObject2)
				{
					JsonNode? jsonNode3 = jsonObject2["id"];
					if (jsonNode3 != null && jsonNode3.GetValue<int>() == id)
					{
						return jsonObject2;
					}
				}
			}
			return null;
		}
		static async Task<string> Tail(Task<string> task)
		{
			try
			{
				string text4 = await task.WaitAsync(TimeSpan.FromSeconds(2L));
				string result;
				if (text4.Length <= 300)
				{
					result = text4;
				}
				else
				{
					result = "…" + text4.Substring(text4.Length - 300);
				}
				return result;
			}
			catch (Exception)
			{
				return "";
			}
		}
	}

	public static List<string> ReadLog(int lines)
	{
		try
		{
			if (!File.Exists(LogPath))
			{
				return new List<string>();
			}
			using FileStream fileStream = new FileStream(LogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			long num = Math.Max(0L, fileStream.Length - (long)lines * 220L);
			fileStream.Seek(num, SeekOrigin.Begin);
			List<string> list = (from l in new StreamReader(fileStream).ReadToEnd().Split('\n')
				select l.TrimEnd('\r') into l
				where l.Length > 0
				select l).ToList();
			if (num > 0 && list.Count > 0)
			{
				list.RemoveAt(0);
			}
			List<string> result;
			if (list.Count <= lines)
			{
				result = list;
			}
			else
			{
				int count = list.Count;
				int num2 = count - lines;
				result = list.Slice(num2, count - num2);
			}
			return result;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return new List<string>();
		}
	}

	public static List<ServerProcess> RunningServers()
	{
		Dictionary<int, (int, string)> dictionary = Snapshot();
		List<ServerProcess> list = new List<ServerProcess>();
		Process[] processesByName = Process.GetProcessesByName("NCWE.Mcp");
		foreach (Process process in processesByName)
		{
			using (process)
			{
				DateTime? started = null;
				string path = "";
				try
				{
					started = process.StartTime;
					path = process.MainModule?.FileName ?? "";
				}
				catch (Exception)
				{
				}
				string parent = ((dictionary.TryGetValue(process.Id, out var value) && dictionary.TryGetValue(value.Item1, out var value2)) ? Loc.F("{0} (pid {1})", value2.Item2, value.Item1) : Loc.T("unknown"));
				list.Add(new ServerProcess(process.Id, started, parent, path));
			}
		}
		return list;
	}

	public static void Stop(int id)
	{
		using Process process = Process.GetProcessById(id);
		if (!process.ProcessName.Equals("NCWE.Mcp", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Not an NCWE MCP server.");
		}
		process.Kill(entireProcessTree: true);
	}

	private static Dictionary<int, (int Parent, string Name)> Snapshot()
	{
		Dictionary<int, (int, string)> dictionary = new Dictionary<int, (int, string)>();
		nint num = CreateToolhelp32Snapshot(2u, 0u);
		if (num == -1)
		{
			return dictionary;
		}
		try
		{
			ProcessEntry entry = new ProcessEntry
			{
				Size = (uint)Marshal.SizeOf<ProcessEntry>()
			};
			bool flag = Process32FirstW(num, ref entry);
			while (flag)
			{
				dictionary[(int)entry.ProcessId] = ((int)entry.ParentProcessId, entry.ExeFile);
				flag = Process32NextW(num, ref entry);
			}
			return dictionary;
		}
		finally
		{
			CloseHandle(num);
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool Process32FirstW(nint snapshot, ref ProcessEntry entry);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool Process32NextW(nint snapshot, ref ProcessEntry entry);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint handle);
}
