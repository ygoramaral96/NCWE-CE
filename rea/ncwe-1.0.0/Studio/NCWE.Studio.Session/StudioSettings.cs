using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using NCWE.Render;

namespace NCWE.Studio.Session;

internal sealed class StudioSettings
{
	private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
	{
		WriteIndented = true,
		NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
	};

	public const int MaxRecentProjects = 10;

	public static readonly IReadOnlyList<(string Action, string Label, string Key)> DefaultShortcuts = new _003C_003Ez__ReadOnlyArray<(string, string, string)>(new (string, string, string)[20]
	{
		("Select", "Select tool", "Number1"),
		("Move", "Move tool", "Number2"),
		("Rotate", "Rotate tool", "Number3"),
		("Scale", "Scale tool", "Number4"),
		("Place", "Place tool", "Number5"),
		("Road", "Roads tool", "Number6"),
		("Element", "Elements tool (lights, effects, sounds, decals)", "Number7"),
		("Traffic", "Traffic paths tool", "Number8"),
		("Elevator", "Elevators tool", "Number9"),
		("Terrain", "Terrain tool (sculpt and paint the ground)", "Number0"),
		("Focus", "Focus selection", "F"),
		("Delete", "Delete selection", "Delete"),
		("Drop", "Drop to ground", "End"),
		("ToggleWalk", "Switch fly / walk", "Tab"),
		("Deselect", "Deselect / cancel", "Escape"),
		("Finish", "Finish drawing a road", "Enter"),
		("Hide", "Hide selection (Shift: isolate it, Alt: show everything)", "H"),
		("Lock", "Lock / unlock selection (Alt: unlock everything)", "L"),
		("Radial", "Radial menu of shortcuts (hold it over the 3D view)", "R"),
		("MeshEdit", "Edit the selected mesh (openings, vertices, faces, UVs)", "M")
	});

	public static string StateDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NCWE");

	private static string FilePath => Path.Combine(StateDirectory, "studio-settings.json");

	public string? Game { get; set; }

	public CameraBookmark? Camera { get; set; }

	public ViewDistance ViewDistance { get; set; } = ViewDistance.Medium;

	public bool AllVariants { get; set; }

	public List<string> ShownVariants { get; set; } = new List<string>();

	public float FlySpeed { get; set; } = 25f;

	public float FieldOfView { get; set; } = 45f;

	public NavigationMode Navigation { get; set; }

	public SceneShading Shading { get; set; } = SceneShading.Material;

	public bool Atmosphere { get; set; } = true;

	public bool GameFaces { get; set; } = true;

	public bool ShowDecals { get; set; } = true;

	public bool PlayEffects { get; set; } = true;

	public float MaterialRange { get; set; } = 120f;

	public int TextureLimit { get; set; } = 1024;

	public float DrawDistance { get; set; }

	public bool Preflight { get; set; } = true;

	public float HoldRadius { get; set; } = 300f;

	public double SidebarWidth { get; set; } = 400.0;

	public double UvEditorWidth { get; set; } = 520.0;

	public double OutlinerHeight { get; set; } = 340.0;

	public string SidebarTab { get; set; } = "Inspector";

	public string AddCategory { get; set; } = "Props";

	public List<string> CollapsedSections { get; set; } = new List<string>();

	public double ToolbarX { get; set; } = double.NaN;

	public double ToolbarY { get; set; } = 16.0;

	public bool ToolbarVertical { get; set; }

	public float TranslateSnap { get; set; } = 0.5f;

	public float RotateSnap { get; set; } = 15f;

	public bool Snap { get; set; }

	public bool SnapObjects { get; set; } = true;

	public bool AlignPlaced { get; set; } = true;

	public bool? BlenderKeys { get; set; }

	public PivotMode Pivot { get; set; }

	public bool LocalSpace { get; set; } = true;

	public List<CameraBookmark> Bookmarks { get; set; } = new List<CameraBookmark>();

	public Dictionary<string, string> Shortcuts { get; set; } = new Dictionary<string, string>();

	public float IconRange { get; set; } = 50f;

	public float TrafficRange { get; set; } = 150f;

	public bool ShowMarkerIcons { get; set; }

	public bool ShowProjectIcons { get; set; } = true;

	public float ProjectIconRange { get; set; } = 75f;

	public bool ShowDoorIcons { get; set; } = true;

	public Dictionary<string, string> Open77Resources { get; set; } = new Dictionary<string, string>();

	public Dictionary<string, Guid> CloudProjects { get; set; } = new Dictionary<string, Guid>();

	public string? LastSessionCode { get; set; }

	public bool AiBridge { get; set; } = true;

	public string Language { get; set; } = "en";

	public bool ShowHomeAtStartup { get; set; } = true;

	public List<RecentProject> RecentProjects { get; set; } = new List<RecentProject>();

	[JsonIgnore]
	public int RecentRevision { get; private set; }

	public void RememberProject(string path, string name)
	{
		path = Path.GetFullPath(path);
		RecentProjects.RemoveAll((RecentProject r) => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase));
		RecentProjects.Insert(0, new RecentProject(path, name, DateTime.Now));
		if (RecentProjects.Count > 10)
		{
			RecentProjects.RemoveRange(10, RecentProjects.Count - 10);
		}
		RecentRevision++;
		Save();
	}

	public void ForgetProject(string path)
	{
		if (RecentProjects.RemoveAll((RecentProject r) => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)) != 0)
		{
			RecentRevision++;
			Save();
		}
	}

	public void ClearRecentProjects()
	{
		if (RecentProjects.Count != 0)
		{
			RecentProjects.Clear();
			RecentRevision++;
			Save();
		}
	}

	public string KeyFor(string action)
	{
		if (!Shortcuts.TryGetValue(action, out string value))
		{
			return DefaultShortcuts.First(((string Action, string Label, string Key) d) => d.Action == action).Key;
		}
		return value;
	}

	public static StudioSettings Load()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				StudioSettings studioSettings = JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(FilePath), Options);
				if (studioSettings != null)
				{
					return studioSettings;
				}
			}
		}
		catch (Exception ex) when ((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
		}
		StudioSettings studioSettings2 = new StudioSettings();
		try
		{
			string path = Path.Combine(StateDirectory, "settings.json");
			if (File.Exists(path))
			{
				Dictionary<string, string>? dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
				if (dictionary != null && dictionary.TryGetValue("game", out var value))
				{
					studioSettings2.Game = value;
				}
			}
		}
		catch (Exception ex2) when ((ex2 is IOException || ex2 is JsonException || ex2 is UnauthorizedAccessException) ? true : false)
		{
		}
		return studioSettings2;
	}

	public void Save()
	{
		try
		{
			Directory.CreateDirectory(StateDirectory);
			string text = FilePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(this, Options));
			File.Move(text, FilePath, overwrite: true);
		}
		catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException) ? true : false)
		{
		}
	}
}
