using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading.Tasks;
using Microsoft.Win32;
using NCWE.Studio.Session;

namespace NCWE.Studio;

internal static class CrashReport
{
	private const string LocalDumpsKey = "SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting\\LocalDumps\\NCWE.Studio.exe";

	private static string Marker => Path.Combine(StudioSettings.StateDirectory, "session-running.txt");

	public static string ReportPath => Path.Combine(StudioSettings.StateDirectory, "last-crash-windows.txt");

	public static string DumpFolder => Path.Combine(StudioSettings.StateDirectory, "CrashDumps");

	public static bool PreviousExitUnclean { get; private set; }

	public static void Begin()
	{
		try
		{
			if (File.Exists(Marker) && !OwnedByLiveInstance(File.ReadAllText(Marker)))
			{
				PreviousExitUnclean = true;
				DateTime since = File.GetLastWriteTimeUtc(Marker).AddMinutes(-1.0);
				string previous = PreviousRun();
				Task.Run(() =>
				{
					Collect(since, previous);
				});
			}
			File.WriteAllText(Marker, $"{Environment.ProcessId} {DateTime.UtcNow:O}");
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	public static void End()
	{
		try
		{
			if (File.Exists(Marker) && File.ReadAllText(Marker).StartsWith(Environment.ProcessId + " ", StringComparison.Ordinal))
			{
				File.Delete(Marker);
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	private static bool OwnedByLiveInstance(string marker)
	{
		if (!int.TryParse(marker.Split(' ')[0], out var result) || result == Environment.ProcessId)
		{
			return false;
		}
		try
		{
			using Process process = Process.GetProcessById(result);
			return process.ProcessName.Equals("NCWE.Studio", StringComparison.OrdinalIgnoreCase);
		}
		catch (ArgumentException)
		{
			return false;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	private static string? PreviousRun()
	{
		string path = Path.Combine(StudioSettings.StateDirectory, "exceptions.log");
		if (!File.Exists(path))
		{
			return null;
		}
		string text;
		using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		{
			if (fileStream.Length > 524288)
			{
				fileStream.Seek(-524288L, SeekOrigin.End);
			}
			using StreamReader streamReader = new StreamReader(fileStream, Encoding.UTF8);
			text = streamReader.ReadToEnd();
		}
		int num = text.LastIndexOf("=== NCWE Studio started", StringComparison.Ordinal);
		if (num >= 0)
		{
			text = text.Substring(num);
		}
		string[] source = (from l in text.Split('\n')
			select l.TrimEnd('\r')).ToArray();
		IEnumerable<string> enumerable = source.Where((string l) => l.StartsWith("=== ", StringComparison.Ordinal) || l.StartsWith("Graphics:", StringComparison.Ordinal)).Take(2);
		string[] array = source.Where((string l) => l.StartsWith("UI: ", StringComparison.Ordinal) || l.Contains(" UI: ", StringComparison.Ordinal)).TakeLast(40).ToArray();
		string text2;
		if (text.Length <= 24576)
		{
			text2 = text;
		}
		else
		{
			string text3 = text;
			text2 = "…" + text3.Substring(text3.Length - 24576);
		}
		string value = text2;
		StringBuilder stringBuilder = new StringBuilder();
		foreach (string item in enumerable)
		{
			stringBuilder.AppendLine(item);
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine((array.Length == 0) ? "Last actions: (none recorded)" : "Last actions:");
		string[] array2 = array;
		foreach (string text4 in array2)
		{
			stringBuilder.AppendLine("  " + text4);
		}
		stringBuilder.AppendLine();
		stringBuilder.AppendLine("Last records:");
		stringBuilder.AppendLine(value);
		return stringBuilder.ToString();
	}

	[GeneratedRegex("(?m)^Event\\[\\d+\\]")]
	[GeneratedCode("System.Text.RegularExpressions.Generator", "10.0.14.32716")]
	private static Regex EventStart()
	{
		return _003CRegexGenerator_g_003EFC856F866F9A640913CBBBBFA7BCF770854229DF604930D48BFF7FEEC1F0F97CD__EventStart_0.Instance;
	}

	private static void Collect(DateTime sinceUtc, string? previousRun)
	{
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(53, 1, stringBuilder2);
		handler.AppendLiteral("NCWE Studio closed unexpectedly before ");
		handler.AppendFormatted(DateTime.Now, "yyyy-MM-dd HH:mm");
		handler.AppendLiteral(" (local time).");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(88, 1, stringBuilder2);
		handler.AppendLiteral("Windows reports about NCWE.Studio.exe since ");
		handler.AppendFormatted(sinceUtc.ToLocalTime(), "yyyy-MM-dd HH:mm");
		handler.AppendLiteral(" (their \"Date\" is local time despite its Z):");
		stringBuilder4.AppendLine(ref handler);
		stringBuilder.AppendLine();
		try
		{
			string text = "*[System[(Provider[@Name='Application Error'] or Provider[@Name='.NET Runtime'] or Provider[@Name='Windows Error Reporting'] or Provider[@Name='Application Hang'])" + $" and TimeCreated[@SystemTime>='{sinceUtc:yyyy-MM-ddTHH:mm:ss.fffZ}']]]";
			using Process process = Process.Start(new ProcessStartInfo("wevtutil.exe", "qe Application /q:\"" + text + "\" /f:text /rd:true /c:60 /uni:true")
			{
				RedirectStandardOutput = true,
				UseShellExecute = false,
				CreateNoWindow = true,
				StandardOutputEncoding = Encoding.Unicode
			}) ?? throw new InvalidOperationException("wevtutil did not start.");
			Task<string> task = process.StandardOutput.ReadToEndAsync();
			if (!process.WaitForExit(20000))
			{
				try
				{
					process.Kill();
				}
				catch (InvalidOperationException)
				{
				}
			}
			string[] array = (from e in EventStart().Split(task.Result)
				where e.Contains("NCWE.Studio", StringComparison.OrdinalIgnoreCase)
				select e.Trim()).ToArray();
			stringBuilder.AppendLine((array.Length == 0) ? "(Windows recorded nothing about it.)" : string.Join(Environment.NewLine + Environment.NewLine, array));
		}
		catch (Exception ex2)
		{
			stringBuilder.AppendLine("Could not read the Windows event log: " + ex2.Message);
		}
		stringBuilder.AppendLine();
		try
		{
			FileInfo[] array2 = (Directory.Exists(DumpFolder) ? (from f in new DirectoryInfo(DumpFolder).GetFiles("*.dmp")
				where f.LastWriteTimeUtc >= sinceUtc
				orderby f.LastWriteTimeUtc descending
				select f).ToArray() : Array.Empty<FileInfo>());
			string? value;
			if (array2.Length != 0)
			{
				value = "Crash dumps (send the newest with this file):" + Environment.NewLine + string.Join(Environment.NewLine, array2.Select((FileInfo d) => $"  {d.FullName} ({d.Length / 1024 / 1024} MB)"));
			}
			else
			{
				value = (DumpsEnabled() ? "No crash dump was saved." : "Crash dumps are off (Help ▸ Record crash dumps turns them on for the next time).");
			}
			stringBuilder.AppendLine(value);
		}
		catch (Exception ex3) when ((ex3 is IOException || ex3 is UnauthorizedAccessException) ? true : false)
		{
		}
		if (previousRun != null)
		{
			stringBuilder.AppendLine();
			stringBuilder.AppendLine("What NCWE recorded during that run (exceptions.log):");
			stringBuilder.AppendLine(previousRun);
		}
		try
		{
			File.WriteAllText(ReportPath, stringBuilder.ToString());
		}
		catch (Exception ex4) when ((ex4 is IOException || ex4 is UnauthorizedAccessException) ? true : false)
		{
		}
	}

	public static bool DumpsEnabled()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting\\LocalDumps\\NCWE.Studio.exe");
			return registryKey?.GetValue("DumpFolder") is string;
		}
		catch (Exception ex) when ((ex is SecurityException || ex is UnauthorizedAccessException || ex is IOException) ? true : false)
		{
			return false;
		}
	}

	public static bool EnableDumps()
	{
		Directory.CreateDirectory(DumpFolder);
		string text = "HKLM\\SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting\\LocalDumps\\NCWE.Studio.exe";
		InlineArray4<string> buffer = default;
		buffer[0] = $"reg add \"{text}\" /v DumpFolder /t REG_EXPAND_SZ /d \"{DumpFolder}\" /f";
		buffer[1] = "reg add \"" + text + "\" /v DumpType /t REG_DWORD /d 0 /f";
		buffer[2] = $"reg add \"{text}\" /v CustomDumpFlags /t REG_DWORD /d {6501} /f";
		buffer[3] = "reg add \"" + text + "\" /v DumpCount /t REG_DWORD /d 5 /f";
		string text2 = string.Join(" && ", (ReadOnlySpan<string?>)buffer);
		try
		{
			using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + text2)
			{
				UseShellExecute = true,
				Verb = "runas",
				WindowStyle = ProcessWindowStyle.Hidden
			});
			process?.WaitForExit(30000);
			return DumpsEnabled();
		}
		catch (Win32Exception)
		{
			return false;
		}
	}
}
