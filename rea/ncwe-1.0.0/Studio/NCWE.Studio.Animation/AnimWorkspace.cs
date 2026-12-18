using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Core.Animation;
using NCWE.Core.Animation.Locomotion;
using NCWE.Formats;
using NCWE.Formats.Animation;
using NCWE.Studio.Session;
using NCWE.Studio.Vfx;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace NCWE.Studio.Animation;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_Vfx_VfxWorkspaceWinRTTypeDetails))]
public sealed class AnimWorkspace : UserControl, IComponentConnector
{
	private enum StepState
	{
		Done,
		Todo,
		Warn
	}

	private enum Editing
	{
		Animation,
		Style
	}

	private sealed record LibraryRow(string Id, string Name, string Detail, bool Style)
	{
		public override string ToString()
		{
			return Name;
		}
	}

	private bool? _mappingOpen;

	private (string Clip, float Time)? _previewClip;

	private readonly List<string> _autoExports = new List<string>();

	private bool _autoExporting;

	private string? _graphSelection;

	private LocomotionMachine? _machine;

	private LocomotionSnapshot? _snapshot;

	private readonly Dictionary<string, double> _inputs = new Dictionary<string, double>(StringComparer.Ordinal);

	private readonly HashSet<string> _triggers = new HashSet<string>(StringComparer.Ordinal);

	private readonly Dictionary<string, (string Key, RigAnimation Animation)> _styleClips = new Dictionary<string, (string, RigAnimation)>(StringComparer.Ordinal);

	private readonly Dictionary<string, string> _styleClipErrors = new Dictionary<string, string>(StringComparer.Ordinal);

	private int _styleBuildGeneration;

	private Dictionary<string, RigAnimation> _clipLookup = new Dictionary<string, RigAnimation>();

	private int _clipLookupFor = -1;

	private int _styleClipsRevision;

	private bool _buildingStyle;

	private string _graphDrawn = "";

	private StudioSession? _session;

	private GameArchiveIndex? _index;

	private AnimViewport? _viewport;

	private Editing _editing;

	private AnimDocument<AnimAsset> _anim = AnimationDocument(new AnimAsset(), dirty: false);

	private AnimDocument<LocomotionStyle> _style = StyleDocument(new LocomotionStyle(), dirty: false);

	private string _animId = "";

	private string _styleId = "";

	private long _shownAnim = -1L;

	private long _shownStyle = -1L;

	private bool _shownStyleMode;

	private string _detailsFor = "";

	private RigAnimation? _built;

	private string _buildError = "";

	private bool _building;

	private CancellationTokenSource? _buildCancel;

	private int _buildGeneration;

	private AnimSource? _source;

	private string _sourceKey = "";

	private string _sourceError = "";

	private Vector3[][]? _sourcePoses;

	private int[] _sourceParents = Array.Empty<int>();

	private float _time;

	private float _speed = 1f;

	private bool _playing = true;

	private bool _loopPlayback = true;

	private string? _joint;

	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private double _lastFrame;

	private bool _quietEdit;

	private string _shapeShown = "";

	private double _statsAt;

	private double _textAt;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private RowDefinition BottomRow;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private AnimTimeline Timeline;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private LocomotionCanvas Graph;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBar BottomTabs;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem TimelineTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem GraphTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton LoopToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox SpeedChoice;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock TimeText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon PlayIcon;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel DetailsPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon DetailsGlyph;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock DetailsTitle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock DetailsSubtitle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SwapChainPanel Scene;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Border DrivePanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock SceneNote;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Border WelcomeCard;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel DriveStack;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatsText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBar LeftTabs;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox LibrarySearch;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView LibraryList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock LibraryEmpty;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem AnimationsTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem StylesTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox BodyChoice;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton CharacterToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton SkeletonToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton SourceToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton GridToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton RootMotionToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton FollowToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox BackdropChoice;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon DocumentGlyph;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox NameBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Ellipse DirtyDot;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button UndoButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button RedoButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private MenuFlyoutItem ExportStyleItem;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private MenuFlyoutItem ExportAnimsItem;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	internal LocomotionSnapshot? Snapshot => _snapshot;

	internal IReadOnlyDictionary<string, string> StyleClipErrors => _styleClipErrors;

	internal bool BuildingStyle => _buildingStyle;

	internal Action? Back { get; set; }

	internal Action<string>? Status { get; set; }

	internal Func<Task<IReadOnlyList<string>>>? PickAnimationFiles { get; set; }

	internal Func<Task<string?>>? PickFolder { get; set; }

	public bool IsOpen { get; private set; }

	internal AnimViewport? Scene3D => _viewport;

	internal bool EditingStyle => _editing == Editing.Style;

	internal AnimAsset Animation => _anim.Value with
	{
		Id = _animId
	};

	internal new LocomotionStyle Style => _style.Value with
	{
		Id = _styleId
	};

	internal RigAnimation? Built => _built;

	internal string BuildError => _buildError;

	internal bool Building => _building;

	internal float Time => _time;

	internal bool Playing => _playing;

	internal AnimBody Body => _viewport?.Body ?? AnimBody.Male;

	internal string? SelectedJoint => _joint;

	internal bool AnimationDirty => _anim.Dirty;

	internal bool StyleDirty => _style.Dirty;

	internal AnimSource? Source => _source;

	internal string SourceError => _sourceError;

	private void BuildAnimationDetails()
	{
		AnimAsset a = _anim.Value;
		DetailsPanel.Children.Clear();
		DetailsGlyph.Glyph = "\ue805";
		DetailsTitle.Text = a.Name;
		DetailsSubtitle.Text = SourceLabel(a) + ((_animId.Length == 0) ? (" · " + Loc.T("not saved yet")) : "");
		Add(AnimationSteps(a));
		Add(VfxFields.Section(Loc.T("Source")));
		switch (a.Kind)
		{
		case AnimSourceKind.Empty:
			Add(VfxFields.Hint(Loc.T("No source: the rest pose, shaped by key poses.")));
			Add(VfxFields.Row(Loc.T("Length (s)"), VfxFields.Number(a.EmptyDuration, (double v) =>
			{
				Edit((AnimAsset x) => x with
				{
					EmptyDuration = (float)v
				}, "empty-length");
			}, 0.05, 600.0, 0.1, 2)));
			break;
		case AnimSourceKind.Game:
			Add(VfxFields.Row(Loc.T("Game bank"), new TextBlock
			{
				Text = a.GameResource,
				TextWrapping = TextWrapping.Wrap,
				IsTextSelectionEnabled = true,
				FontSize = 12.0
			}));
			Add(VfxFields.Row(Loc.T("Animation"), new TextBlock
			{
				Text = a.GameAnimation,
				TextWrapping = TextWrapping.Wrap,
				IsTextSelectionEnabled = true
			}));
			break;
		default:
		{
			string label = Loc.T("File");
			TextBlock textBlock = new TextBlock();
			AnimSource source = _source;
			textBlock.Text = (((object)source != null) ? (System.IO.Path.GetFileName(source.File) + " · " + source.Format) : a.SourceFile);
			textBlock.TextWrapping = TextWrapping.Wrap;
			Add(VfxFields.Row(label, textBlock));
			break;
		}
		}
		AnimSource source2 = _source;
		if ((object)source2 != null)
		{
			if (source2.Clips.Length > 1)
			{
				List<string> names = source2.Clips.Select((SourceClip c) => c.Name).ToList();
				int selected = Math.Max(0, names.IndexOf(a.SourceClip));
				Add(VfxFields.Row(Loc.T("Clip"), VfxFields.Choice(names.Select((string n, int i) => Loc.F("{0} ({1:0.##} s)", n, source2.Clips[i].Duration)).ToList(), selected, (int i) =>
				{
					Edit((AnimAsset x) => x with
					{
						SourceClip = names[i]
					});
				})));
			}
			SourceClip sourceClip = source2.Clips.FirstOrDefault((SourceClip c) => c.Name == a.SourceClip) ?? source2.Clips.FirstOrDefault();
			if ((object)sourceClip != null)
			{
				Add(VfxFields.Hint(Loc.F("{0} bones · {1} frames at {2:0.##} fps ({3:0.##} s) · rig: {4}", source2.Skeleton.Bones.Length, sourceClip.Frames, sourceClip.Fps, sourceClip.Duration, AnimRetarget.IsGameRig(source2.Skeleton) ? Loc.T("the game's own") : BoneMapping.Convention(source2.Skeleton))));
			}
			string[] notes = source2.Notes;
			foreach (string text in notes)
			{
				Add(VfxFields.Hint(text));
			}
		}
		else if (_sourceError.Length > 0)
		{
			Add(Warning(Loc.F("The source could not be read: {0}", _sourceError)));
		}
		else if (a.Kind != AnimSourceKind.Empty)
		{
			Add(VfxFields.Hint(Loc.T("Reading the source…")));
		}
		RigAnimation built = _built;
		if (built != null)
		{
			string[] notes = built.Notes;
			foreach (string text2 in notes)
			{
				Add(VfxFields.Hint(text2));
			}
		}
		if (_buildError.Length > 0)
		{
			Add(Warning(_buildError));
		}
		AnimSettings settings = a.Settings;
		Add(VfxFields.Section(Loc.T("Clip")));
		Add(VfxFields.Row(Loc.T("Frame rate"), VfxFields.Number(settings.Fps, (double v) =>
		{
			Settings((AnimSettings x) => x with
			{
				Fps = (float)v
			}, "fps");
		}, 1.0, 240.0, 1.0, 1), Loc.T("Frames per second of the exported animation (30 is the game's usual rate).")));
		Add(VfxFields.Row(Loc.T("Trim start (s)"), VfxFields.Number(settings.TrimStart, (double v) =>
		{
			Settings((AnimSettings x) => x with
			{
				TrimStart = (float)v
			}, "trim-start");
		}, 0.0, 600.0, 0.033), Loc.T("Seconds cut from the start of the source.")));
		Add(VfxFields.Row(Loc.T("Trim end (s)"), VfxFields.Number(settings.TrimEnd, (double v) =>
		{
			Settings((AnimSettings x) => x with
			{
				TrimEnd = (float)v
			}, "trim-end");
		}, 0.0, 600.0, 0.033), Loc.T("Seconds cut from the end of the source.")));
		Add(VfxFields.Row(Loc.T("Speed"), VfxFields.Number(settings.Speed, (double v) =>
		{
			Settings((AnimSettings x) => x with
			{
				Speed = (float)v
			}, "speed");
		}, 0.05, 20.0, 0.05, 2), Loc.T("2 plays twice as fast (the animation gets shorter).")));
		Add(VfxFields.Row(Loc.T("Heading (°)"), VfxFields.Number(settings.HeadingDegrees, (double v) =>
		{
			Settings((AnimSettings x) => x with
			{
				HeadingDegrees = (float)v
			}, "heading");
		}, -180.0, 180.0, 5.0, 1), Loc.T("Turns the source about the vertical before it is carried onto the character (when it walks the wrong way).")));
		Add(VfxFields.Check(Loc.T("Loops"), settings.Loop, (bool on) =>
		{
			Settings((AnimSettings x) => x with
			{
				Loop = on
			}, "");
		}, Loc.T("A cycle (walk, idle): its last frame meets its first.")));
		if (settings.Loop)
		{
			Add(VfxFields.Row(Loc.T("Loop blend (s)"), VfxFields.Number(settings.LoopBlendSeconds, (double v) =>
			{
				Settings((AnimSettings x) => x with
				{
					LoopBlendSeconds = (float)v
				}, "loop-blend");
			}, 0.0, 10.0, 0.05, 2), Loc.T("Blends the end into the start over these seconds, to hide a jump at the loop.")));
		}
		Add(VfxFields.Check(Loc.T("In place"), settings.InPlace, (bool on) =>
		{
			Settings((AnimSettings x) => x with
			{
				InPlace = on
			}, "");
		}, Loc.T("Removes the forward travel of the hips (Open77 moves the player itself: locomotion clips should be in place).")));
		Add(VfxFields.Check(Loc.T("Mirror"), settings.Mirror, (bool on) =>
		{
			Settings((AnimSettings x) => x with
			{
				Mirror = on
			}, "");
		}, Loc.T("Left becomes right.")));
		Add(VfxFields.Check(Loc.T("Feet on the ground"), settings.Ground, (bool on) =>
		{
			Settings((AnimSettings x) => x with
			{
				Ground = on
			}, "");
		}, Loc.T("Lifts or lowers the clip so that its lowest heel or toe touches the ground.")));
		Add(VfxFields.Check(Loc.T("Hips travel"), settings.HipTravel, (bool on) =>
		{
			Settings((AnimSettings x) => x with
			{
				HipTravel = on
			}, "");
		}, Loc.T("The hips follow the source's movement (off: they keep the rig's height, only turning).")));
		AnimSource source3 = _source;
		if ((object)source3 != null && !AnimRetarget.IsGameRig(source3.Skeleton))
		{
			BuildMapping(a, source3.Skeleton);
		}
		BuildKeys(a);
		Add(VfxFields.Section(Loc.T("Notes")));
		TextBox notes2 = new TextBox
		{
			Text = a.Notes,
			AcceptsReturn = true,
			TextWrapping = TextWrapping.Wrap,
			MinHeight = 60.0,
			PlaceholderText = Loc.T("Where it comes from, its license, what it is for…")
		};
		notes2.LostFocus += (object _, RoutedEventArgs _) =>
		{
			if (notes2.Text != _anim.Value.Notes)
			{
				Edit((AnimAsset x) => x with
				{
					Notes = notes2.Text
				});
			}
		};
		Add(notes2);
		Add(VfxFields.Section(Loc.T("In Open77")));
		List<LocomotionStyle> obj = ((_animId.Length == 0) ? new List<LocomotionStyle>() : PackagesWith(_animId));
		if (obj.Count == 0)
		{
			Add(VfxFields.Hint(Loc.T("Open77 plays animations from packages: put this one in a package (From this animation to Open77, above), export the package, and a server script plays it.")));
		}
		foreach (LocomotionStyle item in obj)
		{
			LocomotionClip locomotionClip = item.Graph.Clips.First((LocomotionClip c) => c.Animation == _animId);
			Add(VfxFields.Hint(Loc.F("In {0} as the clip {1}. From a server script:", item.Name, locomotionClip.Id)));
			Add(CodeBlock($"Open77.locomotion.set(playerId, '{item.Graph.Id}')\nOpen77.locomotion.playClip(playerId, '{locomotionClip.Id}', {{ speed = 1.0, blendInMs = 120, blendOutMs = 160 }})"));
		}
		void Add(UIElement e)
		{
			DetailsPanel.Children.Add(e);
		}
		void Edit(Func<AnimAsset, AnimAsset> change, string? merge = null)
		{
			QuietEdit(change, merge);
		}
		void Settings(Func<AnimSettings, AnimSettings> change, string merge)
		{
			Edit((AnimAsset x) => x with
			{
				Settings = change(x.Settings)
			}, merge);
		}
	}

