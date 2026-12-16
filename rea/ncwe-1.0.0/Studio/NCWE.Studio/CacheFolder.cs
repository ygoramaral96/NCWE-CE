using System;
using System.IO;
using System.Threading.Tasks;
using NCWE.Studio.Session;

namespace NCWE.Studio;

internal static class CacheFolder
{
	public static string Current(string name)
	{
		string root = Path.Combine(StudioSettings.StateDirectory, "Cache");
		string folder = Path.Combine(root, name);
		Directory.CreateDirectory(folder);
		string prefix = name.Substring(0, name.LastIndexOf("-v", StringComparison.Ordinal) + 2);
		Task.Run(() =>
		{
			try
			{
				foreach (DirectoryInfo item in new DirectoryInfo(root).EnumerateDirectories(prefix + "*"))
				{
					if (!string.Equals(item.FullName, Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							item.Delete(recursive: true);
						}
						catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
						{
						}
					}
				}
			}
			catch (Exception ex2) when ((ex2 is IOException || ex2 is UnauthorizedAccessException) ? true : false)
			{
			}
		});
		return folder;
	}
}
