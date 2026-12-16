using System;
using NCWE.Studio.Session;

namespace NCWE.Studio;

public static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		if (args.Contains("--cache-worker"))
		{
			return CacheWorker.Run(args);
		}
		if (args.Contains("--anim-import-worker"))
		{
			return AnimationImportWorker.Run(args);
		}
		XamlGeneratedProgram.XamlGeneratedMain();
		return 0;
	}
}
