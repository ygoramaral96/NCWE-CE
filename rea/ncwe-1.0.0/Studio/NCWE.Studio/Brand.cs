using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;

namespace NCWE.Studio;

internal static class Brand
{
	public const string Open77Url = "https://open2077.net/";

	public const string LogoUri = "ms-appx:///Assets/open77-logo-dark.png";

	public const string WolvenKitUrl = "https://github.com/WolvenKit/WolvenKit";

	public const string ArchiveXlUrl = "https://github.com/Open2077/archive-xl/releases";

	public static string IconPath => Path.Combine(AppContext.BaseDirectory, "Assets", "ncwe.ico");

	public static string? ReleaseVersion { get; }

	public static string BuildLabel
	{
		get
		{
			string releaseVersion = ReleaseVersion;
			if (releaseVersion != null)
			{
				return Loc.F("Version {0}", releaseVersion);
			}
			try
			{
				string processPath = Environment.ProcessPath;
				return (processPath != null) ? Loc.F("Preview {0}", File.GetLastWriteTime(processPath).ToString("yyyy-MM-dd")) : Loc.T("Preview");
			}
			catch (IOException)
			{
				return "Preview";
			}
		}
	}

	public static void SetIcon(Window window)
	{
		try
		{
			if (File.Exists(IconPath))
			{
				window.AppWindow.SetIcon(IconPath);
			}
		}
		catch (Exception ex) when ((ex is ArgumentException || ex is IOException || ex is COMException) ? true : false)
		{
		}
	}

	public static void OpenOpen77Site()
	{
		OpenUrl("https://open2077.net/");
	}

	public static void OpenWolvenKitSite()
	{
		OpenUrl("https://github.com/WolvenKit/WolvenKit");
	}

	public static void OpenArchiveXlSite()
	{
		OpenUrl("https://github.com/Open2077/archive-xl/releases");
	}

	public static void OpenUrl(string url)
	{
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch (Exception ex) when ((ex is Win32Exception || ex is InvalidOperationException) ? true : false)
		{
		}
	}

	static Brand()
	{
		string text = typeof(Brand).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault((AssemblyMetadataAttribute a) => a.Key == "NcweReleaseVersion")?.Value;
		ReleaseVersion = ((text != null && text.Length > 0) ? text : null);
	}
}