	private static Border Warning(string text)
	{
		return new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, 170, 60)),
			CornerRadius = new CornerRadius(4.0),
			Padding = new Thickness(8.0, 6.0, 8.0, 6.0),
			Child = new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.0
			}
		};
	}

	private void BuildMapping(AnimAsset a, SourceSkeleton skeleton)
	{
		Dictionary<string, string> mapping = AnimBuild.Mapping(a, skeleton);
		string[] array = BoneMapping.Missing(mapping, skeleton);
		DetailsPanel.Children.Add(VfxFields.Section(Loc.T("Bone mapping")));
		DetailsPanel.Children.Add(VfxFields.Hint(Loc.F("{0} of the game's joints are driven by the source ({1}).", mapping.Count, BoneMapping.Convention(skeleton))));
		if (array.Length != 0)
		{
			DetailsPanel.Children.Add(Warning(Loc.F("Choose a source bone for: {0}.", string.Join(", ", array))));
		}
		Expander expander = new Expander
		{
			Header = Loc.F("Joints ({0} driven)", mapping.Count),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			IsExpanded = (_mappingOpen ?? (array.Length != 0))
		};
		if (expander.IsExpanded)
		{
			Fill();
		}
		expander.Expanding += (Expander _, ExpanderExpandingEventArgs _) =>
		{
			_mappingOpen = true;
			Fill();
		};
		expander.Collapsed += (Expander _, ExpanderCollapsedEventArgs _) =>
		{
			_mappingOpen = false;
		};
		DetailsPanel.Children.Add(expander);
		Dictionary<string, string> mapping2 = a.Mapping;
		if (mapping2 == null || mapping2.Count <= 0)
		{
			return;
		}
		Button button = new Button
		{
			Content = Loc.T("Back to the automatic mapping"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_anim.Edit((AnimAsset x) => x with
			{
				Mapping = null
			});
		};
		DetailsPanel.Children.Add(button);
		void Fill()
		{
			if (expander.Content == null)
			{
				expander.Content = MappingTable(mapping, skeleton);
			}
		}
	}

	private StackPanel MappingTable(Dictionary<string, string> mapping, SourceSkeleton skeleton)
	{
		List<string> bones = new List<string> { Loc.T("(not driven)") };
		bones.AddRange(skeleton.Bones.Select((SourceBone b) => b.Name));
		CyberpunkRig cyberpunkRig = CyberpunkRig.Load(Body);
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 4.0
		};
		int[] joints = cyberpunkRig.Joints;
		foreach (int num2 in joints)
		{
			string joint = cyberpunkRig.Bones[num2].Name;
			bool flag;
			switch (joint)
			{
			case "Root":
			case "Trajectory":
			case "reference_joint":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (flag)
			{
				continue;
			}
			int num3 = (mapping.TryGetValue(joint, out string value) ? bones.IndexOf(value) : 0);
			ComboBox field = VfxFields.Choice(bones, Math.Max(0, num3), (int i) =>
			{
				string value2 = ((i == 0) ? "" : bones[i]);
				_anim.Edit((AnimAsset x) =>
				{
					Dictionary<string, string> mapping2 = new Dictionary<string, string>(x.Mapping ?? new Dictionary<string, string>(), StringComparer.Ordinal) { [joint] = value2 };
					return x with
					{
						Mapping = mapping2
					};
				});
			});
			Grid grid = VfxFields.Row(joint, field);
			if (BoneMapping.Required.Contains(joint) && num3 <= 0)
			{
				grid.Background = new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, 120, 60));
			}
			stackPanel.Children.Add(grid);
		}
		return stackPanel;
	}

	private void BuildKeys(AnimAsset a)
	{
		DetailsPanel.Children.Add(VfxFields.Section(Loc.T("Key poses")));
		CyberpunkRig rig = CyberpunkRig.Load(Body);
		List<string> joints = rig.Joints.Select((int j) => rig.Bones[j].Name).Where((string n) =>
		{
			bool flag2;
			switch (n)
			{
			case "Root":
			case "Trajectory":
			case "reference_joint":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			return !flag2;
		}).ToList();
		List<string> list = new List<string> { Loc.T("(choose a joint)") };
		list.AddRange(joints.Select((string j) => (!a.Keys.Any((AnimKey animKey) => animKey.Bone == j)) ? j : (j + " ◆")));
		int val = ((_joint != null) ? (joints.IndexOf(_joint) + 1) : 0);
		DetailsPanel.Children.Add(VfxFields.Row(Loc.T("Joint"), VfxFields.Choice(list, Math.Max(0, val), (int i) =>
		{
			SelectJoint((i == 0) ? null : joints[i - 1]);
		})));
		string joint = _joint;
		if (joint == null)
		{
			DetailsPanel.Children.Add(VfxFields.Hint(Loc.T("Click a joint on the character (or choose it here) to add key poses: they turn it on top of the animation, eased from one key to the next.")));
			return;
		}
		float fps = a.Settings.Fps;
		Button button = new Button();
		button.HorizontalAlignment = HorizontalAlignment.Stretch;
		button.Content = Loc.F("Add a key at {0:0.00} s  (K)", MathF.Round(_time * fps) / fps);
		Button button2 = button;
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			AddKey(joint, MathF.Round(_time * fps) / fps);
		};
		DetailsPanel.Children.Add(button2);
		bool flag = joint == "Hips";
		List<AnimKey> list2 = (from animKey in a.Keys
			where animKey.Bone == joint
			orderby animKey.Time
			select animKey).ToList();
		if (list2.Count == 0)
		{
			DetailsPanel.Children.Add(VfxFields.Hint(Loc.T("No key on this joint yet.")));
		}
		foreach (AnimKey item in list2)
		{
			AnimKey k = item;
			StackPanel stackPanel = new StackPanel
			{
				Spacing = 4.0,
				Padding = new Thickness(8.0, 6.0, 8.0, 8.0),
				Background = VfxFields.Brush("FieldBackgroundBrush"),
				CornerRadius = new CornerRadius(4.0)
			};
			Grid grid = new Grid
			{
				ColumnSpacing = 6.0
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(new TextBlock
			{
				Text = "◆",
				Foreground = VfxFields.Brush("AccentBrush"),
				VerticalAlignment = VerticalAlignment.Center
			});
			NumberBox numberBox = VfxFields.Number(k.Time, (double v) =>
			{
				Set(k with
				{
					Time = (float)(Math.Round(v * (double)fps) / (double)fps)
				}, "key-time");
			}, 0.0, 600.0, 1f / fps);
			Grid.SetColumn(numberBox, 1);
			grid.Children.Add(numberBox);
			Button button3 = VfxFields.IconButton("\ue768", Loc.T("Go to this key"), () =>
			{
				Seek(k.Time);
			});
			Grid.SetColumn(button3, 2);
			grid.Children.Add(button3);
			Button button4 = VfxFields.IconButton("\ue74d", Loc.T("Delete this key"), () =>
			{
				_anim.Edit((AnimAsset x) => x with
				{
					Keys = x.Keys.Where((AnimKey y) => y != k).ToArray()
				});
			});
			Grid.SetColumn(button4, 3);
			grid.Children.Add(button4);
			stackPanel.Children.Add(grid);
			stackPanel.Children.Add(VfxFields.Row(Loc.T("Turn (°)"), VfxFields.Numbers(new float[3]
			{
				k.Rotation.X,
				k.Rotation.Y,
				k.Rotation.Z
			}, 3, (int c, double v) =>
			{
				Vector3 rotation = k.Rotation;
				Vector3 vector2;
				switch (c)
				{
				case 0:
				{
					Vector3 vector = rotation;
					vector.X = (float)v;
					vector2 = vector;
					break;
				}
				case 1:
				{
					Vector3 vector = rotation;
					vector.Y = (float)v;
					vector2 = vector;
					break;
				}
				default:
				{
					Vector3 vector = rotation;
					vector.Z = (float)v;
					vector2 = vector;
					break;
				}
				}
				rotation = vector2;
				Set(k with
				{
					Rotation = rotation
				}, "key-turn-" + c);
			}, -360.0, 360.0, 1.0)));
			if (flag || k.Move != Vector3.Zero)
			{
				stackPanel.Children.Add(VfxFields.Row(Loc.T("Move (m)"), VfxFields.Numbers(new float[3]
				{
					k.Move.X,
					k.Move.Y,
					k.Move.Z
				}, 3, (int c, double v) =>
				{
					Vector3 move = k.Move;
					Vector3 vector2;
					switch (c)
					{
					case 0:
					{
						Vector3 vector = move;
						vector.X = (float)v;
						vector2 = vector;
						break;
					}
					case 1:
					{
						Vector3 vector = move;
						vector.Y = (float)v;
						vector2 = vector;
						break;
					}
					default:
					{
						Vector3 vector = move;
						vector.Z = (float)v;
						vector2 = vector;
						break;
					}
					}
					move = vector2;
					Set(k with
					{
						Move = move
					}, "key-move-" + c);
				}, -5.0, 5.0, 0.01)));
			}
			DetailsPanel.Children.Add(stackPanel);
			void Set(AnimKey now, string merge)
			{
				Replace(k, now, merge);
				k = now;
			}
		}
		if (a.Keys.Length == 0)
		{
			return;
		}
		button = new Button();
		button.Content = Loc.F("Delete every key of {0}", joint);
		button.HorizontalAlignment = HorizontalAlignment.Stretch;
		Button button5 = button;
		button5.Click += (object _, RoutedEventArgs _) =>
		{
			_anim.Edit((AnimAsset x) => x with
			{
				Keys = x.Keys.Where((AnimKey y) => y.Bone != joint).ToArray()
			});
		};
		if (list2.Count > 0)
		{
			DetailsPanel.Children.Add(button5);
		}
	}

	private void Replace(AnimKey old, AnimKey now, string merge)
	{
		QuietEdit((AnimAsset x) => x with
		{
			Keys = x.Keys.Select((AnimKey y) => (!(y == old)) ? y : now).ToArray()
		}, merge);
	}

	private async void OnImportFile(object sender, RoutedEventArgs e)
	{
		bool flag = PickAnimationFiles == null;
		IReadOnlyList<string> readOnlyList = default;
		if (!flag)
		{
			readOnlyList = await PickAnimationFiles();
			flag = readOnlyList == null || readOnlyList.Count <= 0;
		}
		if (!flag)
		{
			await ImportFilesAsync(readOnlyList);
		}
	}

	internal async Task<IReadOnlyList<AnimAsset>> ImportFilesAsync(IReadOnlyList<string> files)
	{
		List<AnimAsset> all = new List<AnimAsset>();
		foreach (string file in files)
		{
			List<AnimAsset> list = all;
			list.AddRange(await ImportFileAsync(file, null, null, open: false));
		}
		if (all.Count == 0)
		{
			return all;
		}
		OpenAnimation(all[0]);
		if (all.Count <= 1)
		{
			StudioSession? session = _session;
			if (session == null || session.Animations.ListStyles().Count <= 0)
			{
				goto IL_01ba;
			}
		}
		await OfferPackage(all);
		goto IL_01ba;
		IL_01ba:
		return all;
	}

	private async Task OfferPackage(IReadOnlyList<AnimAsset> assets)
	{
		StudioSession s = _session;
		if (s == null)
		{
			return;
		}
		IReadOnlyList<LocomotionStyle> packages = s.Animations.ListStyles();
		ComboBox choice = new ComboBox
		{
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		choice.Items.Add(Loc.T("A new clip package"));
		foreach (LocomotionStyle item in packages)
		{
			choice.Items.Add(item.Name);
		}
		choice.SelectedIndex = 0;
		TextBox name = new TextBox
		{
			Text = Loc.T("My animations"),
			MaxLength = 120
		};
		choice.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			name.Visibility = ((choice.SelectedIndex != 0) ? Visibility.Collapsed : Visibility.Visible);
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 8.0,
			Width = 480.0
		};
		stackPanel.Children.Add(VfxFields.Hint(Loc.F("{0} animations are in your library. Open77 plays animations from packages: put them in one now?", assets.Count)));
		stackPanel.Children.Add(choice);
		stackPanel.Children.Add(name);
		if (await new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = Loc.T("Put them in an Open77 package"),
			Content = stackPanel,
			PrimaryButtonText = Loc.T("Add"),
			CloseButtonText = Loc.T("Not now"),
			DefaultButton = ContentDialogButton.Primary
		}.ShowAsync() != ContentDialogResult.Primary)
		{
			return;
		}
		if (choice.SelectedIndex == 0)
		{
			NewClipPackage((name.Text.Trim().Length > 0) ? name.Text.Trim() : Loc.T("My animations"), assets);
			return;
		}
		LocomotionStyle locomotionStyle = packages[choice.SelectedIndex - 1];
		LocomotionGraph graph = locomotionStyle.Graph;
		List<LocomotionClip> clips = graph.Clips.ToList();
		foreach (AnimAsset item2 in assets.Where((AnimAsset a) => clips.All((LocomotionClip c) => c.Animation != a.Id)))
		{
			clips.Add(new LocomotionClip(FreeId(clips.Select((LocomotionClip c) => c.Id), ClipIdFor(item2)), item2.Name, 1.0, item2.Id));
		}
		LocomotionStyle locomotionStyle2 = s.Animations.SaveStyle(locomotionStyle with
		{
			Graph = graph with
			{
				Clips = clips.ToArray()
			}
		});
		OpenStyle(locomotionStyle2);
		QueueAutoExport(locomotionStyle2.Id);
		Status?.Invoke(Loc.F("{0} animations added to {1}.", assets.Count, locomotionStyle2.Name));
	}

	internal async Task<IReadOnlyList<AnimAsset>> ImportFileAsync(string file, IReadOnlyList<string>? clips, string? name = null, bool open = true)
	{
		StudioSession s = _session;
		if (s == null)
		{
			return Array.Empty<AnimAsset>();
		}
		if (!AnimationImporter.CanRead(file))
		{
			Status?.Invoke(Loc.F("{0} is not an animation file NCWE reads ({1}).", System.IO.Path.GetFileName(file), string.Join(", ", AnimationImporter.Extensions)));
			return Array.Empty<AnimAsset>();
		}
		Status?.Invoke(Loc.F("Reading {0}…", System.IO.Path.GetFileName(file)));
		AnimSource animSource;
		try
		{
			animSource = await Task.Run(() => AnimationImportWorker.Read(file));
		}
		catch (Exception ex) when (!(ex is OutOfMemoryException))
		{
			Status?.Invoke(Loc.F("{0} could not be read: {1}", System.IO.Path.GetFileName(file), ex.Message));
			return Array.Empty<AnimAsset>();
		}
		if (animSource.Clips.Length == 0)
		{
			Status?.Invoke(Loc.F("{0} holds no animation (only a skeleton or a mesh).", System.IO.Path.GetFileName(file)));
			return Array.Empty<AnimAsset>();
		}
		List<SourceClip> list = ((clips != null && clips.Count > 0) ? animSource.Clips.Where((SourceClip c) => clips.Contains(c.Name)).ToList() : animSource.Clips.ToList());
		if (list.Count == 0)
		{
			Status?.Invoke(Loc.F("{0} has none of these clips: {1}.", System.IO.Path.GetFileName(file), string.Join(", ", clips)));
			return Array.Empty<AnimAsset>();
		}
		List<AnimAsset> list2 = new List<AnimAsset>();
		foreach (SourceClip item in list)
		{
			string clip = ((animSource.Clips.Length > 1) ? item.Name : "");
			string text = name ?? ((animSource.Clips.Length > 1) ? (System.IO.Path.GetFileNameWithoutExtension(file) + " " + item.Name) : System.IO.Path.GetFileNameWithoutExtension(file));
			list2.Add(s.Animations.Import(file, clip, (text.Length > 120) ? text.Substring(0, 120) : text));
		}
		if (open)
		{
			OpenAnimation(list2[0]);
		}
		string text2 = (AnimRetarget.IsGameRig(animSource.Skeleton) ? Loc.T("the game's own rig") : BoneMapping.Convention(animSource.Skeleton));
		string[] array = (AnimRetarget.IsGameRig(animSource.Skeleton) ? Array.Empty<string>() : BoneMapping.Missing(BoneMapping.Auto(animSource.Skeleton), animSource.Skeleton));
		Status?.Invoke((array.Length == 0) ? Loc.F("{0} animations imported from {1} ({2}).", list2.Count, System.IO.Path.GetFileName(file), text2) : Loc.F("{0} animations imported from {1}; choose the source bones of {2} in Bone mapping.", list2.Count, System.IO.Path.GetFileName(file), string.Join(", ", array)));
		RefreshLibrary();
		return list2;
	}

	private void OnOpenGame(object sender, RoutedEventArgs e)
	{
		PickGameAnimation();
	}

	private async Task PickGameAnimation()
	{
		GameArchiveIndex index = _index;
		if (index == null)
		{
			return;
		}
		IReadOnlyList<string> banks = await Task.Run(() => GameAnimations.Banks(index));
		TextBox search = new TextBox
		{
			PlaceholderText = Loc.T("Search the game's animation banks (walk, idle, sit, dance, gesture, man_base...)")
		};
		ListView bankList = new ListView
		{
			Height = 340.0,
			SelectionMode = ListViewSelectionMode.Single
		};
		ListView animList = new ListView
		{
			Height = 340.0,
			SelectionMode = ListViewSelectionMode.Single
		};
		TextBlock count = new TextBlock
		{
			Style = VfxFields.Res("HintStyle")
		};
		TextBox animFilter = new TextBox
		{
			PlaceholderText = Loc.T("Filter the animations")
		};
		IReadOnlyList<GameAnimations.Entry> entries = Array.Empty<GameAnimations.Entry>();
		search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Fill();
		};
		animFilter.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			FillAnimations();
		};
		bankList.SelectionChanged += async (object _, SelectionChangedEventArgs _) =>
		{
			object selectedItem = bankList.SelectedItem;
			string bank2 = selectedItem as string;
			if (bank2 != null)
			{
				animList.Items.Clear();
				try
				{
					entries = await Task.Run(() => GameAnimations.Animations(index, bank2));
				}
				catch (Exception ex) when (!(ex is OutOfMemoryException))
				{
					entries = Array.Empty<GameAnimations.Entry>();
					count.Text = ex.Message;
				}
				FillAnimations();
			}
		};
		Grid grid = new Grid
		{
			ColumnSpacing = 10.0,
			Width = 860.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0
		};
		stackPanel.Children.Add(search);
		stackPanel.Children.Add(bankList);
		stackPanel.Children.Add(count);
		StackPanel stackPanel2 = new StackPanel
		{
			Spacing = 6.0
		};
		stackPanel2.Children.Add(animFilter);
		stackPanel2.Children.Add(animList);
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel);
		grid.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel
		{
			Spacing = 8.0
		};
		stackPanel3.Children.Add(VfxFields.Hint(Loc.T("A copy of what you choose opens here: retime it, mirror it, loop it, add key poses, carry it onto the other body. Banks of man_base and woman_base play on Open77's players as they are.")));
		stackPanel3.Children.Add(grid);
		Fill();
		ContentDialog dialog = new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = Loc.T("Start from a game animation"),
			Content = stackPanel3,
			PrimaryButtonText = Loc.T("Open a copy"),
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Primary
		};
		dialog.Resources["ContentDialogMaxWidth"] = 960.0;
		bool picked = false;
		animList.DoubleTapped += (object _, DoubleTappedRoutedEventArgs _) =>
		{
			if (animList.SelectedItem is ListViewItem)
			{
				picked = true;
				dialog.Hide();
			}
		};
		if (((await dialog.ShowAsync() == ContentDialogResult.Primary) | picked) && bankList.SelectedItem is string bank && animList.SelectedItem is ListViewItem { Tag: string tag })
		{
			OpenGame(bank, tag);
		}
		void Fill()
		{
			string[] words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			List<string> list = banks.Where((string p) => words.All((string w) => p.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(500).ToList();
			bankList.Items.Clear();
			foreach (string item in list)
			{
				bankList.Items.Add(item);
			}
			count.Text = Loc.F("{0} shown of {1:N0} animation banks", list.Count, banks.Count);
		}
		void FillAnimations()
		{
			string[] words = animFilter.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			animList.Items.Clear();
			foreach (GameAnimations.Entry item2 in entries.Where((GameAnimations.Entry x) => words.All((string w) => x.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(800))
			{
				animList.Items.Add(new ListViewItem
				{
					Content = $"{item2.Name}   ({item2.Duration:0.##} s)",
					Tag = item2.Name
				});
			}
		}
	}

	internal void OpenGame(string bank, string animation)
	{
		OpenAnimation(new AnimAsset
		{
			Name = animation.Replace('_', ' '),
			Kind = AnimSourceKind.Game,
			GameResource = bank,
			GameAnimation = animation
		}, dirty: true);
		Status?.Invoke(Loc.F("A copy of {0} is open. Save it to keep it.", animation));
	}

	private async void OnExportClips(object sender, RoutedEventArgs e)
	{
		StudioSession s = _session;
		if (s == null)
		{
			return;
		}
		if (_editing == Editing.Animation && _anim.Dirty)
		{
			SaveAnimation();
		}
		IReadOnlyList<AnimAsset> readOnlyList = s.Animations.List();
		if (readOnlyList.Count == 0)
		{
			Status?.Invoke(Loc.T("Save an animation first: a clip package carries animations of your library."));
			return;
		}
		TextBox name = new TextBox
		{
			Text = Loc.T("My animations"),
			MaxLength = 120
		};
		StackPanel checks = new StackPanel
		{
			Spacing = 2.0
		};
		foreach (AnimAsset item in readOnlyList)
		{
			checks.Children.Add(new CheckBox
			{
				Content = item.Name,
				Tag = item.Id,
				IsChecked = (item.Id == _animId)
			});
		}
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 8.0,
			Width = 520.0
		};
		stackPanel.Children.Add(VfxFields.Hint(Loc.T("A clip package is what an Open77 server loads: its animations play on players when a server script asks. It stays in your library: add or remove animations later, export it again in one click.")));
		stackPanel.Children.Add(VfxFields.Row(Loc.T("Name"), name));
		stackPanel.Children.Add(VfxFields.Section(Loc.T("Animations")));
		stackPanel.Children.Add(new ScrollViewer
		{
			Content = checks,
			MaxHeight = 300.0
		});
		if (await new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = Loc.T("New clip package"),
			Content = stackPanel,
			PrimaryButtonText = Loc.T("Create"),
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Primary
		}.ShowAsync() == ContentDialogResult.Primary)
		{
			List<AnimAsset> list = (from c in checks.Children.OfType<CheckBox>()
				where c.IsChecked == true
				select s.Animations.Get((string)c.Tag)).OfType<AnimAsset>().ToList();
			if (list.Count == 0)
			{
				Status?.Invoke(Loc.T("Choose at least one animation."));
			}
			else
			{
				NewClipPackage((name.Text.Trim().Length > 0) ? name.Text.Trim() : Loc.T("My animations"), list);
			}
		}
	}

	private async void OnExportStyle(object sender, RoutedEventArgs e)
	{
		if (_editing != Editing.Style)
		{
			Status?.Invoke(Loc.T("Open a package first (Open77 packages tab), or add this animation to one (From this animation to Open77)."));
			return;
		}
		bool first = !Style.Open77.LastExport.HasValue;
		StudioSession.PackageExport packageExport = await ExportPackage(null, Style.Open77.ExportFolder.Length == 0);
		if (((object)packageExport != null) & first)
		{
			await ShowExport(packageExport);
		}
	}

	private async void OnExportAnims(object sender, RoutedEventArgs e)
	{
		StudioSession s = _session;
		if (s != null && _editing == Editing.Animation)
		{
			bool flag = PickFolder == null;
			string text = default;
			if (!flag)
			{
				text = await PickFolder();
				flag = text == null;
			}
			if (!flag)
			{
				IReadOnlyList<string> readOnlyList = await s.ExportAnimsAsync(Animation, new _003C_003Ez__ReadOnlyArray<AnimBody>(new AnimBody[2]
				{
					AnimBody.Male,
					AnimBody.Female
				}), text);
				Status?.Invoke((readOnlyList == null) ? Loc.F("Export failed: {0}", s.Error) : Loc.F("{0} written: {1}", System.IO.Path.GetFileName(readOnlyList[0]), string.Join(", ", readOnlyList)));
			}
		}
	}

	private Progress<string> Progress()
	{
		return new Progress<string>((string text) =>
		{
			Status?.Invoke(text);
		});
	}

	private async Task ShowExport(StudioSession.PackageExport export)
	{
		LocomotionPackageResult result = export.Result;
		LocomotionStyle style = Style;
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 8.0,
			Width = 580.0
		};
		stackPanel.Children.Add(VfxFields.Hint(Loc.F("{0} clips for both bodies, written to:", result.Clips)));
		UIElementCollection children = stackPanel.Children;
		TextBox textBox = new TextBox();
		string resourceDirectory = result.ResourceDirectory;
		string exampleDirectory = export.ExampleDirectory;
		textBox.Text = resourceDirectory + ((exampleDirectory != null) ? ("\n" + exampleDirectory) : "");
		textBox.IsReadOnly = true;
		textBox.AcceptsReturn = true;
		textBox.TextWrapping = TextWrapping.Wrap;
		children.Add(textBox);
		stackPanel.Children.Add(VfxFields.Section(Loc.T("Next")));
		stackPanel.Children.Add(VfxFields.Hint(Loc.F("1. If this is not your server's resources folder, copy {0} there{1}.", result.ResourceName, (export.ExampleDirectory == null) ? "" : Loc.F(" with {0}", System.IO.Path.GetFileName(export.ExampleDirectory)))));
		stackPanel.Children.Add(VfxFields.Hint(Loc.T("2. In server.jsonc: add them to resources.load, and requiredMods.enabled = true so players receive the package's archive.")));
		stackPanel.Children.Add(VfxFields.Hint(Loc.T("3. Restart the server; players restart their game once.")));
		if (export.ExampleDirectory != null)
		{
			stackPanel.Children.Add(VfxFields.Hint(style.IsClipPackage ? Loc.T("4. In game: /anims lists the clips, /anim <clip> plays one, /anim stop stops it.") : Loc.T("4. In game: walk, run, stop: the style plays; /anim <clip> plays one of its clips.")));
		}
		stackPanel.Children.Add(VfxFields.Hint(Loc.T("Next time, Export to Open77 writes it again in the same place (or turn on Export again when its animations are saved).")));
		if (await new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = Loc.T("Open77 package written"),
			Content = stackPanel,
			PrimaryButtonText = Loc.T("Show the folder"),
			CloseButtonText = Loc.T("Close")
		}.ShowAsync() == ContentDialogResult.Primary)
		{
			Process.Start(new ProcessStartInfo("explorer.exe", "\"" + System.IO.Path.GetDirectoryName(result.ResourceDirectory) + "\"")
			{
				UseShellExecute = true
			});
		}
	}

	private FrameworkElement StepRow(StepState state, string text, string? action = null, Action? act = null, FrameworkElement? extra = null)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 8.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		FontIcon fontIcon = new FontIcon();
		FontIcon fontIcon2 = fontIcon;
		fontIcon2.Glyph = state switch
		{
			StepState.Done => "\ue73e", 
			StepState.Warn => "\ue7ba", 
			_ => "\ue91f", 
		};
		fontIcon.FontSize = 13.0;
		fontIcon.VerticalAlignment = VerticalAlignment.Center;
		FontIcon fontIcon3 = fontIcon;
		fontIcon3.Foreground = state switch
		{
			StepState.Done => new SolidColorBrush(Color.FromArgb(byte.MaxValue, 110, 200, 140)), 
			StepState.Warn => new SolidColorBrush(Color.FromArgb(byte.MaxValue, byte.MaxValue, 170, 60)), 
			_ => VfxFields.Brush("TextSecondaryBrush"), 
		};
		FontIcon item = fontIcon;
		grid.Children.Add(item);
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.5
		};
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		FrameworkElement frameworkElement = extra;
		if ((object)frameworkElement == null && action != null && act != null)
		{
			Button button = new Button();
			button.Content = action;
			button.Padding = new Thickness(10.0, 3.0, 10.0, 4.0);
			button.FontSize = 12.0;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				act();
			};
			frameworkElement = button;
		}
		if ((object)frameworkElement != null)
		{
			Grid.SetColumn(frameworkElement, 2);
			grid.Children.Add(frameworkElement);
		}
		return grid;
	}

	private FrameworkElement AnimationSteps(AnimAsset a)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 7.0,
			Padding = new Thickness(10.0, 9.0, 10.0, 10.0),
			CornerRadius = new CornerRadius(6.0),
			Background = VfxFields.Brush("FieldBackgroundBrush")
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = Loc.T("From this animation to Open77"),
			FontWeight = VfxFields.SemiBold
		});
		if (a.Kind == AnimSourceKind.Empty)
		{
			stackPanel.Children.Add(StepRow(StepState.Done, Loc.T("Made from key poses on the rest pose.")));
		}
		else
		{
			AnimSource source = _source;
			if ((object)source != null)
			{
				bool flag = AnimRetarget.IsGameRig(source.Skeleton);
				stackPanel.Children.Add(StepRow(StepState.Done, flag ? Loc.T("Source read: the game's own skeleton.") : Loc.F("Source read: a {0} skeleton.", BoneMapping.Convention(source.Skeleton))));
				if (!flag)
				{
					string[] array = BoneMapping.Missing(AnimBuild.Mapping(a, source.Skeleton), source.Skeleton);
					stackPanel.Children.Add((array.Length == 0) ? StepRow(StepState.Done, Loc.T("Its bones are mapped onto the game's joints.")) : StepRow(StepState.Warn, Loc.F("Choose the source bones of {0} in Bone mapping below.", string.Join(", ", array))));
				}
			}
			else if (_sourceError.Length > 0)
			{
				stackPanel.Children.Add(StepRow(StepState.Warn, Loc.F("The source could not be read: {0}", _sourceError)));
			}
			else
			{
				stackPanel.Children.Add(StepRow(StepState.Todo, Loc.T("Reading the source…")));
			}
		}
		AnimSettings settings = a.Settings;
		bool flag2 = settings.Loop && settings.InPlace;
		bool flag3 = !settings.Loop;
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 4.0
		};
		ToggleButton toggleButton = new ToggleButton
		{
			Content = Loc.T("Cycle"),
			IsChecked = flag2,
			Padding = new Thickness(9.0, 3.0, 9.0, 4.0),
			FontSize = 12.0
		};
		ToolTipService.SetToolTip(toggleButton, Loc.T("Walk, run, idle: loops, in place (Open77 moves the player)."));
		toggleButton.Click += (object _, RoutedEventArgs _) =>
		{
			_anim.Edit((AnimAsset x) => x with
			{
				Settings = x.Settings with
				{
					Loop = true,
					InPlace = true
				}
			});
		};
		ToggleButton toggleButton2 = new ToggleButton
		{
			Content = Loc.T("One-shot"),
			IsChecked = flag3,
			Padding = new Thickness(9.0, 3.0, 9.0, 4.0),
			FontSize = 12.0
		};
		ToolTipService.SetToolTip(toggleButton2, Loc.T("Emote, gesture, dance: plays once, then the game's animation comes back."));
		toggleButton2.Click += (object _, RoutedEventArgs _) =>
		{
			_anim.Edit((AnimAsset x) => x with
			{
				Settings = x.Settings with
				{
					Loop = false,
					InPlace = true
				}
			});
		};
		stackPanel2.Children.Add(toggleButton);
		stackPanel2.Children.Add(toggleButton2);
		UIElementCollection children = stackPanel.Children;
		bool state = !(flag2 | flag3);
		string text;
		if (flag2)
		{
			text = Loc.T("A cycle (loops, in place).");
		}
		else
		{
			text = (flag3 ? Loc.T("A one-shot clip.") : Loc.T("What kind of clip is it?"));
		}
		children.Add(StepRow(state ? StepState.Todo : StepState.Done, text, null, null, stackPanel2));
		stackPanel.Children.Add((_animId.Length > 0 && !_anim.Dirty) ? StepRow(StepState.Done, Loc.T("Saved in your animation library.")) : StepRow(StepState.Todo, Loc.T("Not saved in your library yet."), Loc.T("Save"), () =>
		{
			SaveAnimation();
		}));
		List<LocomotionStyle> list = ((_animId.Length == 0) ? new List<LocomotionStyle>() : PackagesWith(_animId));
		DropDownButton extra = new DropDownButton
		{
			Content = Loc.T("Add to a package"),
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0),
			FontSize = 12.0,
			Flyout = PackageMenu()
		};
		stackPanel.Children.Add((list.Count == 0) ? StepRow(StepState.Todo, Loc.T("Not in an Open77 package yet: a package is what an Open77 server loads."), null, null, extra) : StepRow(StepState.Done, Loc.F("In {0}.", string.Join(", ", list.Select((LocomotionStyle p) => p.Name))), null, null, extra));
		foreach (LocomotionStyle item in list)
		{
			LocomotionStyle package = item;
			var (state2, text2) = ExportState(package);
			stackPanel.Children.Add(StepRow(state2, text2, (state2 == StepState.Done) ? Loc.T("Open") : Loc.T("Export"), () =>
			{
				if (state2 == StepState.Done)
				{
					OpenStyle(package);
				}
				else
				{
					ExportPackage(package.Id, package.Open77.ExportFolder.Length == 0);
				}
			}));
		}
		return stackPanel;
	}

	private List<LocomotionStyle> PackagesWith(string animationId)
	{
		return _session?.Animations.ListStyles().Where((LocomotionStyle p) => p.Graph.Clips.Any((LocomotionClip c) => c.Animation == animationId)).ToList() ?? new List<LocomotionStyle>();
	}

	private (StepState State, string Text) ExportState(LocomotionStyle package)
	{
		if (_session == null)
		{
			return (State: StepState.Todo, Text: "");
		}
		DateTimeOffset? lastExport = package.Open77.LastExport;
		if (lastExport.HasValue)
		{
			DateTimeOffset valueOrDefault = lastExport.GetValueOrDefault();
			bool flag = package.Open77.LastStamp == package.Stamp(_session.Animations.Get);
			string text = Ago(valueOrDefault);
			if (!flag)
			{
				return (State: StepState.Warn, Text: Loc.F("{0}: exported {1}, changed since: export it again.", package.Name, text));
			}
			return (State: StepState.Done, Text: Loc.F("{0}: exported {1}, up to date.", package.Name, text));
		}
		return (State: StepState.Todo, Text: Loc.F("{0}: not exported yet.", package.Name));
	}

	private static string Ago(DateTimeOffset when)
	{
		TimeSpan timeSpan = DateTimeOffset.UtcNow - when;
		if (!(timeSpan.TotalMinutes < 1.0))
		{
			if (!(timeSpan.TotalHours < 1.0))
			{
				if (!(timeSpan.TotalDays < 1.0))
				{
					return when.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
				}
				return Loc.F("{0} h ago", (int)timeSpan.TotalHours);
			}
			return Loc.F("{0} min ago", (int)timeSpan.TotalMinutes);
		}
		return Loc.T("just now");
	}

	private MenuFlyout PackageMenu()
	{
		MenuFlyout menu = new MenuFlyout
		{
			Placement = FlyoutPlacementMode.BottomEdgeAlignedRight
		};
		menu.Opening += (object? _, object _) =>
		{
			menu.Items.Clear();
			foreach (LocomotionStyle item in _session?.Animations.ListStyles() ?? Array.Empty<LocomotionStyle>())
			{
				LocomotionStyle package = item;
				MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
				{
					Text = item.Name,
					Icon = new FontIcon
					{
						Glyph = (item.IsClipPackage ? "\ue8f1" : "\ue9e9")
					},
					IsEnabled = item.Graph.Clips.All((LocomotionClip c) => c.Animation != _animId)
				};
				menuFlyoutItem.Click += (object obj, RoutedEventArgs e) =>
				{
					AddToPackage(package);
				};
				menu.Items.Add(menuFlyoutItem);
			}
			if (menu.Items.Count > 0)
			{
				menu.Items.Add(new MenuFlyoutSeparator());
			}
			MenuFlyoutItem menuFlyoutItem2 = new MenuFlyoutItem
			{
				Text = Loc.T("New clip package…"),
				Icon = new FontIcon
				{
					Glyph = "\ue710"
				}
			};
			menuFlyoutItem2.Click += async (object obj, RoutedEventArgs e) =>
			{
				string text = await AskName(Loc.T("New clip package"), Loc.T("My animations"));
				if (text != null)
				{
					NewClipPackage(text, new _003C_003Ez__ReadOnlySingleElementList<AnimAsset>(Animation));
				}
			};
			menu.Items.Add(menuFlyoutItem2);
		};
		return menu;
	}

	private void AddToPackage(LocomotionStyle package)
	{
		StudioSession session = _session;
		if (session == null)
		{
			return;
		}
		if (_animId.Length == 0 || _anim.Dirty)
		{
			SaveAnimation();
		}
		AnimAsset animAsset = session.Animations.Get(_animId);
		if ((object)animAsset != null)
		{
			LocomotionGraph graph = package.Graph;
			string text = FreeId(graph.Clips.Select((LocomotionClip c) => c.Id), ClipIdFor(animAsset));
			AnimLibrary animations = session.Animations;
			LocomotionStyle locomotionStyle = package with { };
			LocomotionGraph locomotionGraph = graph with { };
			LocomotionClip[] clips = graph.Clips;
			int num = 0;
			LocomotionClip[] array = new LocomotionClip[1 + clips.Length];
			ReadOnlySpan<LocomotionClip> readOnlySpan = new ReadOnlySpan<LocomotionClip>(clips);
			readOnlySpan.CopyTo(new Span<LocomotionClip>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = new LocomotionClip(text, animAsset.Name, 1.0, animAsset.Id);
			locomotionGraph.Clips = array;
			locomotionStyle.Graph = locomotionGraph;
			LocomotionStyle locomotionStyle2 = animations.SaveStyle(locomotionStyle);
			if (locomotionStyle2.Id == _styleId)
			{
				_style.Replace(locomotionStyle2 with { }, dirty: false);
				BuildStyleClips();
			}
			Status?.Invoke(Loc.F("{0} added to {1} as the clip {2}.", animAsset.Name, locomotionStyle2.Name, text));
			QueueAutoExport(locomotionStyle2.Id);
			Refresh(force: true);
		}
	}

	private static string ClipIdFor(AnimAsset asset)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = asset.Name.ToLowerInvariant();
		foreach (char c in text)
		{
			if (char.IsAsciiLetterOrDigit(c))
			{
				stringBuilder.Append(c);
			}
			else if (stringBuilder.Length > 0)
			{
				if (stringBuilder[stringBuilder.Length - 1] != '_')
				{
					stringBuilder.Append('_');
				}
			}
			if (stringBuilder.Length >= 40)
			{
				break;
			}
		}
		string text2 = stringBuilder.ToString().Trim('_');
		if (text2.Length == 0)
		{
			return asset.ClipId;
		}
		if (!char.IsAsciiLetter(text2[0]))
		{
			return "a_" + text2;
		}
		return text2;
	}

	internal LocomotionStyle? NewClipPackage(string name, IReadOnlyList<AnimAsset> assets)
	{
		StudioSession session = _session;
		if (session == null)
		{
			return null;
		}
		List<LocomotionClip> list = new List<LocomotionClip>();
		foreach (AnimAsset asset in assets)
		{
			AnimAsset animAsset = asset;
			if (animAsset.Id.Length == 0 || (animAsset.Id == _animId && _anim.Dirty))
			{
				animAsset = SaveAnimation() ?? animAsset;
			}
			if (animAsset.Id.Length != 0)
			{
				list.Add(new LocomotionClip(FreeId(list.Select((LocomotionClip c) => c.Id), ClipIdFor(animAsset)), animAsset.Name, 1.0, animAsset.Id));
			}
		}
		string id = FreeStyleId(name);
		LocomotionStyle locomotionStyle = session.Animations.SaveStyle(new LocomotionStyle
		{
			Graph = LocomotionGraph.ClipsOnly(id, name, list)
		});
		OpenStyle(locomotionStyle);
		Status?.Invoke(Loc.F("Clip package {0} made with {1} animations. Choose where it goes (Open77 card), then export it.", name, list.Count));
		return locomotionStyle;
	}

	private void OnNewClipPackage(object sender, RoutedEventArgs e)
	{
		NewClipPackageAsk();
	}

	private async Task NewClipPackageAsk()
	{
		string text = await AskName(Loc.T("New clip package"), Loc.T("My animations"));
		if (text != null)
		{
			AnimAsset[] assets = ((_editing != Editing.Animation || (_animId.Length <= 0 && _anim.Value.Kind == AnimSourceKind.Empty)) ? Array.Empty<AnimAsset>() : new AnimAsset[1] { Animation });
			NewClipPackage(text, assets);
		}
	}

	private async Task<string?> AskName(string title, string suggestion)
	{
		TextBox box = new TextBox
		{
			Text = suggestion,
			MaxLength = 120,
			SelectionStart = 0,
			SelectionLength = suggestion.Length
		};
		return (await new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = title,
			Content = box,
			PrimaryButtonText = Loc.T("Create"),
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Primary
		}.ShowAsync() == ContentDialogResult.Primary && box.Text.Trim().Length > 0) ? box.Text.Trim() : null;
	}

	private FrameworkElement PackageCard()
	{
		LocomotionStyle style = Style;
		LocomotionStyle locomotionStyle = ((_styleId.Length <= 0) ? null : _session?.Animations.GetStyle(_styleId));
		Open77Target target = locomotionStyle?.Open77 ?? style.Open77;
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 8.0,
			Padding = new Thickness(10.0, 9.0, 10.0, 10.0),
			CornerRadius = new CornerRadius(6.0),
			Background = VfxFields.Brush("FieldBackgroundBrush")
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = Loc.T("Open77"),
			FontWeight = VfxFields.SemiBold
		});
		stackPanel.Children.Add(VfxFields.Hint(style.IsClipPackage ? Loc.F("The resource {0}: a server script gives it to a player (Open77.locomotion.set), then plays its clips (playClip).", style.ResourceName) : Loc.F("The resource {0}: a server script gives this style to a player (Open77.locomotion.set); its states then play as the player moves.", style.ResourceName)));
		Grid grid = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(new TextBlock
		{
			Text = Loc.T("Goes to"),
			Style = VfxFields.Res("PropLabelStyle"),
			VerticalAlignment = VerticalAlignment.Center
		});
		TextBlock textBlock = new TextBlock
		{
			Text = ((target.ExportFolder.Length > 0) ? target.ExportFolder : Loc.T("No folder chosen yet.")),
			TextTrimming = TextTrimming.CharacterEllipsis,
			FontSize = 12.0,
			VerticalAlignment = VerticalAlignment.Center,
			Foreground = ((target.ExportFolder.Length > 0) ? VfxFields.Brush("TextPrimaryBrush") : VfxFields.Brush("TextSecondaryBrush"))
		};
		if (target.ExportFolder.Length > 0)
		{
			ToolTipService.SetToolTip(textBlock, target.ExportFolder);
		}
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		Button button = new Button
		{
			Content = Loc.T("Choose…"),
			FontSize = 12.0,
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0)
		};
		ToolTipService.SetToolTip(button, Loc.T("Your Open77 server's resources folder is a good place: the package is then installed there at each export."));
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			bool flag = PickFolder != null;
			string folder = default;
			if (flag)
			{
				folder = await PickFolder();
				flag = folder != null;
			}
			if (flag)
			{
				SetTarget((Open77Target t) => t with
				{
					ExportFolder = folder
				});
			}
		};
		Grid.SetColumn(button, 2);
		grid.Children.Add(button);
		stackPanel.Children.Add(grid);
		if ((object)locomotionStyle != null)
		{
			var (state, text) = ExportState(locomotionStyle);
			stackPanel.Children.Add(StepRow(state, text));
		}
		Grid grid2 = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Button button2 = new Button
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Style = (Style)Application.Current.Resources["AccentButtonStyle"]
		};
		button2.Content = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 7.0,
			Children = 
			{
				(UIElement)new FontIcon
				{
					Glyph = "\uede1",
					FontSize = 13.0
				},
				(UIElement)new TextBlock
				{
					Text = Loc.T("Export to Open77")
				}
			}
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			ExportPackage(null, target.ExportFolder.Length == 0);
		};
		grid2.Children.Add(button2);
		Button button3 = VfxFields.IconButton("\ue838", Loc.T("Show the folder"), () =>
		{
			string text2 = ((target.LastResourceDirectory.Length > 0 && Directory.Exists(target.LastResourceDirectory)) ? System.IO.Path.GetDirectoryName(target.LastResourceDirectory) : target.ExportFolder);
			if (Directory.Exists(text2))
			{
				Process.Start(new ProcessStartInfo("explorer.exe", "\"" + text2 + "\"")
				{
					UseShellExecute = true
				});
			}
		}, 14.0);
		Grid.SetColumn(button3, 1);
		grid2.Children.Add(button3);
		stackPanel.Children.Add(grid2);
		stackPanel.Children.Add(VfxFields.Check(Loc.T("Export again when its animations are saved"), target.AutoExport, (bool on) =>
		{
			SetTarget((Open77Target t) => t with
			{
				AutoExport = on
			});
		}, Loc.T("Saving an animation of this package (or the package) writes the package again, in the background.")));
		stackPanel.Children.Add(VfxFields.Check(Loc.T("Write an example gameplay resource beside it"), target.WriteExample, (bool on) =>
		{
			SetTarget((Open77Target t) => t with
			{
				WriteExample = on
			});
		}, Loc.F("{0}: gives the package to every player and plays its clips with /anim <clip>. Written once, then yours (only its clip list is rewritten).", Open77Examples.ExampleResourceName(style.Graph.Id))));
		List<Open77Examples.Clip> clips = style.Graph.Clips.Select((LocomotionClip c) => new Open77Examples.Clip(c.Id, c.Name, _styleClips.TryGetValue(c.Id, out (string, RigAnimation) value) ? ((double)value.Item2.Duration) : c.Duration)).ToList();
		StackPanel stackPanel2 = new StackPanel
		{
			Spacing = 6.0
		};
		stackPanel2.Children.Add(VfxFields.Hint(Loc.F("1. Export into your server's resources folder (or copy {0} and {1} there).", style.ResourceName, Open77Examples.ExampleResourceName(style.Graph.Id))));
		stackPanel2.Children.Add(VfxFields.Hint(Loc.T("2. In server.jsonc: add both to resources.load, and requiredMods.enabled = true so players receive the package's archive.")));
		stackPanel2.Children.Add(VfxFields.Hint(Loc.T("3. Restart the server; players restart their game once (new game files are read at start).")));
		stackPanel2.Children.Add(VfxFields.Hint(style.IsClipPackage ? Loc.T("4. In game: /anims lists the clips, /anim <clip> plays one, /anim stop stops it.") : Loc.T("4. In game: walk, run, stop: the style plays; /anim <clip> plays one of its clips.")));
		stackPanel.Children.Add(new Expander
		{
			Header = Loc.T("Install on an Open77 server"),
			Content = stackPanel2,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch
		});
		stackPanel.Children.Add(new Expander
		{
			Header = Loc.T("Lua: play it from a script"),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			Content = CodeBlock(Open77Examples.Manifest(Open77Examples.ExampleResourceName(style.Graph.Id), style.ResourceName) + "\n\n" + Open77Examples.ServerSnippet(style.Graph.Id, clips, style.IsClipPackage))
		});
		return stackPanel;
	}

	private static FrameworkElement CodeBlock(string code)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 4.0,
			Children = { (UIElement)new TextBox
			{
				Text = code,
				IsReadOnly = true,
				AcceptsReturn = true,
				TextWrapping = TextWrapping.NoWrap,
				FontSize = 11.5,
				FontFamily = (FontFamily)Application.Current.Resources["MonoFont"]
			} }
		};
		Button copy = new Button
		{
			Content = Loc.T("Copy"),
			HorizontalAlignment = HorizontalAlignment.Right,
			FontSize = 12.0,
			Padding = new Thickness(10.0, 3.0, 10.0, 4.0)
		};
		copy.Click += (object _, RoutedEventArgs _) =>
		{
			DataPackage dataPackage = new DataPackage();
			dataPackage.SetText(code);
			Clipboard.SetContent(dataPackage);
			copy.Content = Loc.T("Copied");
		};
		stackPanel.Children.Add(copy);
		return stackPanel;
	}

	private void SetTarget(Func<Open77Target, Open77Target> change)
	{
		StudioSession session = _session;
		if (session != null)
		{
			if (_styleId.Length == 0 || _style.Dirty)
			{
				SaveStyle();
			}
			LocomotionStyle style = session.Animations.GetStyle(_styleId);
			if ((object)style != null)
			{
				LocomotionStyle locomotionStyle = session.Animations.SaveStyle(style with
				{
					Open77 = change(style.Open77)
				});
				_style.Replace(locomotionStyle with { }, dirty: false);
				Refresh(force: true);
			}
		}
	}

	internal async Task<StudioSession.PackageExport?> ExportPackage(string? styleId, bool chooseFolder)
	{
		StudioSession s = _session;
		if (s == null)
		{
			return null;
		}
		if (styleId == null)
		{
			string[] array = _style.Value.Graph.Validate();
			if (array.Length != 0)
			{
				Status?.Invoke(Loc.F("The package is not valid yet: {0}", array[0]));
				return null;
			}
			if (_style.Value.Graph.Clips.Length == 0)
			{
				Status?.Invoke(Loc.T("Add at least one animation to the package."));
				return null;
			}
			SaveStyle();
			styleId = _styleId;
		}
		string folder = null;
		if (chooseFolder)
		{
			bool flag = PickFolder == null;
			string text = default;
			if (!flag)
			{
				text = await PickFolder();
				flag = text == null;
			}
			if (flag)
			{
				return null;
			}
			folder = text;
		}
		StudioSession.PackageExport packageExport = await s.ExportPackageAsync(styleId, folder, new Progress<string>((string obj) =>
		{
			Status?.Invoke(obj);
		}));
		if ((object)packageExport == null)
		{
			Status?.Invoke(Loc.F("Export failed: {0}", s.Error));
			return null;
		}
		if (styleId == _styleId)
		{
			LocomotionStyle style = s.Animations.GetStyle(styleId);
			if ((object)style != null)
			{
				_style.Replace(style with { }, dirty: false);
			}
		}
		Refresh(force: true);
		RefreshLibrary();
		return packageExport;
	}

	private void QueueAutoExport(string styleId)
	{
		LocomotionStyle locomotionStyle = _session?.Animations.GetStyle(styleId);
		if ((object)locomotionStyle == null)
		{
			return;
		}
		Open77Target open = locomotionStyle.Open77;
		if ((object)open == null || !open.AutoExport)
		{
			return;
		}
		string exportFolder = open.ExportFolder;
		if (exportFolder != null && exportFolder.Length > 0)
		{
			if (!_autoExports.Contains(styleId))
			{
				_autoExports.Add(styleId);
			}
			RunAutoExports();
		}
	}

	private void QueueAutoExportsFor(string animationId)
	{
		foreach (LocomotionStyle item in PackagesWith(animationId))
		{
			QueueAutoExport(item.Id);
		}
	}

	private async Task RunAutoExports()
	{
		if (_autoExporting)
		{
			return;
		}
		StudioSession s = _session;
		if (s == null)
		{
			return;
		}
		_autoExporting = true;
		try
		{
			while (_autoExports.Count > 0)
			{
				while (s.Busy)
				{
					await Task.Delay(500);
				}
				string text = _autoExports[0];
				_autoExports.RemoveAt(0);
				LocomotionStyle style = s.Animations.GetStyle(text);
				if ((object)style != null && !(style.Open77.LastStamp == style.Stamp(s.Animations.Get)))
				{
					Status?.Invoke(Loc.F("Exporting {0} again (its animations changed)…", style.Name));
					await ExportPackage(text, chooseFolder: false);
				}
			}
		}
		finally
		{
			_autoExporting = false;
		}
	}

	internal void PreviewClip(string clip)
	{
		if (!_styleClips.ContainsKey(clip))
		{
			Status?.Invoke(Loc.T("Building…"));
			return;
		}
		_previewClip = (clip, 0f);
		SetPlaying(playing: true);
	}

	private bool StepPreviewClip(AnimViewport v, float dt)
	{
		(string, float)? previewClip = _previewClip;
		if (previewClip.HasValue)
		{
			(string, float) valueOrDefault = previewClip.GetValueOrDefault();
			if (_styleClips.TryGetValue(valueOrDefault.Item1, out (string, RigAnimation) value))
			{
				float num = valueOrDefault.Item2 + (_playing ? (dt * _speed) : 0f);
				if (num > value.Item2.Duration)
				{
					_previewClip = null;
					return false;
				}
				_previewClip = (valueOrDefault.Item1, num);
				v.Mix = new _003C_003Ez__ReadOnlySingleElementList<(RigAnimation, float, float)>((value.Item2, num, 1f));
				if (TextDue())
				{
					TimeText.Text = Loc.F("clip {0} · {1:0.00} s / {2:0.00} s", valueOrDefault.Item1, num, value.Item2.Duration);
				}
				return true;
			}
		}
		_previewClip = null;
		return false;
	}

	private void OnStyleChanged()
	{
		ResetMachine();
		BuildStyleClips();
		Refresh();
	}

	private void RefreshStyle(bool force)
	{
		LocomotionGraph graph = _style.Value.Graph;
		string text = graph.ToJson() + "|" + _graphSelection;
		if (force || text != _graphDrawn)
		{
			Graph.Show(graph, _graphSelection, _snapshot?.State);
			_graphDrawn = text;
		}
		if ((force || !_shownStyleMode || _shownStyle != _style.Revision) && (force || !EditingDetails()))
		{
			BuildStyleDetails();
			BuildDrivePanel();
			_shownStyle = _style.Revision;
		}
		_shownStyleMode = true;
		RefreshNote();
	}

	private string StyleNote()
	{
		LocomotionGraph graph = _style.Value.Graph;
		(string, float)? previewClip = _previewClip;
		if (previewClip.HasValue)
		{
			return "";
		}
		if (Style.IsClipPackage)
		{
			if (graph.Clips.Length != 0)
			{
				if (!_buildingStyle || _styleClips.Count != 0)
				{
					return Loc.T("A clip package: between clips the game's own movement plays (the rest pose here). Play a clip with the buttons at the top right.");
				}
				return Loc.T("Building the package's animations…");
			}
			return Loc.T("This package has no clip yet: add animations of your library (Clips, on the right).");
		}
		if (graph.Clips.Length == 0)
		{
			return Loc.T("This style has no clip yet: add animations of your library in Clips (details on the right), then give them to its states.");
		}
		LocomotionSnapshot snapshot = _snapshot;
		if ((object)snapshot != null)
		{
			LocomotionSample[] samples = snapshot.Samples;
			if (samples != null && samples.Length == 0 && snapshot.NativeWeight > 0.5)
			{
				return Loc.T("This state plays the game's own movement (shown here as the rest pose).");
			}
		}
		if (!_buildingStyle || _styleClips.Count != 0)
		{
			return "";
		}
		return Loc.T("Building the style's animations…");
	}

	private void ResetMachine()
	{
		LocomotionGraph graph = _style.Value.Graph;
		if (graph.Validate().Length != 0)
		{
			_machine = null;
			_snapshot = null;
			return;
		}
		_machine = new LocomotionMachine(graph);
		LocomotionParameter[] parameters = graph.Parameters;
		foreach (LocomotionParameter locomotionParameter in parameters)
		{
			if (!_inputs.ContainsKey(locomotionParameter.Name))
			{
				_inputs[locomotionParameter.Name] = locomotionParameter.Default;
			}
			if (locomotionParameter.Type != "float")
			{
				_inputs[locomotionParameter.Name] = ((_inputs[locomotionParameter.Name] >= 0.5) ? 1 : 0);
			}
		}
		foreach (string item in _inputs.Keys.Where((string k) => graph.Parameters.All((LocomotionParameter p) => p.Name != k)).ToList())
		{
			_inputs.Remove(item);
		}
		_snapshot = _machine.Snapshot();
	}

	private void StepStyle(AnimViewport v, float dt)
	{
		v.Animation = null;
		v.SourceSkeleton = null;
		if (StepPreviewClip(v, dt))
		{
			return;
		}
		LocomotionMachine machine = _machine;
		if (machine == null)
		{
			v.Mix = Array.Empty<(RigAnimation, float, float)>();
			return;
		}
		Dictionary<string, double> dictionary = new Dictionary<string, double>(_inputs);
		foreach (string trigger in _triggers)
		{
			dictionary[trigger] = 1.0;
		}
		_triggers.Clear();
		try
		{
			_snapshot = machine.Step(_playing ? (dt * _speed) : 0f, dictionary);
		}
		catch (ArgumentException)
		{
			_snapshot = machine.Snapshot();
		}
		if (_clipLookupFor != _styleClipsRevision)
		{
			_clipLookup = _styleClips.ToDictionary((KeyValuePair<string, (string Key, RigAnimation Animation)> c) => c.Key, (KeyValuePair<string, (string Key, RigAnimation Animation)> c) => c.Value.Animation);
			_clipLookupFor = _styleClipsRevision;
		}
		v.Mix = LocomotionPreview.Mix(_snapshot, _clipLookup);
		Graph.SetPlaying(_snapshot.State);
		if (TextDue())
		{
			TimeText.Text = Loc.F("{0} · phase {1:0.00}", _snapshot.State, _snapshot.Phase);
		}
	}

	private void BuildStyleClips()
	{
		StudioSession s = _session;
		if (s == null)
		{
			return;
		}
		LocomotionGraph graph = _style.Value.Graph;
		AnimBody body = Body;
		List<(string Clip, AnimAsset Asset, string Key)> wanted = new List<(string, AnimAsset, string)>();
		_styleClipErrors.Clear();
		LocomotionClip[] clips = graph.Clips;
		foreach (LocomotionClip locomotionClip in clips)
		{
			AnimAsset animAsset = s.Animations.Get(locomotionClip.Animation);
			if ((object)animAsset == null)
			{
				_styleClipErrors[locomotionClip.Id] = Loc.T("Its animation is not in the library.");
				_styleClips.Remove(locomotionClip.Id);
				continue;
			}
			string text = animAsset.ToJson() + "|" + body;
			if (!_styleClips.TryGetValue(locomotionClip.Id, out (string, RigAnimation) value) || !(value.Item1 == text))
			{
				wanted.Add((locomotionClip.Id, animAsset, text));
			}
		}
		foreach (string item2 in _styleClips.Keys.Where((string k) => graph.Clips.All((LocomotionClip c) => c.Id != k)).ToList())
		{
			_styleClips.Remove(item2);
		}
		_styleClipsRevision++;
		if (wanted.Count == 0)
		{
			_buildingStyle = false;
			return;
		}
		int generation = ++_styleBuildGeneration;
		_buildingStyle = true;
		Task.Run(() => wanted.Select(((string Clip, AnimAsset Asset, string Key) w) =>
		{
			try
			{
				return (Clip: w.Clip, Key: w.Key, Animation: s.BuildAnimation(w.Asset, body), Error: "");
			}
			catch (Exception ex) when (!(ex is OutOfMemoryException))
			{
				return ((string Clip, string Key, RigAnimation Animation, string Error))(Clip: w.Clip, Key: w.Key, Animation: null, Error: ex.Message);
			}
		}).ToList()).ContinueWith((Task<List<(string Clip, string Key, RigAnimation Animation, string Error)>> t) => DispatcherQueue.TryEnqueue(() =>
		{
			if (generation == _styleBuildGeneration && t.IsCompletedSuccessfully)
			{
				_buildingStyle = false;
				foreach (var (key, item, rigAnimation, value2) in t.Result)
				{
					if (rigAnimation != null)
					{
						_styleClips[key] = (item, rigAnimation);
					}
					else
					{
						_styleClipErrors[key] = value2;
					}
				}
				_styleClipsRevision++;
				if (_editing == Editing.Style && !EditingDetails())
				{
					BuildStyleDetails();
				}
			}
		}), TaskScheduler.Default);
	}

	private void BuildDrivePanel()
	{
		DriveStack.Children.Clear();
		LocomotionGraph graph = _style.Value.Graph;
		if (Style.IsClipPackage)
		{
			DriveStack.Children.Add(new TextBlock
			{
				Text = Loc.T("Play a clip"),
				FontWeight = VfxFields.SemiBold
			});
			LocomotionClip[] clips = graph.Clips;
			foreach (LocomotionClip locomotionClip in clips)
			{
				string id = locomotionClip.Id;
				Button button = new Button
				{
					HorizontalAlignment = HorizontalAlignment.Stretch,
					HorizontalContentAlignment = HorizontalAlignment.Left
				};
				button.Content = new StackPanel
				{
					Orientation = Orientation.Horizontal,
					Spacing = 7.0,
					Children = 
					{
						(UIElement)new FontIcon
						{
							Glyph = "\ue768",
							FontSize = 12.0
						},
						(UIElement)new TextBlock
						{
							Text = locomotionClip.Name,
							TextTrimming = TextTrimming.CharacterEllipsis
						}
					}
				};
				ToolTipService.SetToolTip(button, "playClip(playerId, '" + id + "')");
				button.Click += (object _, RoutedEventArgs _) =>
				{
					PreviewClip(id);
				};
				DriveStack.Children.Add(button);
			}
			if (graph.Clips.Length == 0)
			{
				DriveStack.Children.Add(VfxFields.Hint(Loc.T("No clip yet.")));
			}
			return;
		}
		DriveStack.Children.Add(new TextBlock
		{
			Text = Loc.T("Drive the preview"),
			FontWeight = VfxFields.SemiBold
		});
		LocomotionParameter[] parameters = graph.Parameters;
		foreach (LocomotionParameter locomotionParameter in parameters)
		{
			string name = locomotionParameter.Name;
			double valueOrDefault = _inputs.GetValueOrDefault(name, locomotionParameter.Default);
			string type = locomotionParameter.Type;
			if (!(type == "bool"))
			{
				if (type == "trigger")
				{
					Button button2 = new Button();
					button2.Content = Loc.F("Fire {0}", name);
					button2.HorizontalAlignment = HorizontalAlignment.Stretch;
					Button button3 = button2;
					button3.Click += (object _, RoutedEventArgs _) =>
					{
						_triggers.Add(name);
					};
					DriveStack.Children.Add(button3);
					continue;
				}
				(double, double) tuple;
				switch (name)
				{
				case "speed":
					tuple = (0.0, 8.0);
					break;
				case "directionX":
				case "directionY":
					tuple = (-1.0, 1.0);
					break;
				default:
					tuple = (Math.Min(0.0, locomotionParameter.Default - 1.0), Math.Max(1.0, locomotionParameter.Default + 1.0));
					break;
				}
				(double, double) tuple2 = tuple;
				double item = tuple2.Item1;
				double item2 = tuple2.Item2;
				TextBlock label = new TextBlock
				{
					Text = $"{name}  {valueOrDefault:0.00}",
					Style = VfxFields.Res("HintStyle")
				};
				Slider slider = new Slider
				{
					Minimum = item,
					Maximum = item2,
					StepFrequency = 0.01,
					Value = valueOrDefault,
					Margin = new Thickness(0.0, -6.0, 0.0, -4.0)
				};
				slider.ValueChanged += (object _, RangeBaseValueChangedEventArgs e) =>
				{
					_inputs[name] = e.NewValue;
					label.Text = $"{name}  {e.NewValue:0.00}";
				};
				DriveStack.Children.Add(label);
				DriveStack.Children.Add(slider);
			}
			else
			{
				CheckBox box = new CheckBox
				{
					Content = name,
					IsChecked = (valueOrDefault >= 0.5),
					MinWidth = 0.0
				};
				box.Click += (object _, RoutedEventArgs _) =>
				{
					_inputs[name] = ((box.IsChecked == true) ? 1 : 0);
				};
				DriveStack.Children.Add(box);
			}
		}
		Button button4 = new Button
		{
			Content = Loc.T("Back to the entry state"),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			ResetMachine();
		};
		DriveStack.Children.Add(button4);
	}

	internal void SetInput(string name, double value)
	{
		_inputs[name] = value;
		BuildDrivePanel();
	}

	internal void Fire(string trigger)
	{
		_triggers.Add(trigger);
	}

	private void EditGraph(Func<LocomotionGraph, LocomotionGraph> change, string? merge = null)
	{
		_style.Edit((LocomotionStyle s) => s with
		{
			Graph = change(s.Graph)
		}, merge);
	}

	private void BuildStyleDetails()
	{
		LocomotionGraph g = _style.Value.Graph;
		DetailsPanel.Children.Clear();
		DetailsGlyph.Glyph = "\ue9e9";
		DetailsTitle.Text = g.Name;
		bool isClipPackage = Style.IsClipPackage;
		DetailsSubtitle.Text = (isClipPackage ? Loc.F("Clip package {0} · {1} clips", g.Id, g.Clips.Length) : Loc.F("Locomotion style {0} · {1} states · {2} clips", g.Id, g.States.Length, g.Clips.Length)) + ((_styleId.Length == 0) ? (" · " + Loc.T("not saved yet")) : "");
		string[] array = g.Validate();
		if (array.Length != 0)
		{
			Add(Warning(string.Join("\n", array.Take(8))));
		}
		Add(PackageCard());
		string sel = _graphSelection;
		if (sel != null && sel.StartsWith("s:", StringComparison.Ordinal))
		{
			LocomotionState locomotionState = g.States.FirstOrDefault((LocomotionState x) => x.Id == sel.Substring(2));
			if ((object)locomotionState != null)
			{
				StateDetails(g, locomotionState);
				goto IL_020d;
			}
		}
		string sel2 = _graphSelection;
		if (sel2 != null && sel2.StartsWith("t:", StringComparison.Ordinal))
		{
			LocomotionTransition locomotionTransition = g.Transitions.FirstOrDefault((LocomotionTransition x) => x.Id == sel2.Substring(2));
			if ((object)locomotionTransition != null)
			{
				TransitionDetails(g, locomotionTransition);
			}
		}
		goto IL_020d;
		IL_020d:
		Add(VfxFields.Section(isClipPackage ? Loc.T("Package") : Loc.T("Style")));
		Add(VfxFields.Row(Loc.T("Style id"), VfxFields.Text(g.Id, (string v) =>
		{
			if (LocomotionGraph.IsIdentifier(v.Trim()))
			{
				EditGraph((LocomotionGraph x) => x with
				{
					Id = v.Trim()
				});
			}
			else
			{
				Status?.Invoke(Loc.T("A style's id starts with a letter or an underscore, then letters, digits, _ or - (64 at most)."));
				BuildStyleDetails();
			}
		}), Loc.T("What a server script names it in Open77.locomotion.set; the resource is open77_locomotion_<id>.")));
		List<string> stateIds = g.States.Select((LocomotionState x) => x.Id).ToList();
		if (!isClipPackage)
		{
			Add(VfxFields.Row(Loc.T("Entry state"), VfxFields.Choice(g.States.Select((LocomotionState x) => x.Name).ToList(), stateIds.IndexOf(g.Entry), (int i) =>
			{
				EditGraph((LocomotionGraph x) => x with
				{
					Entry = stateIds[i]
				});
			})));
		}
		Grid grid = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		Button button = new Button
		{
			Content = Loc.T("Add a state"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			AddState();
		};
		Button button2 = new Button
		{
			Content = Loc.T("Add a transition"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			AddTransition();
		};
		Grid.SetColumn(button2, 1);
		grid.Children.Add(button);
		grid.Children.Add(button2);
		if (!isClipPackage)
		{
			Add(grid);
		}
		Add(VfxFields.Section(Loc.T("Clips")));
		Add(VfxFields.Hint(isClipPackage ? Loc.T("The animations of this package (both bodies are exported). A script plays one by its clip id: Open77.locomotion.playClip(playerId, '<clip id>').") : Loc.T("The animations this style plays (both bodies are exported). States name them by their clip id; so does Open77.locomotion.playClip.")));
		IReadOnlyList<AnimAsset> library = _session?.Animations.List() ?? Array.Empty<AnimAsset>();
		List<string> labels = library.Select((AnimAsset a) => a.Name).ToList();
		LocomotionClip[] clips = g.Clips;
		foreach (LocomotionClip locomotionClip in clips)
		{
			LocomotionClip c = locomotionClip;
			StackPanel stackPanel = new StackPanel
			{
				Spacing = 4.0,
				Padding = new Thickness(8.0, 6.0, 8.0, 8.0),
				Background = VfxFields.Brush("FieldBackgroundBrush"),
				CornerRadius = new CornerRadius(4.0)
			};
			Grid grid2 = new Grid
			{
				ColumnSpacing = 6.0
			};
			grid2.ColumnDefinitions.Add(new ColumnDefinition());
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid2.Children.Add(VfxFields.Text(c.Id, (string v) =>
			{
				RenameClip(c.Id, v.Trim());
			}, Loc.T("clip id")));
			Button button3 = VfxFields.IconButton("\ue768", Loc.T("Play it once, as playClip does"), () =>
			{
				PreviewClip(c.Id);
			});
			Grid.SetColumn(button3, 2);
			grid2.Children.Add(button3);
			Button button4 = VfxFields.IconButton("\ue74d", Loc.T("Remove this clip from the style"), () =>
			{
				EditGraph((LocomotionGraph x) => x with
				{
					Clips = x.Clips.Where((LocomotionClip y) => y.Id != c.Id).ToArray()
				});
			});
			Grid.SetColumn(button4, 1);
			grid2.Children.Add(button4);
			stackPanel.Children.Add(grid2);
			int selected = library.ToList().FindIndex((AnimAsset a) => a.Id == c.Animation);
			ComboBox field = VfxFields.Choice(labels, selected, (int i) =>
			{
				EditGraph((LocomotionGraph x) => x with
				{
					Clips = x.Clips.Select((LocomotionClip y) => (!(y.Id == c.Id)) ? y : (y with
					{
						Animation = library[i].Id,
						Name = library[i].Name
					})).ToArray()
				});
			});
			stackPanel.Children.Add(VfxFields.Row(Loc.T("Animation"), field));
			string value2;
			if (_styleClips.TryGetValue(c.Id, out (string, RigAnimation) value))
			{
				stackPanel.Children.Add(VfxFields.Hint(Loc.F("{0:0.00} s on {1}{2}", value.Item2.Duration, value.Item2.Rig.Id, LoopsLabel(c.Animation))));
			}
			else if (_styleClipErrors.TryGetValue(c.Id, out value2))
			{
				stackPanel.Children.Add(Warning(value2));
			}
			else
			{
				stackPanel.Children.Add(VfxFields.Hint(Loc.T("Building…")));
			}
			DetailsPanel.Children.Add(stackPanel);
		}
		MenuFlyout menuFlyout = new MenuFlyout();
		foreach (AnimAsset item in library.Where((AnimAsset a) => g.Clips.All((LocomotionClip locomotionClip2) => locomotionClip2.Animation != a.Id)))
		{
			AnimAsset asset = item;
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = item.Name
			};
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				AddClipToStyle(asset);
			};
			menuFlyout.Items.Add(menuFlyoutItem);
		}
		if (menuFlyout.Items.Count == 0)
		{
			menuFlyout.Items.Add(new MenuFlyoutItem
			{
				Text = Loc.T("Every animation of your library is in it."),
				IsEnabled = false
			});
		}
		DropDownButton dropDownButton = new DropDownButton
		{
			Content = Loc.T("Add an animation"),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Flyout = menuFlyout
		};
		ToolTipService.SetToolTip(dropDownButton, Loc.T("Or right-click an animation of the library ▸ Add to the open package"));
		Add(dropDownButton);
		if (isClipPackage)
		{
			return;
		}
		Add(VfxFields.Section(Loc.T("Parameters")));
		Add(VfxFields.Hint(Loc.F("Open77 feeds {0} from the player's movement; others stay at their default.", string.Join(", ", LocomotionGraph.RuntimeParameters))));
		foreach (LocomotionParameter item2 in g.Parameters.Where((LocomotionParameter p) => !LocomotionGraph.RuntimeParameters.Contains(p.Name)))
		{
			LocomotionParameter param = item2;
			Grid grid3 = new Grid
			{
				ColumnSpacing = 6.0
			};
			grid3.ColumnDefinitions.Add(new ColumnDefinition());
			grid3.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(90.0)
			});
			grid3.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid3.Children.Add(new TextBlock
			{
				Text = param.Name + " (" + param.Type + ")",
				VerticalAlignment = VerticalAlignment.Center
			});
			NumberBox numberBox = VfxFields.Number(param.Default, (double v) =>
			{
				EditGraph((LocomotionGraph x) => x with
				{
					Parameters = x.Parameters.Select((LocomotionParameter y) => (!(y.Name == param.Name)) ? y : (y with
					{
						Default = ((param.Type == "float") ? v : ((double)((v >= 0.5) ? 1 : 0)))
					})).ToArray()
				}, "param-" + param.Name);
			}, -10000.0, 10000.0);
			Grid.SetColumn(numberBox, 1);
			grid3.Children.Add(numberBox);
			Button button5 = VfxFields.IconButton("\ue74d", Loc.T("Remove this parameter"), () =>
			{
				EditGraph((LocomotionGraph x) => x with
				{
					Parameters = x.Parameters.Where((LocomotionParameter y) => y.Name != param.Name).ToArray()
				});
			});
			Grid.SetColumn(button5, 2);
			grid3.Children.Add(button5);
			Add(grid3);
		}
		Button button6 = new Button
		{
			Content = Loc.T("Add a parameter"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button6.Click += (object _, RoutedEventArgs _) =>
		{
			EditGraph((LocomotionGraph x) =>
			{
				string name = "custom";
				int num2 = 2;
				while (x.Parameters.Any((LocomotionParameter p) => p.Name == name))
				{
					name = "custom" + num2;
					num2++;
				}
				LocomotionGraph locomotionGraph = x with { };
				LocomotionParameter[] parameters = x.Parameters;
				int num3 = 0;
				LocomotionParameter[] array2 = new LocomotionParameter[1 + parameters.Length];
				ReadOnlySpan<LocomotionParameter> readOnlySpan = new ReadOnlySpan<LocomotionParameter>(parameters);
				readOnlySpan.CopyTo(new Span<LocomotionParameter>(array2).Slice(num3, readOnlySpan.Length));
				num3 += readOnlySpan.Length;
				array2[num3] = new LocomotionParameter(name);
				locomotionGraph.Parameters = array2;
				return locomotionGraph;
			});
		};
		Add(button6);
		void Add(UIElement e)
		{
			DetailsPanel.Children.Add(e);
		}
	}

	private string LoopsLabel(string animationId)
	{
		AnimAsset animAsset = _session?.Animations.Get(animationId);
		if ((object)animAsset != null)
		{
			AnimSettings settings = animAsset.Settings;
			if ((object)settings != null && settings.Loop)
			{
				return " · " + Loc.T("loops");
			}
		}
		return "";
	}

	private void StateDetails(LocomotionGraph g, LocomotionState state)
	{
		Add(VfxFields.Section(Loc.F("State {0}", state.Id)));
		Add(VfxFields.Row(Loc.T("Name"), VfxFields.Text(state.Name, (string v) =>
		{
			if (v.Trim().Length > 0)
			{
				Edit((LocomotionState s) => s with
				{
					Name = v.Trim()
				});
			}
		})));
		Add(VfxFields.Row(Loc.T("Speed"), VfxFields.Number(state.Speed, (double v) =>
		{
			Edit((LocomotionState s) => s with
			{
				Speed = v
			}, "state-speed");
		}, 0.01, 10.0, 0.05, 2)));
		Add(VfxFields.Check(Loc.T("Loops"), state.Loop, (bool on) =>
		{
			Edit((LocomotionState s) => s with
			{
				Loop = on
			});
		}));
		string[] types = new string[4] { "native", "clip", "blend1d", "blend2d" };
		string[] labels = new string[4]
		{
			Loc.T("The game's own movement"),
			Loc.T("One clip"),
			Loc.T("Blend on one parameter"),
			Loc.T("Blend on two parameters")
		};
		Add(VfxFields.Row(Loc.T("Plays"), VfxFields.Choice(labels, Array.IndexOf(types, state.Motion.Type), (int i) =>
		{
			string first = g.Clips.FirstOrDefault()?.Id ?? "";
			Edit((LocomotionState s) =>
			{
				LocomotionState locomotionState = s with { };
				LocomotionState locomotionState2 = locomotionState;
				locomotionState2.Motion = types[i] switch
				{
					"clip" => new LocomotionMotion
					{
						Type = "clip",
						Clip = ((s.Motion.Clip.Length > 0) ? s.Motion.Clip : first)
					}, 
					"blend1d" => new LocomotionMotion
					{
						Type = "blend1d",
						Parameter = "speed",
						Points = ((s.Motion.Points.Length >= 2) ? s.Motion.Points : new MotionPoint[2]
						{
							new MotionPoint(first),
							new MotionPoint(first, 2.0)
						})
					}, 
					"blend2d" => new LocomotionMotion
					{
						Type = "blend2d",
						Parameter = "directionX",
						ParameterY = "directionY",
						Points = ((s.Motion.Points.Length >= 2) ? s.Motion.Points : new MotionPoint[2]
						{
							new MotionPoint(first, 0.0, 1.0),
							new MotionPoint(first, 0.0, -1.0)
						})
					}, 
					_ => new LocomotionMotion(), 
				};
				return locomotionState;
			});
		})));
		List<string> clipIds = g.Clips.Select((LocomotionClip c) => c.Id).ToList();
		List<string> parameterNames = (from p in g.Parameters
			where p.Type == "float"
			select p.Name).ToList();
		LocomotionMotion motion = state.Motion;
		if (motion.Type == "clip")
		{
			Add(VfxFields.Row(Loc.T("Clip"), VfxFields.Choice(clipIds, clipIds.IndexOf(motion.Clip), (int i) =>
			{
				Edit((LocomotionState s) => s with
				{
					Motion = s.Motion with
					{
						Clip = clipIds[i]
					}
				});
			})));
		}
		string type = motion.Type;
		if ((type == "blend1d" || type == "blend2d") ? true : false)
		{
			Add(VfxFields.Row((motion.Type == "blend2d") ? Loc.T("Across") : Loc.T("Parameter"), VfxFields.Choice(parameterNames, parameterNames.IndexOf(motion.Parameter), (int i) =>
			{
				Edit((LocomotionState s) => s with
				{
					Motion = s.Motion with
					{
						Parameter = parameterNames[i]
					}
				});
			})));
			if (motion.Type == "blend2d")
			{
				Add(VfxFields.Row(Loc.T("Along"), VfxFields.Choice(parameterNames, parameterNames.IndexOf(motion.ParameterY), (int i) =>
				{
					Edit((LocomotionState s) => s with
					{
						Motion = s.Motion with
						{
							ParameterY = parameterNames[i]
						}
					});
				})));
			}
			for (int num = 0; num < motion.Points.Length; num++)
			{
				int index = num;
				MotionPoint motionPoint = motion.Points[num];
				Grid grid = new Grid
				{
					ColumnSpacing = 4.0
				};
				grid.ColumnDefinitions.Add(new ColumnDefinition());
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(58.0)
				});
				if (motion.Type == "blend2d")
				{
					grid.ColumnDefinitions.Add(new ColumnDefinition
					{
						Width = new GridLength(58.0)
					});
				}
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				grid.Children.Add(VfxFields.Choice(clipIds, clipIds.IndexOf(motionPoint.Clip), (int i) =>
				{
					SetPoint((MotionPoint q) => q with
					{
						Clip = clipIds[i]
					});
				}));
				NumberBox numberBox = VfxFields.Number(motionPoint.X, (double v) =>
				{
					SetPoint((MotionPoint q) => q with
					{
						X = v
					}, "point-x-" + index);
				}, -1000.0, 1000.0, 0.1, 2);
				ToolTipService.SetToolTip(numberBox, motion.Parameter);
				Grid.SetColumn(numberBox, 1);
				grid.Children.Add(numberBox);
				int value = 2;
				if (motion.Type == "blend2d")
				{
					NumberBox numberBox2 = VfxFields.Number(motionPoint.Y, (double v) =>
					{
						SetPoint((MotionPoint q) => q with
						{
							Y = v
						}, "point-y-" + index);
					}, -1000.0, 1000.0, 0.1, 2);
					ToolTipService.SetToolTip(numberBox2, motion.ParameterY);
					Grid.SetColumn(numberBox2, 2);
					grid.Children.Add(numberBox2);
					value = 3;
				}
				Button button = VfxFields.IconButton("\ue74d", Loc.T("Remove this point"), () =>
				{
					Edit((LocomotionState s) => s with
					{
						Motion = s.Motion with
						{
							Points = s.Motion.Points.Where((MotionPoint _, int i) => i != index).ToArray()
						}
					});
				});
				Grid.SetColumn(button, value);
				grid.Children.Add(button);
				Add(grid);
				void SetPoint(Func<MotionPoint, MotionPoint> change, string? merge = null)
				{
					Edit((LocomotionState s) => s with
					{
						Motion = s.Motion with
						{
							Points = s.Motion.Points.Select((MotionPoint q, int i) => (i != index) ? q : change(q)).ToArray()
						}
					}, merge);
				}
			}
			Button button2 = new Button
			{
				Content = Loc.T("Add a blend point"),
				HorizontalAlignment = HorizontalAlignment.Stretch
			};
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				Edit((LocomotionState s) =>
				{
					LocomotionState locomotionState = s with { };
					LocomotionMotion locomotionMotion = s.Motion with { };
					MotionPoint[] points = s.Motion.Points;
					int num2 = 0;
					MotionPoint[] array = new MotionPoint[1 + points.Length];
					ReadOnlySpan<MotionPoint> readOnlySpan = new ReadOnlySpan<MotionPoint>(points);
					readOnlySpan.CopyTo(new Span<MotionPoint>(array).Slice(num2, readOnlySpan.Length));
					num2 += readOnlySpan.Length;
					array[num2] = new MotionPoint(clipIds.FirstOrDefault() ?? "", ((s.Motion.Points.Length != 0) ? s.Motion.Points.Max((MotionPoint q) => q.X) : 0.0) + 1.0);
					locomotionMotion.Points = array;
					locomotionState.Motion = locomotionMotion;
					return locomotionState;
				});
			};
			Add(button2);
		}
		Grid grid2 = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		Button button3 = new Button
		{
			Content = Loc.T("Make it the entry"),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			IsEnabled = (g.Entry != state.Id)
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			EditGraph((LocomotionGraph x) => x with
			{
				Entry = state.Id
			});
		};
		Button button4 = new Button
		{
			Content = Loc.T("Delete the state"),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			IsEnabled = (g.States.Length > 1)
		};
		button4.Click += (object _, RoutedEventArgs _) =>
		{
			_graphSelection = null;
			EditGraph((LocomotionGraph x) => x with
			{
				States = x.States.Where((LocomotionState s) => s.Id != state.Id).ToArray(),
				Transitions = x.Transitions.Where((LocomotionTransition t) => t.From != state.Id && t.To != state.Id).ToArray(),
				Entry = ((x.Entry == state.Id) ? x.States.First((LocomotionState s) => s.Id != state.Id).Id : x.Entry)
			});
		};
		Grid.SetColumn(button4, 1);
		grid2.Children.Add(button3);
		grid2.Children.Add(button4);
		Add(grid2);
		void Add(UIElement e)
		{
			DetailsPanel.Children.Add(e);
		}
		void Edit(Func<LocomotionState, LocomotionState> change, string? merge = null)
		{
			EditGraph((LocomotionGraph x) => x with
			{
				States = x.States.Select((LocomotionState s) => (!(s.Id == state.Id)) ? s : change(s)).ToArray()
			}, merge);
		}
	}

	private void TransitionDetails(LocomotionGraph g, LocomotionTransition transition)
	{
		Add(VfxFields.Section(Loc.F("Transition {0}", transition.Id)));
		List<string> ids = g.States.Select((LocomotionState s) => s.Id).ToList();
		List<string> from = new List<string> { "*" };
		from.AddRange(ids);
		List<string> list = new List<string> { Loc.T("Any state") };
		list.AddRange(g.States.Select((LocomotionState s) => s.Name));
		Add(VfxFields.Row(Loc.T("From"), VfxFields.Choice(list, from.IndexOf(transition.From), (int i) =>
		{
			Edit((LocomotionTransition t) => t with
			{
				From = from[i],
				ExitTime = ((from[i] == "*") ? ((double?)null) : t.ExitTime)
			});
		})));
		Add(VfxFields.Row(Loc.T("To"), VfxFields.Choice(g.States.Select((LocomotionState s) => s.Name).ToList(), ids.IndexOf(transition.To), (int i) =>
		{
			Edit((LocomotionTransition t) => t with
			{
				To = ids[i]
			});
		})));
		Add(VfxFields.Row(Loc.T("Crossfade (s)"), VfxFields.Number(transition.Duration, (double v) =>
		{
			Edit((LocomotionTransition t) => t with
			{
				Duration = v
			}, "duration");
		}, 0.0, 10.0, 0.05, 2)));
		if (transition.From != "*")
		{
			Add(VfxFields.Check(Loc.T("Waits for an exit time"), transition.ExitTime.HasValue, (bool on) =>
			{
				Edit((LocomotionTransition t) => t with
				{
					ExitTime = (on ? new double?(0.9) : ((double?)null))
				});
			}, Loc.T("Leaves only once the state has played this far (0 to 1 of its cycle).")));
			double? exitTime = transition.ExitTime;
			if (exitTime.HasValue)
			{
				double valueOrDefault = exitTime.GetValueOrDefault();
				Add(VfxFields.Row(Loc.T("Exit time"), VfxFields.Number(valueOrDefault, (double v) =>
				{
					Edit((LocomotionTransition t) => t with
					{
						ExitTime = v
					}, "exit");
				}, 0.0, 1.0, 0.05, 2)));
			}
		}
		Add(VfxFields.Check(Loc.T("Keeps the cadence"), transition.SyncPhase, (bool on) =>
		{
			Edit((LocomotionTransition t) => t with
			{
				SyncPhase = on
			});
		}, Loc.T("The next state starts at the same point of its cycle (a walk into a run keeps the step).")));
		Add(VfxFields.Check(Loc.T("Can interrupt a crossfade"), transition.Interrupt, (bool on) =>
		{
			Edit((LocomotionTransition t) => t with
			{
				Interrupt = on
			});
		}));
		Add(VfxFields.Row(Loc.T("Priority"), VfxFields.Number(transition.Priority, (double v) =>
		{
			Edit((LocomotionTransition t) => t with
			{
				Priority = (int)Math.Round(v)
			}, "priority");
		}, -1000.0, 1000.0, 1.0, 0), Loc.T("Higher priorities are tested first.")));
		Add(VfxFields.Hint(Loc.T("Goes when every condition holds:")));
		List<string> names = g.Parameters.Select((LocomotionParameter p) => p.Name).ToList();
		string[] ops = new string[6] { "gt", "gte", "lt", "lte", "eq", "ne" };
		string[] labels = new string[6] { ">", "≥", "<", "≤", "=", "≠" };
		for (int num = 0; num < transition.Conditions.Length; num++)
		{
			int index = num;
			LocomotionCondition locomotionCondition = transition.Conditions[num];
			Grid grid = new Grid
			{
				ColumnSpacing = 4.0
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition());
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(56.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(64.0)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(VfxFields.Choice(names, names.IndexOf(locomotionCondition.Parameter), (int i) =>
			{
				SetCondition((LocomotionCondition x) => x with
				{
					Parameter = names[i]
				});
			}));
			ComboBox comboBox = VfxFields.Choice(labels, Array.IndexOf(ops, locomotionCondition.Operator), (int i) =>
			{
				SetCondition((LocomotionCondition x) => x with
				{
					Operator = ops[i]
				});
			});
			Grid.SetColumn(comboBox, 1);
			grid.Children.Add(comboBox);
			NumberBox numberBox = VfxFields.Number(locomotionCondition.Value, (double v) =>
			{
				SetCondition((LocomotionCondition x) => x with
				{
					Value = v
				}, "cond-" + index);
			}, -10000.0, 10000.0, 0.05, 2);
			Grid.SetColumn(numberBox, 2);
			grid.Children.Add(numberBox);
			Button button = VfxFields.IconButton("\ue74d", Loc.T("Remove this condition"), () =>
			{
				Edit((LocomotionTransition t) => t with
				{
					Conditions = t.Conditions.Where((LocomotionCondition _, int i) => i != index).ToArray()
				});
			});
			Grid.SetColumn(button, 3);
			grid.Children.Add(button);
			Add(grid);
			void SetCondition(Func<LocomotionCondition, LocomotionCondition> change, string? merge = null)
			{
				Edit((LocomotionTransition t) => t with
				{
					Conditions = t.Conditions.Select((LocomotionCondition x, int i) => (i != index) ? x : change(x)).ToArray()
				}, merge);
			}
		}
		Grid grid2 = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		grid2.ColumnDefinitions.Add(new ColumnDefinition());
		Button button2 = new Button
		{
			Content = Loc.T("Add a condition"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Edit((LocomotionTransition t) =>
			{
				LocomotionTransition locomotionTransition = t with { };
				LocomotionCondition[] conditions = t.Conditions;
				int num2 = 0;
				LocomotionCondition[] array = new LocomotionCondition[1 + conditions.Length];
				ReadOnlySpan<LocomotionCondition> readOnlySpan = new ReadOnlySpan<LocomotionCondition>(conditions);
				readOnlySpan.CopyTo(new Span<LocomotionCondition>(array).Slice(num2, readOnlySpan.Length));
				num2 += readOnlySpan.Length;
				array[num2] = new LocomotionCondition("speed", "gt", 0.5);
				locomotionTransition.Conditions = array;
				return locomotionTransition;
			});
		};
		Button button3 = new Button
		{
			Content = Loc.T("Delete the transition"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			_graphSelection = null;
			EditGraph((LocomotionGraph x) => x with
			{
				Transitions = x.Transitions.Where((LocomotionTransition t) => t.Id != transition.Id).ToArray()
			});
		};
		Grid.SetColumn(button3, 1);
		grid2.Children.Add(button2);
		grid2.Children.Add(button3);
		Add(grid2);
		void Add(UIElement e)
		{
			DetailsPanel.Children.Add(e);
		}
		void Edit(Func<LocomotionTransition, LocomotionTransition> change, string? merge = null)
		{
			EditGraph((LocomotionGraph x) => x with
			{
				Transitions = x.Transitions.Select((LocomotionTransition t) => (!(t.Id == transition.Id)) ? t : change(t)).ToArray()
			}, merge);
		}
	}

	private static string FreeId(IEnumerable<string> taken, string stem)
	{
		HashSet<string> hashSet = taken.ToHashSet(StringComparer.Ordinal);
		string text = stem;
		int num = 2;
		while (hashSet.Contains(text))
		{
			text = stem + num;
			num++;
		}
		return text;
	}

	internal string AddState(string? name = null, string? clip = null)
	{
		LocomotionGraph graph = _style.Value.Graph;
		string id = FreeId(graph.States.Select((LocomotionState s) => s.Id), "state");
		double x = ((graph.States.Length != 0) ? (graph.States.Max((LocomotionState s) => s.X) + 190.0) : 80.0);
		double y = ((graph.States.Length != 0) ? graph.States.Min((LocomotionState s) => s.Y) : 80.0);
		LocomotionMotion motion = ((clip != null) ? new LocomotionMotion
		{
			Type = "clip",
			Clip = clip
		} : new LocomotionMotion());
		EditGraph((LocomotionGraph gr) =>
		{
			LocomotionGraph locomotionGraph = gr with { };
			LocomotionState[] states = gr.States;
			int num = 0;
			LocomotionState[] array = new LocomotionState[1 + states.Length];
			ReadOnlySpan<LocomotionState> readOnlySpan = new ReadOnlySpan<LocomotionState>(states);
			readOnlySpan.CopyTo(new Span<LocomotionState>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = new LocomotionState
			{
				Id = id,
				Name = (name ?? Loc.T("New state")),
				X = x,
				Y = y,
				Motion = motion
			};
			locomotionGraph.States = array;
			return locomotionGraph;
		});
		_graphSelection = "s:" + id;
		RefreshStyle(force: true);
		return id;
	}

	internal string AddTransition(string? from = null, string? to = null)
	{
		LocomotionGraph graph = _style.Value.Graph;
		string id = FreeId(graph.Transitions.Select((LocomotionTransition t) => t.Id), "transition");
		object obj = from;
		if (obj == null)
		{
			string graphSelection = _graphSelection;
			obj = ((graphSelection != null && graphSelection.StartsWith("s:", StringComparison.Ordinal)) ? graphSelection.Substring(2) : graph.Entry);
		}
		string a = (string)obj;
		string b = to ?? graph.States.FirstOrDefault((LocomotionState x) => x.Id != a)?.Id ?? a;
		EditGraph((LocomotionGraph gr) =>
		{
			LocomotionGraph locomotionGraph = gr with { };
			LocomotionTransition[] transitions = gr.Transitions;
			int num = 0;
			LocomotionTransition[] array = new LocomotionTransition[1 + transitions.Length];
			ReadOnlySpan<LocomotionTransition> readOnlySpan = new ReadOnlySpan<LocomotionTransition>(transitions);
			readOnlySpan.CopyTo(new Span<LocomotionTransition>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = new LocomotionTransition
			{
				Id = id,
				From = a,
				To = b,
				Conditions = new LocomotionCondition[1]
				{
					new LocomotionCondition("speed", "gt", 0.5)
				}
			};
			locomotionGraph.Transitions = array;
			return locomotionGraph;
		});
		_graphSelection = "t:" + id;
		RefreshStyle(force: true);
		return id;
	}

	internal string? AddClipToStyle(AnimAsset asset)
	{
		if (asset.Id.Length == 0)
		{
			Status?.Invoke(Loc.T("Save the animation first."));
			return null;
		}
		LocomotionGraph graph = _style.Value.Graph;
		LocomotionClip locomotionClip = graph.Clips.FirstOrDefault((LocomotionClip c) => c.Animation == asset.Id);
		if ((object)locomotionClip != null)
		{
			Status?.Invoke(Loc.F("{0} is already the clip {1} of this style.", asset.Name, locomotionClip.Id));
			return locomotionClip.Id;
		}
		string id = FreeId(graph.Clips.Select((LocomotionClip c) => c.Id), ClipIdFor(asset));
		EditGraph((LocomotionGraph gr) =>
		{
			LocomotionGraph locomotionGraph = gr with { };
			LocomotionClip[] clips = gr.Clips;
			int num = 0;
			LocomotionClip[] array = new LocomotionClip[1 + clips.Length];
			ReadOnlySpan<LocomotionClip> readOnlySpan = new ReadOnlySpan<LocomotionClip>(clips);
			readOnlySpan.CopyTo(new Span<LocomotionClip>(array).Slice(num, readOnlySpan.Length));
			num += readOnlySpan.Length;
			array[num] = new LocomotionClip(id, asset.Name, 1.0, asset.Id);
			locomotionGraph.Clips = array;
			return locomotionGraph;
		});
		if (_editing != Editing.Style)
		{
			SetEditing(Editing.Style);
		}
		Status?.Invoke(Loc.F("{0} added to {1} as the clip {2}.", asset.Name, graph.Name, id));
		return id;
	}

	private void RenameClip(string old, string id)
	{
		if (id == old)
		{
			return;
		}
		if (!LocomotionGraph.IsIdentifier(id) || _style.Value.Graph.Clips.Any((LocomotionClip c) => c.Id == id))
		{
			Status?.Invoke(Loc.T("A clip id starts with a letter or an underscore, then letters, digits, _ or -, and is unique in the style."));
			BuildStyleDetails();
			return;
		}
		EditGraph((LocomotionGraph g) => g with
		{
			Clips = g.Clips.Select((LocomotionClip c) => (!(c.Id == old)) ? c : (c with
			{
				Id = id
			})).ToArray(),
			States = g.States.Select((LocomotionState s) => s with
			{
				Motion = s.Motion with
				{
					Clip = ((s.Motion.Clip == old) ? id : s.Motion.Clip),
					Points = s.Motion.Points.Select((MotionPoint p) => (!(p.Clip == old)) ? p : (p with
					{
						Clip = id
					})).ToArray()
				}
			}).ToArray()
		});
		if (_styleClips.Remove(old, out (string, RigAnimation) value))
		{
			_styleClips[id] = value;
			_styleClipsRevision++;
		}
	}

	internal void EditStyle(Func<LocomotionGraph, LocomotionGraph> change)
	{
		EditGraph(change);
	}

	internal void SelectGraph(string? selection)
	{
		_graphSelection = selection;
		RefreshStyle(force: true);
	}

	public AnimWorkspace()
	{
		InitializeComponent();
		Timeline.Seek += (float t) =>
		{
			_time = t;
			_playing = false;
			PlayIcon.Glyph = "\ue768";
		};
		Timeline.MoveKey += (AnimKey key, float t) =>
		{
			QuietEdit((AnimAsset a) => a with
			{
				Keys = a.Keys.Select((AnimKey k) => (!(k == key)) ? k : (k with
				{
					Time = t
				})).ToArray()
			}, "key-move");
		};
		Timeline.DragEnded += () =>
		{
			Refresh(force: true);
		};
		Timeline.AddKey += (string bone, float t) =>
		{
			AddKey(bone, t);
		};
		Timeline.SelectKey += (AnimKey key) =>
		{
			SelectJoint(key.Bone);
			_time = key.Time;
		};
		Graph.SelectState += (string id) =>
		{
			_graphSelection = "s:" + id;
			RefreshStyle(force: true);
		};
		Graph.SelectTransition += (string id) =>
		{
			_graphSelection = "t:" + id;
			RefreshStyle(force: true);
		};
		Graph.MoveState += (string id, double x, double y) =>
		{
			_style.Edit((LocomotionStyle s) => s with
			{
				Graph = s.Graph with
				{
					States = s.Graph.States.Select((LocomotionState st) => (!(st.Id == id)) ? st : (st with
					{
						X = x,
						Y = y
					})).ToArray()
				}
			}, "move-" + id);
		};
		PreviewKeyDown += OnKeys;
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Loc.Translate(this);
		};
		Bind(_anim);
	}

	private static AnimDocument<AnimAsset> AnimationDocument(AnimAsset asset, bool dirty)
	{
		return new AnimDocument<AnimAsset>(asset, (AnimAsset a) => a.ToJson(), AnimAsset.FromJson, dirty);
	}

	private static AnimDocument<LocomotionStyle> StyleDocument(LocomotionStyle style, bool dirty)
	{
		return new AnimDocument<LocomotionStyle>(style, (LocomotionStyle s) => s.ToJson(), LocomotionStyle.FromJson, dirty);
	}

	internal void Attach(StudioSession session)
	{
		GameArchiveIndex index = session.Index;
		if (index == null)
		{
			return;
		}
		if (_session != session)
		{
			session.Animations.Changed += () =>
			{
				DispatcherQueue.TryEnqueue(() =>
				{
					RefreshLibrary();
					if (_editing == Editing.Style)
					{
						BuildStyleClips();
					}
				});
			};
		}
		if (_session != session || _index != index)
		{
			_session = session;
			_index = index;
			_viewport?.Dispose();
			_viewport = new AnimViewport(Scene, index)
			{
				Active = IsOpen
			};
			_viewport.Frame += OnSceneFrame;
			_viewport.JointClicked += (string? joint) =>
			{
				SelectJoint(joint);
			};
			_sourceKey = "";
			Rebuild();
			RefreshLibrary();
		}
	}

	internal void SetOpen(bool open)
	{
		IsOpen = open;
		Visibility = ((!open) ? Visibility.Collapsed : Visibility.Visible);
		AnimViewport viewport = _viewport;
		if (viewport != null)
		{
			viewport.Active = open;
		}
		if (open)
		{
			Refresh(force: true);
			RefreshLibrary();
			Scene.Focus(FocusState.Programmatic);
			_lastFrame = _clock.Elapsed.TotalSeconds;
		}
	}

	internal void OpenAnimation(AnimAsset asset, bool dirty = false)
	{
		KeepChanges();
		_animId = asset.Id;
		Bind(AnimationDocument(asset with { }, dirty));
		SetEditing(Editing.Animation);
		_time = 0f;
		_playing = true;
		_viewport?.Frame3D();
	}

	internal void OpenStyle(LocomotionStyle style, bool dirty = false)
	{
		KeepChanges();
		_styleId = style.Id;
		_style.Changed -= OnStyleChanged;
		_style = StyleDocument(style with { }, dirty);
		_style.Changed += OnStyleChanged;
		_graphSelection = null;
		SetEditing(Editing.Style);
		ResetMachine();
		BuildStyleClips();
		SetPlaying(playing: true);
	}

	private void KeepChanges()
	{
		if (_session != null)
		{
			if (_anim.Dirty && (_animId.Length > 0 || _anim.Value.Kind != AnimSourceKind.Empty || _anim.Value.Keys.Length != 0))
			{
				SaveAnimation();
			}
			if (_style.Dirty)
			{
				SaveStyle();
			}
		}
	}

	private void Bind(AnimDocument<AnimAsset> document)
	{
		_anim.Changed -= OnAnimationChanged;
		_anim = document;
		_anim.Changed += OnAnimationChanged;
		_shownAnim = -1L;
		_detailsFor = "";
		_mappingOpen = null;
		if (_joint != null && !CyberpunkRig.Load(Body).Names.ContainsKey(_joint))
		{
			_joint = null;
		}
		Rebuild();
		Refresh(force: true);
	}

	private void SetEditing(Editing editing)
	{
		_editing = editing;
		BottomTabs.SelectedItem = ((editing == Editing.Style) ? GraphTab : TimelineTab);
		BottomRow.Height = new GridLength((editing != Editing.Style) ? 210 : ((!_style.Value.IsClipPackage) ? 300 : 0));
		GraphTab.Visibility = ((editing == Editing.Style && _style.Value.IsClipPackage) ? Visibility.Collapsed : Visibility.Visible);
		LeftTabs.SelectedItem = ((editing == Editing.Style) ? StylesTab : AnimationsTab);
		Refresh(force: true);
	}

	private void OnAnimationChanged()
	{
		if (_quietEdit && DetailsShape(_anim.Value) == _shapeShown)
		{
			_shownAnim = _anim.Revision;
		}
		Rebuild();
		Refresh();
	}

	private void QuietEdit(Func<AnimAsset, AnimAsset> change, string? merge = null)
	{
		_quietEdit = true;
		try
		{
			_anim.Edit(change, merge);
		}
		finally
		{
			_quietEdit = false;
		}
	}

	private string DetailsShape(AnimAsset a)
	{
		InlineArray9<object> buffer = default;
		buffer[0] = _animId;
		buffer[1] = _anim.Dirty;
		buffer[2] = a.Kind;
		buffer[3] = a.SourceClip;
		buffer[4] = a.Settings.Loop;
		buffer[5] = a.Settings.InPlace;
		buffer[6] = ((a.Mapping == null) ? "" : string.Join(",", a.Mapping.Select((KeyValuePair<string, string> m) => m.Key + "=" + m.Value)));
		buffer[7] = _joint;
		buffer[8] = string.Join(",", from k in a.Keys
			group k by k.Bone into g
			select g.Key + ":" + g.Count());
		return string.Join("|", (ReadOnlySpan<object?>)buffer);
	}

	private void Refresh(bool force = false)
	{
		bool flag = _editing == Editing.Style;
		if (NameBox.FocusState == FocusState.Unfocused)
		{
			NameBox.Text = (flag ? _style.Value.Graph.Name : _anim.Value.Name);
		}
		NameBox.PlaceholderText = (flag ? Loc.T("Style name") : Loc.T("Animation name"));
		DocumentGlyph.Glyph = (flag ? "\ue9e9" : "\ue805");
		DirtyDot.Visibility = ((!(flag ? _style.Dirty : _anim.Dirty)) ? Visibility.Collapsed : Visibility.Visible);
		UndoButton.IsEnabled = (flag ? _style.CanUndo : _anim.CanUndo);
		RedoButton.IsEnabled = (flag ? _style.CanRedo : _anim.CanRedo);
		ExportStyleItem.IsEnabled = flag;
		ExportAnimsItem.IsEnabled = !flag;
		DrivePanel.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			RefreshStyle(force);
			return;
		}
		if ((force || _shownStyleMode || _shownAnim != _anim.Revision) && (force || !EditingDetails()))
		{
			BuildAnimationDetails();
			_shownAnim = _anim.Revision;
			_shapeShown = DetailsShape(_anim.Value);
		}
		_shownStyleMode = false;
		RefreshTimeline();
		RefreshNote();
	}

	private void RefreshTimeline()
	{
		float duration = _built?.Duration ?? ((_anim.Value.Kind == AnimSourceKind.Empty) ? _anim.Value.EmptyDuration : 1f);
		Timeline.Show(duration, _anim.Value.Settings.Fps, _anim.Value.Keys, _joint);
	}

	private void RefreshWelcome()
	{
		bool flag = _editing == Editing.Animation && _animId.Length == 0 && !_anim.Dirty && _anim.Value.Kind == AnimSourceKind.Empty && _anim.Value.Keys.Length == 0;
		WelcomeCard.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void OnWelcomeImport(object sender, RoutedEventArgs e)
	{
		OnImportFile(sender, e);
	}

	private void OnWelcomeGame(object sender, RoutedEventArgs e)
	{
		OnOpenGame(sender, e);
	}

	private void OnWelcomeLibrary(object sender, RoutedEventArgs e)
	{
		LeftTabs.SelectedItem = AnimationsTab;
	}

	private void RefreshNote()
	{
		RefreshWelcome();
		string text;
		if (_editing == Editing.Style)
		{
			text = StyleNote();
		}
		else if (_buildError.Length > 0)
		{
			text = Loc.F("The animation could not be built: {0}", _buildError);
		}
		else
		{
			text = ((_built == null && _building) ? Loc.T("Building the animation…") : "");
		}
		AnimViewport viewport = _viewport;
		if (viewport != null)
		{
			string modelStatus = viewport.ModelStatus;
			if (modelStatus != null && modelStatus.Length > 0)
			{
				text = viewport.ModelStatus + ((text.Length > 0) ? ("\n" + text) : "");
			}
		}
		SceneNote.Text = text;
		SceneNote.Visibility = ((text.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private bool EditingDetails()
	{
		DependencyObject dependencyObject = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
		bool flag = false;
		DependencyObject dependencyObject2 = dependencyObject;
		while ((object)dependencyObject2 != null)
		{
			if (dependencyObject2 == DetailsPanel)
			{
				flag = true;
				break;
			}
			dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
		}
		if (flag)
		{
			if (!(dependencyObject is TextBox))
			{
				return IsInside(dependencyObject, typeof(NumberBox));
			}
			return true;
		}
		return false;
	}

	private static bool IsInside(DependencyObject? e, Type type)
	{
		while ((object)e != null)
		{
			if (type.IsInstanceOfType(e))
			{
				return true;
			}
			e = VisualTreeHelper.GetParent(e);
		}
		return false;
	}

	private void Rebuild()
	{
		StudioSession s = _session;
		if (s == null)
		{
			return;
		}
		_buildCancel?.Cancel();
		CancellationTokenSource cancel = (_buildCancel = new CancellationTokenSource());
		int generation = ++_buildGeneration;
		AnimAsset asset = Animation;
		AnimBody body = Body;
		string sourceKey = asset.Kind switch
		{
			AnimSourceKind.File => asset.Id + "|" + asset.SourceFile, 
			AnimSourceKind.Game => asset.GameResource + "|" + asset.GameAnimation, 
			_ => "", 
		};
		bool newSource = sourceKey != _sourceKey;
		_building = true;
		RefreshNote();
		Task.Run(async () =>
		{
			await Task.Delay(60, cancel.Token);
			AnimSource animSource = ((asset.Kind == AnimSourceKind.Empty) ? null : s.AnimationSource(asset, cancel.Token));
			RigAnimation rigAnimation = null;
			string item = "";
			try
			{
				rigAnimation = AnimBuild.Build(asset, animSource, body, cancel.Token);
			}
			catch (Exception ex) when ((ex is InvalidDataException || ex is InvalidOperationException || ex is ArgumentException) ? true : false)
			{
				item = ex.Message;
			}
			Vector3[][] item2 = null;
			if (rigAnimation != null && (object)animSource != null && !AnimRetarget.IsGameRig(animSource.Skeleton))
			{
				try
				{
					SourceClip clip = AnimBuild.Clip(animSource, asset.SourceClip);
					item2 = AnimRetarget.SourcePoses(animSource.Skeleton, clip, rigAnimation.Rig, AnimBuild.Mapping(asset, animSource.Skeleton), asset.Settings.HeadingDegrees, rigAnimation.HipScale, new Vector3(1.1f, 0f, 0f), asset.Settings.InPlace, cancel.Token);
				}
				catch (InvalidDataException)
				{
				}
			}
			return (source: animSource, built: rigAnimation, poses: item2, error: item);
		}, cancel.Token).ContinueWith((Task<(AnimSource source, RigAnimation built, Vector3[][] poses, string error)> t) => DispatcherQueue.TryEnqueue(() =>
		{
			if (generation == _buildGeneration)
			{
				_building = false;
				if (!t.IsCanceled)
				{
					if (t.IsFaulted)
					{
						Exception baseException = t.Exception.GetBaseException();
						_buildError = baseException.Message;
						_built = null;
						if (newSource)
						{
							_source = null;
							_sourceKey = sourceKey;
							_sourceError = baseException.Message;
						}
					}
					else
					{
						var (animSource, rigAnimation, sourcePoses, buildError) = t.Result;
						_buildError = buildError;
						_built = rigAnimation;
						if (newSource || (object)animSource != _source)
						{
							_source = animSource;
							_sourceKey = sourceKey;
							_sourceError = "";
						}
						_sourcePoses = sourcePoses;
						_sourceParents = (((object)animSource == null) ? Array.Empty<int>() : animSource.Skeleton.Bones.Select((SourceBone b) => b.Parent).ToArray());
						if (rigAnimation != null && _time > rigAnimation.Duration)
						{
							_time = ((rigAnimation.Duration > 0f) ? (_time % rigAnimation.Duration) : 0f);
						}
					}
					InlineArray5<object> buffer = default;
					buffer[0] = _sourceKey;
					buffer[1] = _sourceError;
					buffer[2] = _buildError;
					buffer[3] = string.Join(",", _built?.Notes ?? Array.Empty<string>());
					buffer[4] = _built == null;
					string text = string.Join("|", (ReadOnlySpan<object?>)buffer);
					if (_editing == Editing.Animation)
					{
						if (text != _detailsFor)
						{
							_detailsFor = text;
							_shownAnim = -1L;
							Refresh();
						}
						else
						{
							RefreshTimeline();
							RefreshNote();
						}
					}
				}
			}
		}), TaskScheduler.Default);
	}

	private bool TextDue()
	{
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		if (totalSeconds - _textAt < 0.1)
		{
			return false;
		}
		_textAt = totalSeconds;
		return true;
	}

	private void OnSceneFrame()
	{
		AnimViewport viewport = _viewport;
		if (viewport == null)
		{
			return;
		}
		double totalSeconds = _clock.Elapsed.TotalSeconds;
		float dt = (float)Math.Clamp(totalSeconds - _lastFrame, 0.0, 0.1);
		_lastFrame = totalSeconds;
		if (_editing == Editing.Style)
		{
			StepStyle(viewport, dt);
		}
		else
		{
			StepAnimation(viewport, dt);
		}
		if (!(totalSeconds - _statsAt < 0.2))
		{
			_statsAt = totalSeconds;
			StatsText.Text = Stats(viewport);
			if (_editing == Editing.Animation)
			{
				TimeText.Text = Loc.F("{0:0.00} s / {1:0.00} s · frame {2}", _time, _built?.Duration ?? 0f, (int)MathF.Round(_time * (_built?.Fps ?? 30f)));
			}
			RefreshNote();
		}
	}

	private void StepAnimation(AnimViewport v, float dt)
	{
		v.Mix = null;
		v.Animation = _built;
		RigAnimation built = _built;
		if (built == null)
		{
			v.SourceSkeleton = null;
			return;
		}
		if (_playing && built.Duration > 0f)
		{
			_time += dt * _speed;
			if (_time > built.Duration)
			{
				if (_loopPlayback)
				{
					_time %= built.Duration;
				}
				else
				{
					_time = built.Duration;
					_playing = false;
					PlayIcon.Glyph = "\ue768";
				}
			}
		}
		v.Time = _time;
		Timeline.SetTime(_time);
		if (v.ShowSource)
		{
			Vector3[][] sourcePoses = _sourcePoses;
			if (sourcePoses != null && sourcePoses.Length > 0)
			{
				AnimSource source = _source;
				if ((object)source != null)
				{
					AnimSettings settings = _anim.Value.Settings;
					SourceClip sourceClip = source.Clips.FirstOrDefault((SourceClip c) => c.Name == _anim.Value.SourceClip) ?? source.Clips[0];
					int num = Math.Clamp((int)MathF.Round((settings.TrimStart + _time * settings.Speed) * sourceClip.Fps), 0, sourcePoses.Length - 1);
					v.SourceSkeleton = (sourcePoses[0], sourcePoses[num], _sourceParents);
					return;
				}
			}
		}
		v.SourceSkeleton = null;
	}

	private string Stats(AnimViewport v)
	{
		string text = ((Body == AnimBody.Female) ? "woman_base" : "man_base");
		if (_editing == Editing.Style)
		{
			LocomotionSnapshot snapshot = _snapshot;
			if ((object)snapshot == null)
			{
				return Loc.F("{0} · {1:0} fps", text, v.Fps);
			}
			string text2 = Loc.F("{0} · state {1} · {2} clips playing · {3:0} fps", text, snapshot.State, snapshot.Samples.Length, v.Fps);
			string transition = snapshot.Transition;
			return text2 + ((transition != null) ? ("\n" + Loc.F("crossfade {0} ({1:0%})", transition, snapshot.Mix)) : "");
		}
		RigAnimation built = _built;
		if (built == null)
		{
			return Loc.F("{0} · {1:0} fps", text, v.Fps);
		}
		string text3 = Loc.F("{0} · {1} frames at {2:0.#} fps · {3:0.00} s · {4:0} fps", text, built.Frames, built.Fps, built.Duration, v.Fps);
		if (_anim.Value.Settings.Loop)
		{
			(float Degrees, float Metres) tuple = built.LoopSeam();
			float item = tuple.Degrees;
			float item2 = tuple.Metres;
			text3 = text3 + "\n" + Loc.F("loop seam {0:0.#}° · {1:0.000} m", item, item2);
		}
		if (v.Failed)
		{
			text3 = text3 + "\n" + Loc.F("The 3D scene stopped: {0}", v.Failure);
		}
		return text3;
	}

	internal void SetPlaying(bool playing)
	{
		_playing = playing;
		PlayIcon.Glyph = (playing ? "\ue769" : "\ue768");
		_lastFrame = _clock.Elapsed.TotalSeconds;
	}

	internal void Seek(float time)
	{
		_time = Math.Max(0f, Math.Min(time, _built?.Duration ?? time));
		SetPlaying(playing: false);
	}

	private void Step(int frames)
	{
		float num = _built?.Fps ?? 30f;
		SetPlaying(playing: false);
		float max = _built?.Duration ?? 0f;
		_time = Math.Clamp(MathF.Round(_time * num + (float)frames) / num, 0f, max);
	}

	private void OnRestart(object sender, RoutedEventArgs e)
	{
		_time = 0f;
		if (_editing == Editing.Style)
		{
			ResetMachine();
		}
		SetPlaying(playing: true);
	}

	private void OnPlayPause(object sender, RoutedEventArgs e)
	{
		SetPlaying(!_playing);
	}

	private void OnStepBack(object sender, RoutedEventArgs e)
	{
		Step(-1);
	}

	private void OnStepForward(object sender, RoutedEventArgs e)
	{
		Step(1);
	}

	private void OnLoopToggle(object sender, RoutedEventArgs e)
	{
		_loopPlayback = LoopToggle.IsChecked == true;
	}

	private void OnSpeedChoice(object sender, SelectionChangedEventArgs e)
	{
		if (SpeedChoice.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			_speed = float.Parse(tag, CultureInfo.InvariantCulture);
		}
	}

	internal void SelectJoint(string? joint)
	{
		if (!(_joint == joint))
		{
			_joint = joint;
			AnimViewport viewport = _viewport;
			if (viewport != null)
			{
				viewport.SelectedJoint = joint;
			}
			if (_editing == Editing.Animation)
			{
				RefreshTimeline();
				BuildAnimationDetails();
				_shownAnim = _anim.Revision;
			}
		}
	}

	internal void AddKey(string bone, float time)
	{
		List<AnimKey> list = (from k in _anim.Value.Keys
			where k.Bone == bone
			orderby k.Time
			select k).ToList();
		if (!list.Any((AnimKey k) => MathF.Abs(k.Time - time) < 0.0001f))
		{
			Quaternion q;
			Vector3 move;
			if (list.Count != 0)
			{
				(q, move) = AnimEdit.Evaluate(list, time);
			}
			else
			{
				Quaternion identity = Quaternion.Identity;
				Vector3 zero = Vector3.Zero;
				move = zero;
				q = identity;
			}
			AnimKey key = new AnimKey(bone, time, AnimMath.ToEuler(q), move);
			_anim.Edit((AnimAsset a) =>
			{
				AnimAsset animAsset = a with { };
				AnimKey[] keys = a.Keys;
				int num = 0;
				AnimKey[] array = new AnimKey[1 + keys.Length];
				ReadOnlySpan<AnimKey> readOnlySpan = new ReadOnlySpan<AnimKey>(keys);
				readOnlySpan.CopyTo(new Span<AnimKey>(array).Slice(num, readOnlySpan.Length));
				num += readOnlySpan.Length;
				array[num] = key;
				animAsset.Keys = array;
				return animAsset;
			});
			SelectJoint(bone);
		}
	}

	internal AnimAsset? SaveAnimation()
	{
		if (_session == null)
		{
			return null;
		}
		AnimAsset animAsset = _session.Animations.Save(Animation, Thumbnail());
		_animId = animAsset.Id;
		_anim.Dirty = false;
		Status?.Invoke(Loc.F("{0} saved in your animation library.", animAsset.Name));
		Refresh(force: true);
		QueueAutoExportsFor(animAsset.Id);
		return animAsset;
	}

	internal LocomotionStyle? SaveStyle()
	{
		if (_session == null)
		{
			return null;
		}
		LocomotionStyle locomotionStyle = Style;
		if (locomotionStyle.Id.Length > 0)
		{
			LocomotionStyle style = _session.Animations.GetStyle(locomotionStyle.Id);
			if ((object)style != null)
			{
				locomotionStyle = locomotionStyle with
				{
					Open77 = style.Open77 with
					{
						ExportFolder = ((locomotionStyle.Open77.ExportFolder.Length > 0) ? locomotionStyle.Open77.ExportFolder : style.Open77.ExportFolder)
					}
				};
			}
		}
		LocomotionStyle locomotionStyle2 = _session.Animations.SaveStyle(locomotionStyle);
		_styleId = locomotionStyle2.Id;
		_style.Dirty = false;
		Status?.Invoke(Loc.F("{0} saved in your Open77 packages.", locomotionStyle2.Name));
		Refresh();
		QueueAutoExport(locomotionStyle2.Id);
		return locomotionStyle2;
	}

	private byte[]? Thumbnail()
	{
		(byte[], int, int)? tuple = _viewport?.Capture();
		if (tuple.HasValue)
		{
			(byte[], int, int) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item2 >= 8)
			{
				try
				{
					return VfxImages.Png(valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, 256);
				}
				catch (Exception ex) when (!(ex is OutOfMemoryException))
				{
					return null;
				}
			}
		}
		return null;
	}

	private void RefreshLibrary()
	{
		StudioSession session = _session;
		if (session == null)
		{
			return;
		}
		string query = LibrarySearch.Text.Trim();
		bool flag = LeftTabs.SelectedItem == StylesTab;
		List<LibraryRow> list = (flag ? (from x in session.Animations.ListStyles()
			where Match(x.Name)
			select new LibraryRow(x.Id, x.Name, PackageLabel(x), Style: true)).ToList() : (from x in session.Animations.List()
			where Match(x.Name)
			select new LibraryRow(x.Id, x.Name, SourceLabel(x), Style: false)).ToList());
		LibraryList.Items.Clear();
		foreach (LibraryRow item in list)
		{
			LibraryList.Items.Add(LibraryItem(item));
		}
		LibraryEmpty.Text = (flag ? Loc.T("Open77 packages are what an Open77 server loads. Make one with New ▸ Clip package (animations a script plays) or New ▸ Locomotion style (how players walk and run).") : Loc.T("Animations you save are kept here, for every project. Import a file (FBX, glTF, BVH...), start from one of the game's animations, or make an empty one."));
		LibraryEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		bool Match(string name)
		{
			if (query.Length != 0)
			{
				return name.Contains(query, StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	private string PackageLabel(LocomotionStyle p)
	{
		string text = (p.IsClipPackage ? Loc.F("clip package · {0} clips", p.Graph.Clips.Length) : Loc.F("locomotion style · {0} clips", p.Graph.Clips.Length));
		if (!p.Open77.LastExport.HasValue)
		{
			return text + " · " + Loc.T("not exported");
		}
		return text + " · " + ((p.Open77.LastStamp == p.Stamp(_session.Animations.Get)) ? Loc.T("exported") : Loc.T("to export again"));
	}

	private static string SourceLabel(AnimAsset a)
	{
		return a.Kind switch
		{
			AnimSourceKind.File => Loc.F("{0} file", System.IO.Path.GetExtension(a.SourceFile).TrimStart('.').ToUpperInvariant()) + ((a.SourceClip.Length > 0) ? (" · " + a.SourceClip) : ""), 
			AnimSourceKind.Game => Loc.F("game · {0}", a.GameAnimation), 
			_ => Loc.F("key poses · {0:0.#} s", a.EmptyDuration), 
		} + ((a.Keys.Length != 0) ? (" · " + Loc.F("{0} keys", a.Keys.Length)) : "");
	}

	private FrameworkElement LibraryItem(LibraryRow row)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 8.0,
			Padding = new Thickness(0.0, 4.0, 0.0, 4.0),
			Tag = row,
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(48.0)
				},
				new ColumnDefinition()
			}
		};
		string text = (row.Style ? "" : _session.Animations.ThumbnailPath(row.Id));
		FrameworkElement child;
		if (text.Length > 0 && File.Exists(text))
		{
			child = new Image
			{
				Width = 48.0,
				Height = 36.0,
				Stretch = Stretch.UniformToFill,
				Source = new BitmapImage(new Uri(text))
				{
					CreateOptions = BitmapCreateOptions.IgnoreImageCache
				}
			};
		}
		else
		{
			FontIcon fontIcon = new FontIcon();
			string glyph;
			if (!row.Style)
			{
				glyph = "\ue805";
			}
			else
			{
				LocomotionStyle? style = _session.Animations.GetStyle(row.Id);
				glyph = (((object)style != null && style.IsClipPackage) ? "\ue8f1" : "\ue9e9");
			}
			fontIcon.Glyph = glyph;
			fontIcon.FontSize = 16.0;
			fontIcon.Foreground = VfxFields.Brush("TextSecondaryBrush");
			child = fontIcon;
		}
		grid.Children.Add(new Border
		{
			Child = child,
			Width = 48.0,
			Height = 36.0,
			CornerRadius = new CornerRadius(3.0),
			Background = VfxFields.Brush("ThumbBackgroundBrush")
		});
		StackPanel stackPanel = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = row.Name,
			FontWeight = VfxFields.SemiBold,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = row.Detail,
			Style = VfxFields.Res("HintStyle"),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		return grid;
	}

	private void OnLibrarySearch(object sender, TextChangedEventArgs e)
	{
		RefreshLibrary();
	}

	private void OnLeftTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
	{
		RefreshLibrary();
	}

	private void OnLibraryItem(object sender, ItemClickEventArgs e)
	{
		StudioSession session = _session;
		if (session == null || !(e.ClickedItem is FrameworkElement { Tag: LibraryRow tag }))
		{
			return;
		}
		if (tag.Style)
		{
			if (tag.Id != _styleId || _editing != Editing.Style)
			{
				LocomotionStyle style = session.Animations.GetStyle(tag.Id);
				if ((object)style != null)
				{
					OpenStyle(style);
				}
			}
		}
		else if (tag.Id != _animId || _editing != Editing.Animation)
		{
			AnimAsset animAsset = session.Animations.Get(tag.Id);
			if ((object)animAsset != null)
			{
				OpenAnimation(animAsset);
			}
		}
	}

	private void OnLibraryRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		StudioSession s = _session;
		if (s == null || !(e.OriginalSource is DependencyObject dependencyObject))
		{
			return;
		}
		LibraryRow row = null;
		DependencyObject dependencyObject2 = dependencyObject;
		while ((object)dependencyObject2 != null && (object)row == null)
		{
			if (dependencyObject2 is FrameworkElement { Tag: LibraryRow tag })
			{
				row = tag;
			}
			dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
		}
		if ((object)row == null)
		{
			return;
		}
		MenuFlyout menu = new MenuFlyout();
		if (!row.Style)
		{
			Item(Loc.T("Duplicate"), "\ue8c8", () =>
			{
				s.Animations.Duplicate(row.Id);
			});
			if (_editing == Editing.Style && _styleId.Length > 0)
			{
				Item(Loc.F("Add to {0}", Style.Name), "\ue710", () =>
				{
					AnimAsset animAsset = s.Animations.Get(row.Id);
					if ((object)animAsset != null)
					{
						AddClipToStyle(animAsset);
					}
				});
			}
			Item(Loc.T("New clip package with it…"), "\ue8f1", async () =>
			{
				AnimAsset a = s.Animations.Get(row.Id);
				bool flag = (object)a != null;
				string text = default;
				if (flag)
				{
					text = await AskName(Loc.T("New clip package"), a.Name);
					flag = text != null;
				}
				if (flag)
				{
					NewClipPackage(text, new _003C_003Ez__ReadOnlySingleElementList<AnimAsset>(a));
				}
			});
			Item(Loc.T("Delete"), "\ue74d", () =>
			{
				s.Animations.Delete(row.Id);
				if (row.Id == _animId)
				{
					_animId = "";
					_anim.Dirty = true;
				}
				Status?.Invoke(Loc.F("{0} deleted from your animation library.", row.Name));
			});
		}
		else
		{
			Item(Loc.T("Duplicate"), "\ue8c8", () =>
			{
				LocomotionStyle style = s.Animations.GetStyle(row.Id);
				if ((object)style != null)
				{
					s.Animations.SaveStyle(style with
					{
						Id = "",
						Graph = style.Graph with
						{
							Id = style.Graph.Id + "_copy",
							Name = style.Graph.Name + " copy"
						}
					});
				}
			});
			Item(Loc.T("Delete"), "\ue74d", () =>
			{
				s.Animations.DeleteStyle(row.Id);
				if (row.Id == _styleId)
				{
					_styleId = "";
					_style.Dirty = true;
				}
				Status?.Invoke(Loc.F("{0} deleted from your Open77 packages.", row.Name));
			});
		}
		menu.ShowAt((FrameworkElement)sender, e.GetPosition((FrameworkElement)sender));
		void Item(string text, string glyph, Action action)
		{
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = text,
				Icon = new FontIcon
				{
					Glyph = glyph
				}
			};
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				action();
			};
			menu.Items.Add(menuFlyoutItem);
		}
	}

	private void OnBack(object sender, RoutedEventArgs e)
	{
		Back?.Invoke();
	}

	private void OnSave(object sender, RoutedEventArgs e)
	{
		if (_editing == Editing.Style)
		{
			SaveStyle();
		}
		else
		{
			SaveAnimation();
		}
	}

	private void OnUndo(object sender, RoutedEventArgs e)
	{
		if (_editing == Editing.Style)
		{
			_style.Undo();
		}
		else
		{
			_anim.Undo();
		}
	}

	private void OnRedo(object sender, RoutedEventArgs e)
	{
		if (_editing == Editing.Style)
		{
			_style.Redo();
		}
		else
		{
			_anim.Redo();
		}
	}

	private void OnNewEmpty(object sender, RoutedEventArgs e)
	{
		NewEmpty(Loc.T("New animation"), 2f);
	}

	private void OnNewStyle(object sender, RoutedEventArgs e)
	{
		NewStyle(Loc.T("Custom walk style"));
	}

	internal void NewEmpty(string name, float seconds)
	{
		OpenAnimation(new AnimAsset
		{
			Name = name,
			Kind = AnimSourceKind.Empty,
			EmptyDuration = Math.Clamp(seconds, 0.05f, 600f)
		}, dirty: true);
		Status?.Invoke(Loc.T("An empty animation on the rest pose: click a joint, then add key poses."));
	}

	internal void NewStyle(string name, string? id = null)
	{
		string id2 = id ?? FreeStyleId(name);
		OpenStyle(new LocomotionStyle
		{
			Graph = LocomotionGraph.Starter(id2, name)
		}, dirty: true);
		Status?.Invoke(Loc.T("A new locomotion style: give each state an animation of your library (Clips), then try it with the parameters at the top right."));
	}

	private static string CustomStyleId(string name)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = name.Normalize(NormalizationForm.FormD).ToLowerInvariant();
		foreach (char c in text)
		{
			if (char.IsAsciiLetterOrDigit(c))
			{
				stringBuilder.Append(c);
			}
			else
			{
				bool flag;
				switch (c)
				{
				case ' ':
				case '-':
				case '.':
				case '_':
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				if (flag && stringBuilder.Length > 0)
				{
					if (stringBuilder[stringBuilder.Length - 1] != '_')
					{
						stringBuilder.Append('_');
					}
				}
			}
			if (stringBuilder.Length >= 40)
			{
				break;
			}
		}
		string text2 = stringBuilder.ToString().Trim('_');
		if (text2.Length == 0)
		{
			return "style";
		}
		if (!char.IsAsciiLetter(text2[0]))
		{
			return "s_" + text2;
		}
		return text2;
	}

	private string FreeStyleId(string name)
	{
		string text = CustomStyleId(name);
		HashSet<string> hashSet = _session?.Animations.ListStyles().Select((LocomotionStyle p) => p.Graph.Id).ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>();
		int num = 2;
		while (hashSet.Contains(text))
		{
			text = CustomStyleId(name) + "_" + num;
			num++;
		}
		return text;
	}

	private void OnNameCommitted(object sender, RoutedEventArgs e)
	{
		string name = NameBox.Text.Trim();
		if (_editing == Editing.Style)
		{
			if (name.Length > 0 && name != _style.Value.Graph.Name)
			{
				_style.Edit((LocomotionStyle s) => s with
				{
					Graph = s.Graph with
					{
						Name = name
					}
				});
			}
			else
			{
				NameBox.Text = _style.Value.Graph.Name;
			}
		}
		else if (name.Length > 0 && name != _anim.Value.Name)
		{
			_anim.Edit((AnimAsset a) => a with
			{
				Name = name
			});
		}
		else
		{
			NameBox.Text = _anim.Value.Name;
		}
	}

	private void OnNameKey(object sender, KeyRoutedEventArgs e)
	{
		if (e.Key == VirtualKey.Enter)
		{
			OnNameCommitted(sender, e);
			Scene.Focus(FocusState.Programmatic);
			e.Handled = true;
		}
	}

	private void OnBodyChoice(object sender, SelectionChangedEventArgs e)
	{
		AnimViewport viewport = _viewport;
		if (viewport != null && BodyChoice.SelectedItem is ComboBoxItem { Tag: string tag } && viewport.Body.ToString() != tag)
		{
			SetBody(Enum.Parse<AnimBody>(tag));
		}
	}

	internal void SetBody(AnimBody body)
	{
		AnimViewport viewport = _viewport;
		if (viewport != null && viewport.Body != body)
		{
			viewport.Body = body;
			BodyChoice.SelectedIndex = ((body == AnimBody.Female) ? 1 : 0);
			_built = null;
			_styleClips.Clear();
			_styleClipsRevision++;
			Rebuild();
			if (_editing == Editing.Style)
			{
				BuildStyleClips();
			}
		}
	}

	private void OnViewToggle(object sender, RoutedEventArgs e)
	{
		AnimViewport viewport = _viewport;
		if (viewport != null)
		{
			viewport.ShowCharacter = CharacterToggle.IsChecked == true;
			viewport.ShowSkeleton = SkeletonToggle.IsChecked == true;
			viewport.ShowSource = SourceToggle.IsChecked == true;
			viewport.ShowGrid = GridToggle.IsChecked == true;
			viewport.RootMotion = RootMotionToggle.IsChecked == true;
			viewport.Follow = FollowToggle.IsChecked == true;
		}
	}

	private void OnBackdropChoice(object sender, SelectionChangedEventArgs e)
	{
		AnimViewport viewport = _viewport;
		if (viewport != null && BackdropChoice.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			float[] array = (from x in tag.Split(',')
				select float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
			viewport.Background = new Vector3(array[0], array[1], array[2]);
		}
	}

	private void OnBottomTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
	{
		bool flag = sender.SelectedItem == GraphTab;
		Timeline.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		Graph.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
	}

	internal bool EditAnimation(Func<AnimAsset, AnimAsset> change, bool quiet = false)
	{
		if (_editing != Editing.Animation)
		{
			SetEditing(Editing.Animation);
		}
		if (!quiet)
		{
			return _anim.Edit(change);
		}
		long revision = _anim.Revision;
		QuietEdit(change);
		return _anim.Revision != revision;
	}

	internal void PutAnimation(AnimAsset asset)
	{
		if (_editing != Editing.Animation)
		{
			SetEditing(Editing.Animation);
		}
		_anim.Edit((AnimAsset _) => asset.Validated());
	}

	internal void PutStyle(LocomotionStyle style)
	{
		if (_editing != Editing.Style)
		{
			SetEditing(Editing.Style);
		}
		_style.Edit((LocomotionStyle _) => style);
	}

	internal void Undo(int steps)
	{
		for (int i = 0; i < steps; i++)
		{
			if (_editing == Editing.Style)
			{
				_style.Undo();
			}
			else
			{
				_anim.Undo();
			}
		}
	}

	internal void Redo(int steps)
	{
		for (int i = 0; i < steps; i++)
		{
			if (_editing == Editing.Style)
			{
				_style.Redo();
			}
			else
			{
				_anim.Redo();
			}
		}
	}

	internal void ShowStyleMode(bool style)
	{
		SetEditing(style ? Editing.Style : Editing.Animation);
	}

	internal void SetPlaybackSpeed(float speed)
	{
		_speed = Math.Clamp(speed, 0.01f, 10f);
	}

	internal void SetLoopPlayback(bool loop)
	{
		_loopPlayback = loop;
		LoopToggle.IsChecked = loop;
	}

	internal void Restart()
	{
		OnRestart(this, new RoutedEventArgs());
	}

	private void OnKeys(object sender, KeyRoutedEventArgs e)
	{
		object focusedElement = FocusManager.GetFocusedElement(XamlRoot);
		bool flag = ((focusedElement is TextBox || focusedElement is AutoSuggestBox) ? true : false);
		bool flag2 = flag || IsInside(focusedElement as DependencyObject, typeof(NumberBox)) || IsInside(focusedElement as DependencyObject, typeof(TextBox));
		bool flag3 = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
		if (flag3 && e.Key == VirtualKey.S)
		{
			OnSave(this, e);
			e.Handled = true;
		}
		else
		{
			if (flag2)
			{
				return;
			}
			if (flag3 && e.Key == VirtualKey.Z)
			{
				OnUndo(this, e);
				e.Handled = true;
				return;
			}
			if (flag3 && e.Key == VirtualKey.Y)
			{
				OnRedo(this, e);
				e.Handled = true;
				return;
			}
			if (e.Key == VirtualKey.Space)
			{
				SetPlaying(!_playing);
				e.Handled = true;
				return;
			}
			if (e.Key == VirtualKey.F)
			{
				_viewport?.Frame3D();
				e.Handled = true;
				return;
			}
			if (e.Key == VirtualKey.Left && _editing == Editing.Animation)
			{
				Step(-1);
				e.Handled = true;
				return;
			}
			if (e.Key == VirtualKey.Right && _editing == Editing.Animation)
			{
				Step(1);
				e.Handled = true;
				return;
			}
			if (e.Key == VirtualKey.K)
			{
				string joint = _joint;
				if (joint != null && _editing == Editing.Animation)
				{
					AddKey(joint, MathF.Round(_time * _anim.Value.Settings.Fps) / _anim.Value.Settings.Fps);
					e.Handled = true;
					return;
				}
			}
			if (e.Key == VirtualKey.Escape)
			{
				SelectJoint(null);
				e.Handled = true;
			}
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///Animation/AnimWorkspace.xaml");
			Application.LoadComponent(this, resourceLocator, ComponentResourceLocation.Application);
		}
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void Connect(int connectionId, object target)
	{
		switch (connectionId)
		{
		case 2:
			BottomRow = target.As<RowDefinition>();
			break;
		case 3:
			Timeline = target.As<AnimTimeline>();
			break;
		case 4:
			Graph = target.As<LocomotionCanvas>();
			break;
		case 5:
			BottomTabs = target.As<SelectorBar>();
			BottomTabs.SelectionChanged += OnBottomTab;
			break;
		case 6:
			TimelineTab = target.As<SelectorBarItem>();
			break;
		case 7:
			GraphTab = target.As<SelectorBarItem>();
			break;
		case 8:
			target.As<Button>().Click += OnRestart;
			break;
		case 9:
			target.As<Button>().Click += OnStepBack;
			break;
		case 10:
			target.As<Button>().Click += OnPlayPause;
			break;
		case 11:
			target.As<Button>().Click += OnStepForward;
			break;
		case 12:
			LoopToggle = target.As<ToggleButton>();
			LoopToggle.Click += OnLoopToggle;
			break;
		case 13:
			SpeedChoice = target.As<ComboBox>();
			SpeedChoice.SelectionChanged += OnSpeedChoice;
			break;
		case 14:
			TimeText = target.As<TextBlock>();
			break;
		case 15:
			PlayIcon = target.As<FontIcon>();
			break;
		case 16:
			DetailsPanel = target.As<StackPanel>();
			break;
		case 17:
			DetailsGlyph = target.As<FontIcon>();
			break;
		case 18:
			DetailsTitle = target.As<TextBlock>();
			break;
		case 19:
			DetailsSubtitle = target.As<TextBlock>();
			break;
		case 20:
			Scene = target.As<SwapChainPanel>();
			break;
		case 21:
			DrivePanel = target.As<Border>();
			break;
		case 22:
			SceneNote = target.As<TextBlock>();
			break;
		case 23:
			WelcomeCard = target.As<Border>();
			break;
		case 24:
			target.As<Button>().Click += OnWelcomeImport;
			break;
		case 25:
			target.As<Button>().Click += OnWelcomeGame;
			break;
		case 26:
			target.As<Button>().Click += OnWelcomeLibrary;
			break;
		case 27:
			DriveStack = target.As<StackPanel>();
			break;
		case 28:
			StatsText = target.As<TextBlock>();
			break;
		case 29:
			LeftTabs = target.As<SelectorBar>();
			LeftTabs.SelectionChanged += OnLeftTab;
			break;
		case 30:
			LibrarySearch = target.As<TextBox>();
			LibrarySearch.TextChanged += OnLibrarySearch;
			break;
		case 31:
			LibraryList = target.As<ListView>();
			LibraryList.ItemClick += OnLibraryItem;
			LibraryList.RightTapped += OnLibraryRightTapped;
			break;
		case 32:
			LibraryEmpty = target.As<TextBlock>();
			break;
		case 33:
			AnimationsTab = target.As<SelectorBarItem>();
			break;
		case 34:
			StylesTab = target.As<SelectorBarItem>();
			break;
		case 35:
			BodyChoice = target.As<ComboBox>();
			BodyChoice.SelectionChanged += OnBodyChoice;
			break;
		case 36:
			CharacterToggle = target.As<ToggleButton>();
			CharacterToggle.Click += OnViewToggle;
			break;
		case 37:
			SkeletonToggle = target.As<ToggleButton>();
			SkeletonToggle.Click += OnViewToggle;
			break;
		case 38:
			SourceToggle = target.As<ToggleButton>();
			SourceToggle.Click += OnViewToggle;
			break;
		case 39:
			GridToggle = target.As<ToggleButton>();
			GridToggle.Click += OnViewToggle;
			break;
		case 40:
			RootMotionToggle = target.As<ToggleButton>();
			RootMotionToggle.Click += OnViewToggle;
			break;
		case 41:
			FollowToggle = target.As<ToggleButton>();
			FollowToggle.Click += OnViewToggle;
			break;
		case 42:
			BackdropChoice = target.As<ComboBox>();
			BackdropChoice.SelectionChanged += OnBackdropChoice;
			break;
		case 43:
			target.As<Button>().Click += OnBack;
			break;
		case 44:
			DocumentGlyph = target.As<FontIcon>();
			break;
		case 45:
			NameBox = target.As<TextBox>();
			NameBox.LostFocus += OnNameCommitted;
			NameBox.KeyDown += OnNameKey;
			break;
		case 46:
			DirtyDot = target.As<Ellipse>();
			break;
		case 47:
			target.As<Button>().Click += OnImportFile;
			break;
		case 48:
			target.As<Button>().Click += OnOpenGame;
			break;
		case 49:
			target.As<Button>().Click += OnSave;
			break;
		case 50:
			UndoButton = target.As<Button>();
			UndoButton.Click += OnUndo;
			break;
		case 51:
			RedoButton = target.As<Button>();
			RedoButton.Click += OnRedo;
			break;
		case 52:
			ExportStyleItem = target.As<MenuFlyoutItem>();
			ExportStyleItem.Click += OnExportStyle;
			break;
		case 53:
			target.As<MenuFlyoutItem>().Click += OnExportClips;
			break;
		case 54:
			ExportAnimsItem = target.As<MenuFlyoutItem>();
			ExportAnimsItem.Click += OnExportAnims;
			break;
		case 55:
			target.As<MenuFlyoutItem>().Click += OnNewEmpty;
			break;
		case 56:
			target.As<MenuFlyoutItem>().Click += OnNewClipPackage;
			break;
		case 57:
			target.As<MenuFlyoutItem>().Click += OnNewStyle;
			break;
		}
		_contentLoaded = true;
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public IComponentConnector GetBindingConnector(int connectionId, object target)
	{
		return null;
	}
}
