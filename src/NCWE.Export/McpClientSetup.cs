// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace NCWE.Export;

public static class McpClientSetup
{
	public const string ServerName = "ncwe";

	private static readonly JsonSerializerOptions Indented = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	private static readonly JsonDocumentOptions Lenient = new JsonDocumentOptions
	{
		CommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true
	};

	private static readonly Regex TomlHeader = new Regex("^\\s*\\[\\[?\\s*([^\\]]+?)\\s*\\]\\]?\\s*(#.*)?$", RegexOptions.Compiled);

	public static McpServerFiles Locate(string studioDirectory, string? overridePath = null)
	{
		object obj;
		if (overridePath != null)
		{
			if (File.Exists(overridePath))
			{
				obj = Path.GetFullPath(overridePath);
				goto IL_0035;
			}
		}
		obj = (File.Exists(Path.Combine(studioDirectory, "NCWE.Mcp.exe")) ? Path.Combine(studioDirectory, "NCWE.Mcp.exe") : null);
		goto IL_0035;
		IL_0035:
		string text = (string)obj;
		string text2 = null;
		for (DirectoryInfo directoryInfo = new DirectoryInfo(studioDirectory); directoryInfo != null; directoryInfo = directoryInfo.Parent)
		{
			if (directoryInfo.Name.Equals("artifacts", StringComparison.OrdinalIgnoreCase) && Directory.Exists(Path.Combine(directoryInfo.FullName, "studio-previews")))
			{
				text2 = Path.Combine(directoryInfo.FullName, "mcp", "NCWE.Mcp.exe");
				break;
			}
		}
		if (text2 == null)
		{
			text2 = text ?? Path.Combine(studioDirectory, "NCWE.Mcp.exe");
		}
		FileInfo fileInfo = new FileInfo(text2);
		bool updateAvailable = text != null && !string.Equals(text, text2, StringComparison.OrdinalIgnoreCase) && (!fileInfo.Exists || fileInfo.Length != new FileInfo(text).Length || fileInfo.LastWriteTimeUtc != File.GetLastWriteTimeUtc(text));
		return new McpServerFiles(text, text2, fileInfo.Exists, updateAvailable, fileInfo.Exists ? new DateTime?(fileInfo.LastWriteTime) : ((DateTime?)null), fileInfo.Exists ? fileInfo.Length : 0);
	}

	public static void Update(McpServerFiles files)
	{
		if (files.Bundled == null)
		{
			throw new FileNotFoundException("This Studio build has no NCWE.Mcp.exe next to it.");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(files.Stable));
		try
		{
			File.Copy(files.Bundled, files.Stable, overwrite: true);
		}
		catch (IOException innerException)
		{
			throw new IOException("The server program is in use by an AI client: stop the running servers (or close the clients) and update again.", innerException);
		}
	}

	public static IReadOnlyList<McpClientState> Inspect(McpEnvironment env, string server)
	{
		return (from k in Enum.GetValues<McpClientKind>()
			select Inspect(k, env, server)).ToArray();
	}

	public static McpClientState Inspect(McpClientKind kind, McpEnvironment env, string server)
	{
		string text = ConfigPath(kind, env);
		bool flag = true;
		bool flag2;
		string text2;
		switch (kind)
		{
		case McpClientKind.ClaudeCode:
		{
			string text3 = env.FindCommand("claude");
			flag2 = text3 != null || File.Exists(text);
			text2 = JsonCommand(text, "mcpServers");
			flag = text3 != null;
			break;
		}
		case McpClientKind.Codex:
			flag2 = Directory.Exists(Path.GetDirectoryName(text)) || env.FindCommand("codex") != null;
			text2 = TomlCommand(text);
			break;
		case McpClientKind.VsCode:
			flag2 = Directory.Exists(Path.GetDirectoryName(text));
			text2 = JsonCommand(text, "servers");
			break;
		default:
			flag2 = Directory.Exists(Path.GetDirectoryName(text));
			text2 = JsonCommand(text, "mcpServers");
			break;
		}
		McpRegistration state;
		if (text2 == null)
		{
			state = (flag2 ? McpRegistration.NotRegistered : McpRegistration.NotInstalled);
		}
		else
		{
			state = (SamePath(text2, server) ? McpRegistration.Registered : McpRegistration.Outdated);
		}
		return new McpClientState(kind, DisplayName(kind), state, text, text2, flag & flag2, Snippet(kind, server), RestartHint(kind));
	}

	public static string DisplayName(McpClientKind kind)
	{
		return kind switch
		{
			McpClientKind.ClaudeCode => "Claude Code", 
			McpClientKind.ClaudeDesktop => "Claude Desktop", 
			McpClientKind.Codex => "Codex", 
			McpClientKind.Cursor => "Cursor", 
			_ => "VS Code (Copilot)", 
		};
	}

