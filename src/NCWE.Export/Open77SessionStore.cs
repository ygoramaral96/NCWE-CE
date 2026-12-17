// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace NCWE.Export;

public sealed class Open77SessionStore(string path)
{
	private static readonly byte[] Entropy = "NCWEOpen77SessionV1"u8.ToArray();

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web);

	public string Path => path;

	public static string DefaultPath()
	{
		return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NCWE", "open77-session-v1.dat");
	}

	public void Save(Open77Session session)
	{
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
		byte[] array = JsonSerializer.SerializeToUtf8Bytes(session, Json);
		byte[] bytes;
		try
		{
			bytes = Dpapi.Protect(array, Entropy);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(array);
		}
		string sourceFileName = path + ".tmp-" + Guid.NewGuid().ToString("N");
		try
		{
			File.WriteAllBytes(sourceFileName, bytes);
			File.Move(sourceFileName, path, overwrite: true);
		}
		finally
		{
			if (File.Exists(sourceFileName))
			{
				File.Delete(sourceFileName);
			}
		}
	}

	public Open77Session? Load()
	{
		if (!File.Exists(path))
		{
			return null;
		}
		try
		{
			byte[] array = Dpapi.Unprotect(File.ReadAllBytes(path), Entropy);
			try
			{
				Open77Session open77Session = JsonSerializer.Deserialize<Open77Session>(array, Json);
				object result;
				if ((object)open77Session != null)
				{
					string token = open77Session.Token;
					if (token != null && token.Length > 0 && open77Session.ExpiresAtUtc > DateTimeOffset.UtcNow)
					{
						result = open77Session;
						goto IL_0063;
					}
				}
				result = null;
				goto IL_0063;
				IL_0063:
				return (Open77Session?)result;
			}
			finally
			{
				CryptographicOperations.ZeroMemory(array);
			}
		}
		catch (Exception ex) when ((ex is CryptographicException || ex is JsonException || ex is IOException || ex is UnauthorizedAccessException) ? true : false)
		{
			return null;
		}
	}

	public void Clear()
	{
		try
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
		catch (IOException)
		{
		}
	}
}
