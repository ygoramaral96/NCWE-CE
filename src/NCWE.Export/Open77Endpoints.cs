// SPDX-License-Identifier: GPL-3.0-only
using System;

namespace NCWE.Export;

public sealed record Open77Endpoints(Uri Master, Uri Website)
{
	public Uri AccountPage => new Uri(Website, "account");

	public static Open77Endpoints Default()
	{
		return new Open77Endpoints(Resolve("NCWE_OPEN77_MASTER_URL", "https://master.open2077.net/"), Resolve("NCWE_OPEN77_WEBSITE_URL", "https://open2077.net/"));
	}

	private static Uri Resolve(string variable, string fallback)
	{
		string environmentVariable = Environment.GetEnvironmentVariable(variable);
		string text = ((environmentVariable != null && environmentVariable.Length > 0) ? environmentVariable.Trim() : fallback);
		return new Uri(text.EndsWith('/') ? text : (text + "/"), UriKind.Absolute);
	}
}
