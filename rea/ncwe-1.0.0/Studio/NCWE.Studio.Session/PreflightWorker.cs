using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace NCWE.Studio.Session;

internal sealed class PreflightWorker : IDisposable
{
	private Process? _process;

	private volatile string _phase = "";

	private int _sectorsDone;

	private int _sectorsTotal;

	private int _meshesSeen;

	private int _meshesConverted;

	private Task _launch = Task.CompletedTask;

	private volatile bool _launched;

	private volatile bool _exited;

	public Vector3 Center { get; private set; }

	public float Radius { get; private set; }

	public bool Running
	{
		get
		{
			if (_process == null)
			{
				return false;
			}
			if (!_launched)
			{
				if (_launch.IsCompleted)
				{
					return Error == null;
				}
				return true;
			}
			return !_exited;
		}
	}

	public bool Completed { get; private set; }

	public string Phase => _phase;

	public int SectorsDone => Volatile.Read(in _sectorsDone);

	public int SectorsTotal => Volatile.Read(in _sectorsTotal);

	public int MeshesSeen => Volatile.Read(in _meshesSeen);

	public int MeshesConverted => Volatile.Read(in _meshesConverted);

	public string? Error { get; private set; }

	public void Start(string game, string stateDirectory, Vector3 center, float radius, int threads, long diskBudget)
	{
		Stop();
		Center = center;
		Radius = radius;
		Completed = false;
		Error = null;
		_phase = "starting";
		_sectorsDone = (_sectorsTotal = (_meshesSeen = (_meshesConverted = 0)));
		ProcessStartInfo processStartInfo = new ProcessStartInfo(Environment.ProcessPath)
		{
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = AppContext.BaseDirectory
		};
		string[] array = new string[15]
		{
			"--cache-worker",
			"--game",
			game,
			"--state-dir",
			stateDirectory,
			"--center",
			string.Join(',', new float[3] { center.X, center.Y, center.Z }.Select((float v) => v.ToString("F1", CultureInfo.InvariantCulture))),
			"--radius",
			radius.ToString("F0", CultureInfo.InvariantCulture),
			"--threads",
			threads.ToString(CultureInfo.InvariantCulture),
			"--disk-budget",
			diskBudget.ToString(CultureInfo.InvariantCulture),
			"--parent",
			Environment.ProcessId.ToString(CultureInfo.InvariantCulture)
		};
		foreach (string item in array)
		{
			processStartInfo.ArgumentList.Add(item);
		}
		Process process = new Process
		{
			StartInfo = processStartInfo,
			EnableRaisingEvents = true
		};
		process.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			string data = e.Data;
			if (data != null && data.Length > 0)
			{
				Parse(data);
			}
		};
		process.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
		{
			string data = e.Data;
			if (data != null && data.Length > 0)
			{
				Error = data;
			}
		};
		process.Exited += (object? _, EventArgs _) =>
		{
			if (_process == process)
			{
				_exited = true;
			}
			try
			{
				int exitCode = process.ExitCode;
				if (_phase != "done" && Error == null && exitCode != 0 && exitCode != 2)
				{
					Error = Loc.F("Preflight worker exited ({0}).", exitCode);
				}
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception || ex is NotSupportedException) ? true : false)
			{
			}
		};
		_process = process;
		_launched = false;
		_exited = false;
		_launch = Task.Run(() =>
		{
			try
			{
				process.Start();
				process.BeginOutputReadLine();
				process.BeginErrorReadLine();
				_launched = true;
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception || ex is IOException) ? true : false)
			{
				Error = Loc.F("Preflight: {0}", ex.Message);
			}
		});
	}

	private void Parse(string line)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(line);
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.TryGetProperty("error", out var value))
			{
				Error = value.GetString();
				return;
			}
			if (rootElement.TryGetProperty("phase", out var value2))
			{
				_phase = value2.GetString() ?? "";
			}
			if (rootElement.TryGetProperty("sectorsDone", out var value3))
			{
				Volatile.Write(ref _sectorsDone, value3.GetInt32());
			}
			if (rootElement.TryGetProperty("sectorsTotal", out value3))
			{
				Volatile.Write(ref _sectorsTotal, value3.GetInt32());
			}
			if (rootElement.TryGetProperty("meshesSeen", out value3))
			{
				Volatile.Write(ref _meshesSeen, value3.GetInt32());
			}
			if (rootElement.TryGetProperty("meshesConverted", out value3))
			{
				Volatile.Write(ref _meshesConverted, value3.GetInt32());
			}
			if (_phase == "done")
			{
				Completed = true;
			}
		}
		catch (Exception ex) when ((ex is JsonException || ex is InvalidOperationException || ex is FormatException) ? true : false)
		{
		}
	}

	public void Stop()
	{
		Process process = _process;
		_process = null;
		if (process == null)
		{
			return;
		}
		Task launch = _launch;
		Task.Run(async () =>
		{
			try
			{
				await launch.ConfigureAwait(continueOnCapturedContext: false);
				if (!process.HasExited)
				{
					process.Kill();
				}
			}
			catch (Exception ex) when ((ex is InvalidOperationException || ex is Win32Exception) ? true : false)
			{
			}
			process.Dispose();
		});
	}

	public void Dispose()
	{
		Stop();
	}
}