	private static string RestartHint(McpClientKind kind)
	{
		return kind switch
		{
			McpClientKind.ClaudeCode => "Start a new Claude Code session (or /mcp) to load it.", 
			McpClientKind.Codex => "Start a new Codex session to load it.", 
			McpClientKind.ClaudeDesktop => "Quit Claude Desktop from the tray and open it again.", 
			McpClientKind.Cursor => "Reload Cursor (or toggle the server in Settings ▸ MCP).", 
			_ => "Reload VS Code, then start the server from the MCP list.", 
		};
	}

	public static string ConfigPath(McpClientKind kind, McpEnvironment env)
	{
		return kind switch
		{
			McpClientKind.ClaudeCode => Path.Combine(env.Home, ".claude.json"), 
			McpClientKind.ClaudeDesktop => Path.Combine(env.AppData, "Claude", "claude_desktop_config.json"), 
			McpClientKind.Codex => Path.Combine(env.Home, ".codex", "config.toml"), 
			McpClientKind.Cursor => Path.Combine(env.Home, ".cursor", "mcp.json"), 
			_ => Path.Combine(env.AppData, "Code", "User", "mcp.json"), 
		};
	}

	public static string Snippet(McpClientKind kind, string server)
	{
		return kind switch
		{
			McpClientKind.ClaudeCode => $"claude mcp add --scope user {"ncwe"} -- \"{server}\"", 
			McpClientKind.Codex => TomlBlock(server), 
			McpClientKind.VsCode => new JsonObject { ["servers"] = new JsonObject { ["ncwe"] = new JsonObject
			{
				["type"] = "stdio",
				["command"] = server
			} } }.ToJsonString(Indented), 
			_ => GenericJson(server), 
		};
	}

	public static string GenericJson(string server)
	{
		return new JsonObject { ["mcpServers"] = new JsonObject { ["ncwe"] = new JsonObject
		{
			["command"] = server,
			["args"] = new JsonArray()
		} } }.ToJsonString(Indented);
	}

	private static string TomlBlock(string server)
	{
		return $"[mcp_servers.{"ncwe"}]\ncommand = '{server}'\nstartup_timeout_sec = 60\ntool_timeout_sec = 1800\n";
	}

