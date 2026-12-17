// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NCWE.Core;
using NCWE.Formats;

namespace NCWE.Export;

public static class ModInstallation
{
	public static async Task<string> InstallAsync(string packageDirectory, GameArchiveIndex index, string receiptDirectory, CancellationToken cancellation = default(CancellationToken))
	{
		RequireGameStopped();
		ExportManifest manifest = JsonSerializer.Deserialize<ExportManifest>(File.ReadAllText(Path.Combine(packageDirectory, "manifest.json")), ProjectStorage.JsonOptions) ?? throw new InvalidDataException("Export manifest is missing.");
		ProjectData project = ProjectStorage.Read(Path.Combine(packageDirectory, "project.ncwe.json"));
		if (manifest.SchemaVersion != 1 || manifest.ProjectId != project.Id || manifest.ArchiveProfile != project.ArchiveProfile || !manifest.SourceBaselines.OrderBy((ResourceIdentity s) => s.Hash).SequenceEqual(project.Sources.Values.OrderBy((ResourceIdentity s) => s.Hash)))
		{
			throw new InvalidDataException("The package manifest and project baseline differ.");
		}
		FileVersionInfo versionInfo = FileVersionInfo.GetVersionInfo(Path.Combine(index.GameDirectory, "bin", "x64", "Cyberpunk2077.exe"));
		if (versionInfo.FileVersion != manifest.GameFileVersion || versionInfo.ProductVersion != manifest.GameProductVersion)
		{
			throw new InvalidDataException("Game version changed since export. Reopen and export the project again.");
		}
		InlineArray5<string> buffer = default;
		buffer[0] = index.GameDirectory;
		buffer[1] = "red4ext";
		buffer[2] = "plugins";
		buffer[3] = "ArchiveXL";
		buffer[4] = "ArchiveXL.dll";
		string text = Path.Combine(buffer);
		if (!File.Exists(text) || !Version.TryParse(string.Join('.', (FileVersionInfo.GetVersionInfo(text).FileVersion ?? "").Split('+', '-')[0].Split('.').Take(3)), out Version result) || result < Version.Parse("1.28.0"))
		{
			throw new InvalidOperationException("This export needs ArchiveXL 1.28.0 or later. Install it before testing it: https://github.com/Open2077/archive-xl/releases");
		}
		Dictionary<ulong, SectorSnapshot> sources = new Dictionary<ulong, SectorSnapshot>();
		foreach (ResourceIdentity value2 in project.Sources.Values)
		{
			Dictionary<ulong, SectorSnapshot> dictionary = sources;
			ulong hash = value2.Hash;
			dictionary.Add(hash, await index.LoadSectorAsync(value2.Hash, cancellation, 268435456L));
		}
		ImmutableArray<string> immutableArray = ExportPreparation.Validate(project, sources);
		if (!immutableArray.IsEmpty)
		{
			throw new InvalidDataException(string.Join(Environment.NewLine, immutableArray));
		}
		ExportMeshInfo[] meshDependencies = manifest.MeshDependencies;
		foreach (ExportMeshInfo mesh in meshDependencies)
		{
			if ((await index.LoadMeshAsync(mesh.Reference.Hash, cancellation, long.MaxValue, 268435456L, allowSkinned: true)).SourceHash != mesh.Fingerprint)
			{
				throw new InvalidDataException("Mesh dependency changed since export: " + mesh.Reference.Path);
			}
		}
		cancellation.ThrowIfCancellationRequested();
		RequireGameStopped();
		Directory.CreateDirectory(receiptDirectory);
		string value = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(index.GameDirectory.ToUpperInvariant()))).Substring(0, 12);
		string text2 = Path.Combine(receiptDirectory, $"{value}-{project.Id:N}.json");
		InstallFiles(packageDirectory, manifest, index.GameDirectory, text2);
		return text2;
	}

	public static void InstallFiles(string packageDirectory, ExportManifest manifest, string gameDirectory, string receiptPath)
	{
		ValidateFileList(manifest.ProjectId, manifest.Files);
		string package = Path.GetFullPath(packageDirectory);
		string game = Path.GetFullPath(gameDirectory);
		if (ModExporter.IsWithin(package, game) || ModExporter.IsWithin(receiptPath, game))
		{
			throw new InvalidOperationException("Package and receipt must be stored outside the game installation.");
		}
		if (package.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("An unfinished export cannot be installed.");
		}
		(PackageFile, string, string)[] array = manifest.Files.Select((PackageFile f) => (File: f, Source: Path.Combine(package, f.RelativePath), Target: Path.Combine(game, f.RelativePath))).ToArray();
		(PackageFile, string, string)[] array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			(PackageFile, string, string) tuple = array2[num];
			if (File.Exists(tuple.Item3))
			{
				throw new IOException("Existing file will not be overwritten: " + tuple.Item3);
			}
			VerifyFile(tuple.Item2, tuple.Item1);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(receiptPath)));
		ModReceipt value = new ModReceipt(1, manifest.ProjectId, game, package, DateTimeOffset.UtcNow, manifest.Files);
		using (FileStream fileStream = new FileStream(receiptPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
		{
			JsonSerializer.Serialize(fileStream, value, ProjectStorage.JsonOptions);
			fileStream.Flush(flushToDisk: true);
		}
		array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			(PackageFile, string, string) tuple2 = array2[num];
			Directory.CreateDirectory(Path.GetDirectoryName(tuple2.Item3));
			string text = tuple2.Item3 + ".ncwe-" + Guid.NewGuid().ToString("N") + ".pending";
			try
			{
				File.Copy(tuple2.Item2, text, overwrite: false);
				VerifyFile(text, tuple2.Item1);
				File.Move(text, tuple2.Item3, overwrite: false);
			}
			finally
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
		}
	}

	public static void Uninstall(string receiptPath, string gameDirectory)
	{
		RequireGameStopped();
		UninstallFiles(receiptPath, gameDirectory);
	}

	public static void UninstallFiles(string receiptPath, string gameDirectory)
	{
		ModReceipt receipt = JsonSerializer.Deserialize<ModReceipt>(File.ReadAllText(receiptPath), ProjectStorage.JsonOptions) ?? throw new InvalidDataException("Invalid installation receipt.");
		if (receipt.SchemaVersion != 1 || !Path.GetFullPath(receipt.GameDirectory).Equals(Path.GetFullPath(gameDirectory), StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidDataException("Receipt belongs to a different game installation.");
		}
		ValidateFileList(receipt.ProjectId, receipt.Files);
		(PackageFile, string)[] array = receipt.Files.Select((PackageFile f) => (File: f, Path: Path.Combine(receipt.GameDirectory, f.RelativePath))).ToArray();
		(PackageFile, string)[] array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			(PackageFile, string) tuple = array2[num];
			if (File.Exists(tuple.Item2))
			{
				VerifyFile(tuple.Item2, tuple.Item1);
			}
		}
		array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			(PackageFile, string) tuple2 = array2[num];
			if (File.Exists(tuple2.Item2))
			{
				File.Delete(tuple2.Item2);
			}
		}
		File.Delete(receiptPath);
	}

	private static void ValidateFileList(Guid project, PackageFile[] files)
	{
		string stem = $"archive/pc/mod/ncwe_{project:N}.archive";
		string nif = $"{"bin/x64/plugins/cyber_engine_tweaks/mods/nativeInteractions/projects"}/ncwe_{project:N}.json";
		bool flag = project == Guid.Empty;
		if (!flag)
		{
			int num = files.Length;
			bool flag2 = ((num < 1 || num > 3) ? true : false);
			flag = flag2;
		}
		if (flag || files.Select((PackageFile f) => f.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length || !files.Any((PackageFile f) => f.RelativePath == stem + ".xl" || f.RelativePath == nif) || files.Any((PackageFile f) => (f.RelativePath != stem && f.RelativePath != stem + ".xl" && f.RelativePath != nif) || f.Bytes <= 0 || f.Sha256.Length != 64))
		{
			throw new InvalidDataException("Package does not contain a valid, isolated NCWE mod file list.");
		}
	}

	private static void VerifyFile(string path, PackageFile expected)
	{
		if (!File.Exists(path) || new FileInfo(path).Length != expected.Bytes || ModExporter.HashFile(path) != expected.Sha256)
		{
			throw new InvalidDataException("File is missing or changed; no overwrite/removal permitted: " + path);
		}
	}

	private static void RequireGameStopped()
	{
		Process[] processesByName = Process.GetProcessesByName("Cyberpunk2077");
		try
		{
			if (processesByName.Length != 0)
			{
				throw new InvalidOperationException("Close Cyberpunk 2077 before installing or removing a test mod.");
			}
		}
		finally
		{
			Process[] array = processesByName;
			for (int i = 0; i < array.Length; i++)
			{
				array[i].Dispose();
			}
		}
	}
}
