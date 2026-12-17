// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace NCWE.Export;

public sealed record McpEnvironment(string Home, string AppData, Func<string, string?> FindCommand, Func<string, IReadOnlyList<string>, (int Code, string Output)> Run)
{
	public static McpEnvironment Current => new McpEnvironment(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FindOnPath, RunProcess);

	public static string? FindOnPath(string name)
	{
		string[] array = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array)
		{
			string[] array2 = new string[3] { ".exe", ".cmd", ".bat" };
			foreach (string text2 in array2)
			{
				try
				{
					string text3 = Path.Combine(text.Trim(), name + text2);
					if (File.Exists(text3))
					{
						return text3;
					}
				}
				catch (ArgumentException)
				{
				}
			}
		}
		return null;
	}

	private static (int, string) RunProcess(string exe, IReadOnlyList<string> arguments)
	{
		ProcessStartInfo processStartInfo = new ProcessStartInfo(exe)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true
		};
		foreach (string argument in arguments)
		{
			processStartInfo.ArgumentList.Add(argument);
		}
		using Process process = Process.Start(processStartInfo) ?? throw new InvalidOperationException("Could not start " + exe);
		Task<string> task = process.StandardOutput.ReadToEndAsync();
		Task<string> task2 = process.StandardError.ReadToEndAsync();
		if (!process.WaitForExit(60000))
		{
			try
			{
				process.Kill(entireProcessTree: true);
			}
			catch (Exception)
			{
			}
			throw new TimeoutException(Path.GetFileName(exe) + " did not finish within a minute.");
		}
		return (process.ExitCode, (task.Result + task2.Result).Trim());
	}
}