	private static bool SamePath(string a, string b)
	{
		try
		{
			return string.Equals(Path.GetFullPath(a.Trim('"')), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	public static string Register(McpClientKind kind, McpEnvironment env, string server)
	{
		string text = ConfigPath(kind, env);
		string text2;
		switch (kind)
		{
		case McpClientKind.ClaudeCode:
		{
			string arg = env.FindCommand("claude") ?? throw new InvalidOperationException("The claude command was not found. Install Claude Code, or paste: " + Snippet(kind, server));
			env.Run(arg, new _003C_003Ez__ReadOnlyArray<string>(new string[5] { "mcp", "remove", "ncwe", "--scope", "user" }));
			var (num, value) = env.Run(arg, new _003C_003Ez__ReadOnlyArray<string>(new string[7] { "mcp", "add", "--scope", "user", "ncwe", "--", server }));
			if (num != 0)
			{
				throw new InvalidOperationException($"claude mcp add failed ({num}): {value}");
			}
			return "Registered for your user with claude mcp add.";
		}
		case McpClientKind.Codex:
			WriteText(text, SetTomlBlock(File.Exists(text) ? File.ReadAllText(text) : "", server));
			return "[mcp_servers.ncwe] written to " + text + ".";
		default:
			text2 = "mcpServers";
			break;
		case McpClientKind.VsCode:
			text2 = "servers";
			break;
		}
		string propertyName = text2;
		JsonObject jsonObject = ReadJson(text) ?? new JsonObject();
		JsonObject jsonObject2 = jsonObject[propertyName] as JsonObject;
		if (jsonObject2 == null)
		{
			jsonObject2 = (JsonObject)(jsonObject[propertyName] = new JsonObject());
		}
		jsonObject2["ncwe"] = ((kind == McpClientKind.VsCode) ? new JsonObject
		{
			["type"] = "stdio",
			["command"] = server
		} : new JsonObject
		{
			["command"] = server,
			["args"] = new JsonArray()
		});
		WriteText(text, jsonObject.ToJsonString(Indented) + Environment.NewLine);
		return "\"ncwe\" written to " + text + ".";
	}

	public static string Unregister(McpClientKind kind, McpEnvironment env)
	{
		string text = ConfigPath(kind, env);
		string text2;
		switch (kind)
		{
		case McpClientKind.ClaudeCode:
		{
			string arg = env.FindCommand("claude") ?? throw new InvalidOperationException("The claude command was not found.");
			var (num, text3) = env.Run(arg, new _003C_003Ez__ReadOnlyArray<string>(new string[5] { "mcp", "remove", "ncwe", "--scope", "user" }));
			if (num != 0 && !text3.Contains("No MCP server", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException($"claude mcp remove failed ({num}): {text3}");
			}
			return "Removed with claude mcp remove.";
		}
		case McpClientKind.Codex:
			if (!File.Exists(text))
			{
				return "Nothing to remove.";
			}
			WriteText(text, RemoveTomlBlock(File.ReadAllText(text)));
			return "[mcp_servers.ncwe] removed from " + text + ".";
		default:
			text2 = "mcpServers";
			break;
		case McpClientKind.VsCode:
			text2 = "servers";
			break;
		}
		string propertyName = text2;
		JsonObject jsonObject = ReadJson(text);
		if (jsonObject == null || !(jsonObject[propertyName] is JsonObject jsonObject2) || !jsonObject2.Remove("ncwe"))
		{
			return "Nothing to remove.";
		}
		WriteText(text, jsonObject.ToJsonString(Indented) + Environment.NewLine);
		return "\"ncwe\" removed from " + text + ".";
	}

	private static JsonObject? ReadJson(string path)
	{
		if (!File.Exists(path))
		{
			return null;
		}
		string text = File.ReadAllText(path);
		if (string.IsNullOrWhiteSpace(text))
		{
			return new JsonObject();
		}
		JsonDocumentOptions lenient = Lenient;
		return (JsonNode.Parse(text, null, lenient) as JsonObject) ?? throw new InvalidDataException(path + " is not a JSON object.");
	}

	private static string? JsonCommand(string path, string key)
	{
		try
		{
			return ReadJson(path)?[key]?["ncwe"]?["command"]?.ToString();
		}
		catch (Exception ex) when ((ex is JsonException || ex is InvalidDataException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return null;
		}
	}

	private static void WriteText(string path, string text)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		if (File.Exists(path))
		{
			File.Copy(path, path + ".ncwe-backup", overwrite: true);
		}
		string text2 = path + ".ncwe-tmp";
		File.WriteAllText(text2, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(text2, path, overwrite: true);
	}

	private static (int Start, int End)? TomlRange(string[] lines)
	{
		int num = -1;
		for (int i = 0; i < lines.Length; i++)
		{
			Match match = TomlHeader.Match(lines[i]);
			if (match != null && match.Success)
			{
				string text = match.Groups[1].Value.Replace(" ", "").Replace("\"", "");
				bool flag = text == "mcp_servers.ncwe" || text.StartsWith("mcp_servers.ncwe.", StringComparison.Ordinal);
				if ((num < 0) & flag)
				{
					num = i;
				}
				else if (num >= 0 && !flag)
				{
					return (num, i);
				}
			}
		}
		if (num >= 0)
		{
			return (num, lines.Length);
		}
		return null;
	}

	public static string? TomlCommand(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			string[] array = File.ReadAllLines(path);
			(int, int)? tuple = TomlRange(array);
			if (tuple.HasValue)
			{
				(int, int) valueOrDefault = tuple.GetValueOrDefault();
				string[] subArray = array[valueOrDefault.Item1..valueOrDefault.Item2];
				for (int i = 0; i < subArray.Length; i++)
				{
					Match match = Regex.Match(subArray[i], "^\\s*command\\s*=\\s*(?:'([^']*)'|\"((?:[^\"\\\\]|\\\\.)*)\")");
					if (match.Success)
					{
						return (match.Groups[1].Success && match.Groups[1].Length > 0) ? match.Groups[1].Value : Regex.Unescape(match.Groups[2].Value);
					}
				}
				return "";
			}
			return null;
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return null;
		}
	}

	public static string SetTomlBlock(string text, string server)
	{
		string text2 = (text.Contains("\r\n") ? "\r\n" : "\n");
		List<string> list = text.Replace("\r\n", "\n").Split('\n').ToList();
		(int, int)? tuple = TomlRange(list.ToArray());
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			var (i, _) = valueOrDefault;
			for (; i < valueOrDefault.Item2; i++)
			{
				if (Regex.IsMatch(list[i], "^\\s*command\\s*="))
				{
					list[i] = "command = '" + server + "'";
					return string.Join(text2, list);
				}
			}
			list.Insert(valueOrDefault.Item1 + 1, "command = '" + server + "'");
			return string.Join(text2, list);
		}
		string text3 = string.Join(text2, list).TrimEnd();
		return ((text3.Length == 0) ? "" : (text3 + text2 + text2)) + TomlBlock(server).Replace("\n", text2);
	}

	public static string RemoveTomlBlock(string text)
	{
		string separator = (text.Contains("\r\n") ? "\r\n" : "\n");
		List<string> list = text.Replace("\r\n", "\n").Split('\n').ToList();
		(int, int)? tuple = TomlRange(list.ToArray());
		if (tuple.HasValue)
		{
			(int, int) valueOrDefault = tuple.GetValueOrDefault();
			list.RemoveRange(valueOrDefault.Item1, valueOrDefault.Item2 - valueOrDefault.Item1);
			while (valueOrDefault.Item1 < list.Count && valueOrDefault.Item1 > 0 && list[valueOrDefault.Item1].Trim().Length == 0 && list[valueOrDefault.Item1 - 1].Trim().Length == 0)
			{
				list.RemoveAt(valueOrDefault.Item1);
			}
			return string.Join(separator, list);
		}
		return text;
	}
}
