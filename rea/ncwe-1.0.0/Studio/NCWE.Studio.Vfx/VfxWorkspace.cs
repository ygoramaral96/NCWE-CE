using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using NCWE.Core;
using NCWE.Core.Fx;
using NCWE.Formats;
using NCWE.Formats.Fx;
using WinRT;
using WinRT.NCWE_StudioVtableClasses;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;

namespace NCWE.Studio.Vfx;

[WinRTRuntimeClassName("Microsoft.UI.Xaml.IUIElementOverrides")]
[WinRTExposedType(typeof(NCWE_Studio_Vfx_VfxWorkspaceWinRTTypeDetails))]
public sealed class VfxWorkspace : UserControl, IComponentConnector
{
	private sealed record LibraryRow(string Id, string Name, string Detail)
	{
		public override string ToString()
		{
			return Name;
		}
	}

	private static readonly Color EmissionColor = ColorHelper.FromArgb(byte.MaxValue, 224, 145, 58);

	private static readonly Color SpawnColor = ColorHelper.FromArgb(byte.MaxValue, 109, 186, 106);

	private static readonly Color UpdateColor = ColorHelper.FromArgb(byte.MaxValue, 217, 96, 79);

	private static readonly Color RenderColor = ColorHelper.FromArgb(byte.MaxValue, 156, 123, 224);

	private static readonly Color EffectColor = ColorHelper.FromArgb(byte.MaxValue, 61, 125, 202);

	private GameArchiveIndex? _index;

	private VfxLibrary? _library;

	private VfxViewport? _viewport;

	private VfxDocument _document = new VfxDocument(VfxPresets.Effect("empty").Make());

	private long _shownStructure = -1L;

	private long _shownRevision = -1L;

	private VfxSelection _shownDetails = new VfxSelection((VfxPart)(-1));

	private (VfxSelection Owner, string Key, int Channels, bool Color, string Title)? _curve;

	private double _statsAt;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private RowDefinition BottomRow;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private VfxTimeline Timeline;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid CurvePane;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel CurveSide;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private VfxCurveEditor Curves;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBar BottomTabs;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem TimelineTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem CurveTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button PlayButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton LoopToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox SpeedChoice;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock TimeText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private FontIcon PlayIcon;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ColumnDefinition StackColumn;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ColumnDefinition DetailsColumn;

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
	private TextBlock SceneNote;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock StatsText;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBar LeftTabs;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ScrollViewer StackScroll;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Grid LibraryPane;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox LibrarySearch;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ListView LibraryList;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBlock LibraryEmpty;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private StackPanel StackPanel;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem StackTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private SelectorBarItem LibraryTab;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton GridToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton ShapesToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ToggleButton BoundsToggle;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox MotionChoice;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private ComboBox BackdropChoice;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button BackButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private TextBox NameBox;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Ellipse DirtyDot;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button SaveButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button UndoButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private Button RedoButton;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private MenuFlyout NewMenu;

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	private bool _contentLoaded;

	internal Action? Back { get; set; }

	internal Func<string?>? PlaceInWorld { get; set; }

	internal Action<string>? Status { get; set; }

	internal Func<IReadOnlyList<string>>? GameEffects { get; set; }

	internal Action<string, Vector3>? PlaySound { get; set; }

	internal Func<string, IEnumerable<string>>? FindSounds { get; set; }

	internal Func<string, int, IReadOnlyList<string>>? FindTextures { get; set; }

	internal Func<Task<string?>>? PickFolder { get; set; }

	internal Func<Task<string?>>? PickImage { get; set; }

	internal VfxDocument Document => _document;

	internal VfxViewport? Scene3D => _viewport;

	internal VfxLibrary? Library => _library;

	public bool IsOpen { get; private set; }

	private void BuildDetails()
	{
		DetailsPanel.Children.Clear();
		VfxAsset asset = _document.Asset;
		VfxSelection selection = _document.Selection;
		switch (selection.Part)
		{
		case VfxPart.Effect:
			EffectDetails(asset);
			break;
		case VfxPart.Emitter:
			EmitterDetails(selection.Emitter, asset.Emitters[selection.Emitter]);
			break;
		case VfxPart.Emission:
			EmissionDetails(selection.Emitter, asset.Emitters[selection.Emitter]);
			break;
		case VfxPart.Module:
			ModuleDetails(selection.Emitter, selection.Index, asset.Emitters[selection.Emitter].Modules[selection.Index]);
			break;
		case VfxPart.Renderer:
			RendererDetails(selection.Emitter, asset.Emitters[selection.Emitter]);
			break;
		case VfxPart.Light:
			LightDetails(selection.Index, asset.Lights[selection.Index]);
			break;
		case VfxPart.Sound:
			SoundDetails(selection.Index, asset.Sounds[selection.Index]);
			break;
		}
	}

	private void Head(string glyph, string title, string subtitle)
	{
		DetailsGlyph.Glyph = glyph;
		DetailsTitle.Text = title;
		DetailsSubtitle.Text = subtitle;
		DetailsSubtitle.Visibility = ((subtitle.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void Add(UIElement e)
	{
		DetailsPanel.Children.Add(e);
	}

	private void Edit(Action<VfxAsset> change, string? merge = null, bool structure = false)
	{
		_document.Edit(change, structure, merge);
	}

	private void EffectDetails(VfxAsset a)
	{
		Head("\ue945", a.Name, a.Source.StartsWith("game:", StringComparison.Ordinal) ? Loc.F("A copy of the game's {0}", a.Source.Substring(5)) : Loc.T("The whole effect: its time line and what the game does with it."));
		Add(VfxFields.Row(Loc.T("Name"), VfxFields.Text(a.Name, (string t) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Name = t;
			}, null, structure: true);
		})));
		Add(VfxFields.Section(Loc.T("Time line")));
		Add(VfxFields.Row(Loc.T("Length (s)"), VfxFields.Number(a.Length, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Length = (float)v;
			}, "length");
		}, 0.05, 120.0, 0.1, 2), Loc.T("How long the effect's time line lasts")));
		Add(VfxFields.Row(Loc.T("Loops"), VfxFields.Toggle(a.Loop, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Loop = on;
			});
		}), Loc.T("Plays again and again while it is kept alive (a fire); off: plays once (an explosion)")));
		if (a.Loop)
		{
			Add(VfxFields.Row(Loc.T("Loop from (s)"), VfxFields.Number(a.LoopStart, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.LoopStart = (float)v;
				}, "loopstart");
			}, 0.0, a.Length, 0.1, 2)));
			Add(VfxFields.Row(Loc.T("Loop to (s)"), VfxFields.Number((a.LoopEnd > a.LoopStart) ? a.LoopEnd : a.Length, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.LoopEnd = (float)v;
				}, "loopend");
			}, 0.0, a.Length, 0.1, 2)));
		}
		Add(VfxFields.Row(Loc.T("Prewarm (s)"), VfxFields.Number(a.Prewarm, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Prewarm = (float)v;
			}, "prewarm");
		}, 0.0, 30.0, 0.5, 2), Loc.T("Simulated before the first frame: a fire that already burns")));
		Add(VfxFields.Section(Loc.T("In the game")));
		Add(VfxFields.Row(Loc.T("Hidden beyond (m)"), VfxFields.Number(a.AutoHideDistance, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.AutoHideDistance = (float)v;
			}, "autohide");
		}, 1.0, 2000.0, 5.0, 0)));
		Bounds3 bounds = VfxCompiler.Bounds(a);
		Add(VfxFields.Hint(Loc.F("Reaches about {0:0.#} m around its origin ({1} emitters, {2} lights, {3} sounds).", bounds.Max.X, a.Emitters.Count, a.Lights.Count, a.Sounds.Count)));
		Add(VfxFields.Section(Loc.T("Notes")));
		TextBox textBox = VfxFields.Text(a.Notes, (string t) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Notes = t;
			});
		}, Loc.T("What it is for, where it comes from..."));
		textBox.AcceptsReturn = true;
		textBox.TextWrapping = TextWrapping.Wrap;
		textBox.MinHeight = 60.0;
		Add(textBox);
	}

	private void EmitterDetails(int i, VfxEmitter e)
	{
		Head("\ue8b9", e.Name, Loc.F("Emitter {0} of {1}", i + 1, _document.Asset.Emitters.Count));
		Add(VfxFields.Row(Loc.T("Name"), VfxFields.Text(e.Name, (string t) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Name = x.UniqueEmitterName(t, x.Emitters[i]);
			}, null, structure: true);
		})));
		Add(VfxFields.Row(Loc.T("Enabled"), VfxFields.Toggle(e.Enabled, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Enabled = on;
			});
		})));
		Add(VfxFields.Row(Loc.T("Solo"), VfxFields.Toggle(e.Solo, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Solo = on;
			});
		}), Loc.T("Plays only the solo emitters in this scene (the game plays them all)")));
		Add(VfxFields.Section(Loc.T("Particles")));
		Add(VfxFields.Row(Loc.T("At most"), VfxFields.Number(e.MaxParticles, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].MaxParticles = (int)v;
			}, "max");
		}, 1.0, 4096.0, 10.0, 0), Loc.T("Particles alive at once; the game's budget is per emitter")));
		Add(VfxFields.Row(Loc.T("Follow the emitter"), VfxFields.Toggle(e.Local, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Local = on;
			});
		}), Loc.T("On: particles move with the emitter (an aura); off: they stay where they were born (a trail of smoke)")));
		if (!e.Local)
		{
			Add(VfxFields.Row(Loc.T("Spread births along the motion"), VfxFields.Toggle(e.SubFrameEmission, (bool on) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].SubFrameEmission = on;
				});
			}), Loc.T("Particles born in one frame are placed along the way the effect moved during it: unbroken trails behind a fast projectile")));
		}
		Add(VfxFields.Row(Loc.T("Sort by distance"), VfxFields.Toggle(e.Sorted, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Sorted = on;
			});
		}), Loc.T("Draws far particles first (smoke that hides what is behind it)")));
		Add(VfxFields.Section(Loc.T("Stack")));
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0
		};
		(VfxPart, string, string)[] array = new (VfxPart, string, string)[2]
		{
			(VfxPart.Emission, "\ue916", Loc.T("Emission: when and how many")),
			(VfxPart.Renderer, "\ue790", Loc.T("Render: how particles are drawn"))
		};
		for (int num = 0; num < array.Length; num++)
		{
			(VfxPart, string, string) tuple = array[num];
			VfxPart item = tuple.Item1;
			string item2 = tuple.Item2;
			string item3 = tuple.Item3;
			Button button = new Button
			{
				Content = Labelled(item2, item3),
				HorizontalAlignment = HorizontalAlignment.Stretch,
				HorizontalContentAlignment = HorizontalAlignment.Left
			};
			VfxPart p = item;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_document.Select(new VfxSelection(p, i));
			};
			stackPanel.Children.Add(button);
		}
		Add(stackPanel);
		Add(VfxFields.Hint(Loc.T("Modules: + on Particle spawn or Particle update in the stack. Ctrl+D duplicates the emitter, Delete removes what is selected.")));
	}

	private void EmissionDetails(int i, VfxEmitter e)
	{
		Head("\ue916", Loc.T("Emission"), e.Name);
		Add(VfxFields.Section(Loc.T("Cycle")));
		Add(VfxFields.Row(Loc.T("Cycles"), VfxFields.Number(e.Loops, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Loops = (int)v;
			}, "loops");
		}, 0.0, 1000.0, 1.0, 0), Loc.T("How many times it emits for its duration; 0: forever")));
		Add(VfxFields.Row(Loc.T("Duration (s)"), VfxFields.Number(e.Duration, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Duration = (float)v;
			}, "duration");
		}, 0.01, 600.0, 0.1, 2), Loc.T("One cycle; rates and over-cycle values follow it")));
		Add(VfxFields.Row(Loc.T("Random shorter to"), VfxFields.Number((e.DurationLow < 0f) ? (-1f) : e.DurationLow, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].DurationLow = ((v < 0.0) ? (-1f) : ((float)v));
			}, "durationlow");
		}, -1.0, 600.0, 0.1, 2), Loc.T("-1: always the same duration")));
		Add(VfxFields.Row(Loc.T("Delay (s)"), VfxFields.Number(e.Delay, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Delay = (float)v;
			}, "delay");
		}, 0.0, 600.0, 0.05, 2), Loc.T("Waits before it starts (drag its bar on the time line too)")));
		Add(VfxFields.Row(Loc.T("Random delay from"), VfxFields.Number((e.DelayLow < 0f) ? (-1f) : e.DelayLow, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].DelayLow = ((v < 0.0) ? (-1f) : ((float)v));
			}, "delaylow");
		}, -1.0, 600.0, 0.05, 2), Loc.T("-1: always the same delay")));
		Add(VfxFields.Row(Loc.T("Delay first cycle only"), VfxFields.Toggle(e.DelayOnce, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].DelayOnce = on;
			});
		})));
		Add(VfxFields.Section(Loc.T("Rate")));
		VfxSelection owner = new VfxSelection(VfxPart.Emission, i);
		Add(VfxFields.Value(Loc.T("Per second"), e.SpawnRate, 1, color: false, "", Loc.T("Particles born per second, over the cycle"), (VfxValue v, string merge) =>
		{
			SetValue(owner, "rate", v, (merge.Length > 0) ? ("rate" + merge) : null);
		}, () =>
		{
			EditCurve(owner, "rate", 1, color: false, Loc.F("{0} · spawn rate", e.Name));
		}));
		Add(VfxFields.Row(Loc.T("At start"), VfxFields.Number(e.InitialParticles, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].InitialParticles = (int)v;
			}, "initial");
		}, 0.0, 4096.0, 1.0, 0), Loc.T("Particles born at once when it starts")));
		Add(VfxFields.Section(Loc.T("Bursts")));
		for (int num = 0; num < e.Bursts.Count; num++)
		{
			int k = num;
			VfxBurst vfxBurst = e.Bursts[num];
			Grid grid = new Grid
			{
				ColumnSpacing = 4.0
			};
			for (int num2 = 0; num2 < 5; num2++)
			{
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = ((num2 == 4) ? GridLength.Auto : new GridLength(1.0, GridUnitType.Star))
				});
			}
			Cell(0, VfxFields.Number(vfxBurst.Time, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Bursts[k].Time = (float)v;
				}, "burst-t" + k);
			}, 0.0, 600.0, 0.05, 2), Loc.T("At (s, in the cycle)"));
			Cell(1, VfxFields.Number(vfxBurst.Count, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Bursts[k].Count = (int)v;
				}, "burst-n" + k);
			}, 0.0, 4096.0, 1.0, 0), Loc.T("Particles"));
			Cell(2, VfxFields.Number(vfxBurst.TimeRange, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Bursts[k].TimeRange = (float)v;
				}, "burst-r" + k);
			}, 0.0, 60.0, 0.05, 2), Loc.T("Spread over (s)"));
			Cell(3, VfxFields.Number(vfxBurst.Repeat, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Bursts[k].Repeat = (float)v;
				}, "burst-p" + k);
			}, 0.0, 600.0, 0.05, 2), Loc.T("Again every (s; 0: once)"));
			Cell(4, VfxFields.IconButton("\ue711", Loc.T("Delete"), () =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Bursts.RemoveAt(k);
				}, null, structure: true);
			}), Loc.T("Delete"));
			Add(grid);
			void Cell(int column, UIElement element, string tip)
			{
				Grid.SetColumn((FrameworkElement)element, column);
				ToolTipService.SetToolTip(element, tip);
				grid.Children.Add(element);
			}
		}
		if (e.Bursts.Count > 0)
		{
			Add(VfxFields.Hint(Loc.T("At (s) · particles · spread over (s) · again every (s)")));
		}
		Button button = new Button
		{
			Content = Labelled("\ue710", Loc.T("Add a burst")),
			IsEnabled = (e.Bursts.Count < 16)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Bursts.Add(new VfxBurst());
			}, null, structure: true);
		};
		Add(button);
	}

	private void ModuleDetails(int i, int m, VfxModule module)
	{
		VfxModuleDef def = module.Def;
		VfxEmitter e = _document.Asset.Emitters[i];
		Head(def.Glyph, Loc.T(def.Label), Loc.F("{0} · {1}", e.Name, (def.Stage == VfxStage.Spawn) ? Loc.T("Particle spawn") : Loc.T("Particle update")));
		Add(VfxFields.Hint(Loc.T(def.Description) + (def.Simulated ? "" : (" " + Loc.T("Exported, not played by the editor")))));
		Add(VfxFields.Row(Loc.T("Enabled"), VfxFields.Toggle(module.Enabled, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Modules[m].Enabled = on;
			});
		})));
		if (def.Params.Length == 0)
		{
			return;
		}
		VfxSelection owner = new VfxSelection(VfxPart.Module, i, m);
		List<VfxParam> list = def.Params.Where((VfxParam vfxParam) =>
		{
			VfxSlot slot = vfxParam.Slot;
			return slot >= VfxSlot.SidePositiveX && slot <= VfxSlot.SideNegativeZ;
		}).ToList();
		VfxParam[] array = def.Params;
		foreach (VfxParam p in array)
		{
			string label = Loc.T(p.Label);
			string hint = ((p.Hint.Length > 0) ? Loc.T(p.Hint) : "");
			switch (p.Type)
			{
			case VfxParamType.Value:
				Add(VfxFields.Value(label, module.Value(p.Key), p.Channels, p.Color, p.Unit, hint, (VfxValue v, string merge) =>
				{
					SetValue(owner, p.Key, v, (merge.Length > 0) ? (p.Key + merge) : null);
				}, () =>
				{
					EditCurve(owner, p.Key, p.Channels, p.Color, Loc.F("{0} · {1} · {2}", e.Name, Loc.T(def.Label), label));
				}));
				continue;
			case VfxParamType.Toggle:
				if (list.Contains(p))
				{
					continue;
				}
				Add(VfxFields.Row(label, VfxFields.Toggle(module.Flag(p.Key), (bool on) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Modules[m].Flags[p.Key] = on;
					});
				}), hint));
				continue;
			case VfxParamType.Vector:
				Add(VfxFields.Row(label, VfxFields.Numbers(new float[3]
				{
					module.Number(p.Key),
					module.Number(p.Key, 1),
					module.Number(p.Key, 2)
				}, 3, (int c, double v) =>
				{
					Edit((VfxAsset x) =>
					{
						VfxModule vfxModule = x.Emitters[i].Modules[m];
						float[] array2 = new float[3]
						{
							vfxModule.Number(p.Key),
							vfxModule.Number(p.Key, 1),
							vfxModule.Number(p.Key, 2)
						};
						array2[c] = (float)v;
						vfxModule.Numbers[p.Key] = array2;
					}, p.Key + c);
				}, p.Min, p.Max), hint));
				continue;
			}
			Add(VfxFields.Row((p.Unit.Length > 0) ? (label + " (" + Loc.T(p.Unit) + ")") : label, VfxFields.Number(module.Number(p.Key), (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Modules[m].Numbers[p.Key] = new float[1] { (float)v };
				}, p.Key);
			}, p.Min, p.Max, (p.Type == VfxParamType.Integer) ? 1.0 : 0.1, (p.Type != VfxParamType.Integer) ? 3 : 0), hint));
		}
		if (list.Count > 0)
		{
			Add(VfxFields.Section(Loc.T("Halves it fills")));
			VariableSizedWrapGrid variableSizedWrapGrid = new VariableSizedWrapGrid
			{
				Orientation = Orientation.Horizontal,
				MaximumRowsOrColumns = 3,
				ItemWidth = 100.0
			};
			foreach (VfxParam p2 in list)
			{
				variableSizedWrapGrid.Children.Add(VfxFields.Check(Loc.T(p2.Label), module.Flag(p2.Key), (bool on) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Modules[m].Flags[p2.Key] = on;
					});
				}));
			}
			Add(variableSizedWrapGrid);
		}
		Button button = new Button
		{
			Content = Labelled("\ue777", Loc.T("Reset to defaults")),
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Modules[m] = new VfxModule(def.Kind)
				{
					Enabled = module.Enabled
				};
			});
		};
		Add(button);
	}

	private void RendererDetails(int i, VfxEmitter e)
	{
		VfxRenderer r = e.Renderer;
		Head("\ue790", Loc.T("Render"), e.Name);
		if (!VfxCompiler.ToEmitter(e, 1u).Drawable)
		{
			Add(VfxFields.Hint((r.Shader == FxShader.Unsupported) ? Loc.F("The editor does not draw the game's {0} template: it is kept and exported as it is. Choose Fire and smoke or Picture to draw it here.", System.IO.Path.GetFileName(r.TemplatePath)) : Loc.T("Beams are drawn by the game, not by the editor yet.")));
		}
		(FxDrawer Drawer, string Label, string Hint)[] drawers = VfxCatalog.Drawers;
		int num = Array.FindIndex(drawers, ((FxDrawer Drawer, string Label, string Hint) d) => d.Drawer == r.Drawer);
		Add(VfxFields.Row(Loc.T("Drawn as"), VfxFields.Choice(drawers.Select(((FxDrawer Drawer, string Label, string Hint) d) => Loc.T(d.Label)).ToArray(), (num >= 0) ? num : 0, (int k) =>
		{
			Edit((VfxAsset x) =>
			{
				VfxRenderer renderer = x.Emitters[i].Renderer;
				renderer.Drawer = drawers[k].Drawer;
				if (renderer.Drawer == FxDrawer.Mesh)
				{
					renderer.Shader = FxShader.Mesh;
					renderer.Template = "";
				}
				else if (renderer.Shader == FxShader.Mesh)
				{
					renderer.Shader = FxShader.Generic;
					renderer.Template = "";
				}
			}, null, structure: true);
		}), (num >= 0) ? Loc.T(drawers[Math.Max(num, 0)].Hint) : ""));
		if (r.Drawer != FxDrawer.Mesh)
		{
			string[] array = new string[3]
			{
				Loc.T("Fire and smoke (blackbody)"),
				Loc.T("Picture (generic particle)"),
				Loc.F("Game template: {0}", System.IO.Path.GetFileName(r.TemplatePath))
			};
			int selected = ((r.Shader != FxShader.Blackbody) ? ((r.Shader == FxShader.Generic) ? 1 : 2) : 0);
			ComboBox field = VfxFields.Choice((r.Shader == FxShader.Unsupported) ? array : array[..2], selected, (int k) =>
			{
				if (k != 2)
				{
					Edit((VfxAsset x) =>
					{
						VfxRenderer renderer = x.Emitters[i].Renderer;
						renderer.Shader = ((k != 0) ? FxShader.Generic : FxShader.Blackbody);
						renderer.Template = "";
					}, null, structure: true);
				}
			});
			Add(VfxFields.Row(Loc.T("Material"), field, Loc.T("Blackbody: a fire picture's heat becomes light, its smoke is lit; generic: a tinted picture, added as light or blended")));
		}
		Add(VfxFields.Row(Loc.T("Template"), VfxFields.Text(r.Template, (string t) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Renderer.Template = t.Trim();
			});
		}, r.TemplatePath), Loc.T("The game's material template the export names (empty: the material's own)")));
		if (r.Drawer == FxDrawer.Mesh)
		{
			Add(VfxFields.Section(Loc.T("Meshes")));
			for (int num2 = 0; num2 < r.Meshes.Count; num2++)
			{
				int at = num2;
				Grid grid = new Grid
				{
					ColumnSpacing = 4.0
				};
				grid.ColumnDefinitions.Add(new ColumnDefinition());
				grid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				grid.Children.Add(VfxFields.Text(r.Meshes[num2], (string t) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.Meshes[at] = t.Trim();
					});
				}));
				Button button = VfxFields.IconButton("\ue711", Loc.T("Delete"), () =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.Meshes.RemoveAt(at);
					}, null, structure: true);
				});
				Grid.SetColumn(button, 1);
				grid.Children.Add(button);
				Add(grid);
			}
			TextBox e2 = VfxFields.Text("", (string t) =>
			{
				if (t.Trim().Length > 0)
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.Meshes.Add(t.Trim());
					}, null, structure: true);
				}
			}, Loc.T("Add a mesh: its depot path (.mesh)"));
			Add(e2);
			Add(VfxFields.Row(Loc.T("Orientation"), VfxFields.Choice(new _003C_003Ez__ReadOnlyArray<string>(new string[3]
			{
				Loc.T("Turned by 3D rotation"),
				Loc.T("Along its motion"),
				Loc.T("Unturned")
			}), (int)r.MeshOrientation, (int k) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Renderer.MeshOrientation = (FxMeshOrientation)k;
				});
			})));
		}
		else
		{
			Add(VfxFields.Section(Loc.T("Pictures")));
			foreach (string item in VfxCatalog.TextureSlots((r.Shader == FxShader.Unsupported) ? FxShader.Generic : r.Shader).Concat(r.Textures.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				Add(TextureRow(i, item, r.Textures.GetValueOrDefault(item, "")));
			}
			if (r.Drawer == FxDrawer.MotionBlur)
			{
				Add(VfxFields.Row(Loc.T("Stretch per m/s"), VfxFields.Number(r.StretchPerVelocity, (double v) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.StretchPerVelocity = (float)v;
					}, "stretch");
				}, 0.0, 10.0, 0.01)));
			}
			FxDrawer drawer = r.Drawer;
			if ((uint)(drawer - 6) <= 3u)
			{
				Add(VfxFields.Row(Loc.T("Picture repeats per metre"), VfxFields.Number(r.TexturesPerUnit, (double v) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.TexturesPerUnit = (float)v;
					}, "repeats");
				}, 0.0001, 100.0, 0.05, 4), Loc.T("1: the picture repeats every metre along the ribbon; small values stretch it over the whole trail")));
			}
			if (r.Drawer == FxDrawer.EmitterOrientation)
			{
				Add(VfxFields.Row(Loc.T("Plane (pitch yaw roll)"), VfxFields.Numbers(r.Orientation, 3, (int c, double v) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.Orientation[c] = (float)v;
					}, "orient" + c);
				}, -360.0, 360.0, 5.0, axisTags: false), Loc.T("0 0 0: flat on the ground; pitch 90: standing up")));
			}
			Add(VfxFields.Row(Loc.T("Pivot offset"), VfxFields.Number(r.PivotOffset, (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Renderer.PivotOffset = (float)v;
				}, "pivot");
			}, -10.0, 10.0, 0.05)));
		}
		Add(VfxFields.Section(Loc.T("Material settings")));
		VfxMaterialParam[] known = VfxCatalog.MaterialParams(r.Shader);
		VfxMaterialParam[] array2 = known;
		foreach (VfxMaterialParam p in array2)
		{
			Add(MaterialRow(i, p, r));
		}
		List<string> list = r.Scalars.Keys.Where((string k) => !known.Any((VfxMaterialParam vfxMaterialParam) => vfxMaterialParam.Name.Equals(k, StringComparison.OrdinalIgnoreCase))).Order().ToList();
		List<string> list2 = r.Vectors.Keys.Where((string k) => !known.Any((VfxMaterialParam vfxMaterialParam) => vfxMaterialParam.Name.Equals(k, StringComparison.OrdinalIgnoreCase))).Order().ToList();
		if (list.Count + list2.Count <= 0)
		{
			return;
		}
		Add(VfxFields.Section(Loc.T("Other settings of the template")));
		foreach (string item2 in list)
		{
			string key = item2;
			Add(VfxFields.Row(key, VfxFields.Number(r.Scalars[key], (double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Renderer.Scalars[key] = (float)v;
				}, "s-" + key);
			})));
		}
		foreach (string item3 in list2)
		{
			string key2 = item3;
			Add(VfxFields.Row(key2, VfxFields.Numbers(r.Vectors[key2], 4, (int c, double v) =>
			{
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Renderer.Vectors[key2][c] = (float)v;
				}, "v-" + key2 + c);
			}, -100000.0, 100000.0, 0.1, axisTags: false)));
		}
	}

	private FrameworkElement MaterialRow(int i, VfxMaterialParam p, VfxRenderer r)
	{
		string label = Loc.T(p.Label);
		string hint = ((p.Hint.Length > 0) ? Loc.T(p.Hint) : "");
		string kind = p.Kind;
		if (!(kind == "toggle"))
		{
			if (kind == "color")
			{
				float[] rgba = (r.Vectors.TryGetValue(p.Name, out float[] value) ? value : p.Default);
				return VfxFields.Row(label, VfxFields.ColorButton(rgba, (float[] value4) =>
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.Vectors[p.Name] = value4;
					}, "c-" + p.Name);
				}), hint);
			}
			float value2;
			return VfxFields.Row(label, VfxFields.Number(r.Scalars.TryGetValue(p.Name, out value2) ? value2 : p.Default[0], (double x2) =>
			{
				Edit((VfxAsset vfxAsset) =>
				{
					vfxAsset.Emitters[i].Renderer.Scalars[p.Name] = (float)x2;
				}, "s-" + p.Name);
			}, p.Min, p.Max), hint);
		}
		float value3;
		return VfxFields.Row(label, VfxFields.Toggle(r.Scalars.TryGetValue(p.Name, out value3) ? (value3 > 0.5f) : (p.Default[0] > 0.5f), (bool b) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Emitters[i].Renderer.Scalars[p.Name] = (b ? 1 : 0);
			});
		}), hint);
	}

	private FrameworkElement TextureRow(int i, string slot, string path)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 4.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBox textBox = VfxFields.Text(path, (string t) =>
		{
			Edit((VfxAsset x) =>
			{
				if (t.Trim().Length == 0)
				{
					x.Emitters[i].Renderer.Textures.Remove(slot);
				}
				else
				{
					x.Emitters[i].Renderer.Textures[slot] = t.Trim();
				}
			}, null, structure: true);
		}, Loc.T("Depot path of a picture (.xbm)"));
		ToolTipService.SetToolTip(textBox, path);
		grid.Children.Add(textBox);
		Button button = new Button
		{
			Content = new FontIcon
			{
				Glyph = "\ue8b9",
				FontSize = 13.0
			},
			Padding = new Thickness(7.0, 4.0, 7.0, 4.0)
		};
		ToolTipService.SetToolTip(button, Loc.T("Choose one of the game's particle pictures"));
		button.Flyout = TexturePicker(i, slot);
		Grid.SetColumn(button, 1);
		grid.Children.Add(button);
		return VfxFields.Row(Loc.T(VfxCatalog.TextureLabel(slot)), grid);
	}

	private Flyout TexturePicker(int i, string slot)
	{
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 6.0,
			Width = 440.0
		};
		TextBox search = new TextBox
		{
			PlaceholderText = Loc.T("Search pictures (fire, smoke, spark, flare, dot, noise...)")
		};
		ListView list = new ListView
		{
			Height = 320.0,
			SelectionMode = ListViewSelectionMode.Single
		};
		Flyout flyout = new Flyout
		{
			Content = stackPanel
		};
		search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Fill();
		};
		list.IsItemClickEnabled = true;
		list.ItemClick += (object _, ItemClickEventArgs e) =>
		{
			object obj = list.Items.OfType<ListViewItem>().FirstOrDefault((ListViewItem x) => x.Content == e.ClickedItem || x == e.ClickedItem)?.Tag ?? (e.ClickedItem as ListViewItem)?.Tag;
			if (obj is (string, string, FxShader, int, int) tuple)
			{
				var (path, _, _, columns, rows) = tuple;
				Edit((VfxAsset x) =>
				{
					VfxRenderer renderer = x.Emitters[i].Renderer;
					renderer.Textures[slot] = path;
					string text = slot;
					if ((text == "Diffuse" || text == "FireScatterAlpha") ? true : false)
					{
						bool flag = renderer.Shader == FxShader.Blackbody;
						renderer.Scalars[flag ? "subUVWidth" : "SubUVWidth"] = columns;
						renderer.Scalars[flag ? "subUVHeight" : "SubUVHeight"] = rows;
					}
				}, null, structure: true);
			}
			else
			{
				string p = obj as string;
				if (p != null)
				{
					Edit((VfxAsset x) =>
					{
						x.Emitters[i].Renderer.Textures[slot] = p;
					}, null, structure: true);
				}
			}
			flyout.Hide();
		};
		Button button = new Button
		{
			Content = Labelled("\ue8e5", Loc.T("Use an image file…")),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Left
		};
		button.Click += async (object _, RoutedEventArgs _) =>
		{
			flyout.Hide();
			bool flag = PickImage == null;
			string text = default;
			if (!flag)
			{
				text = await PickImage();
				flag = text == null;
			}
			if (flag)
			{
				return;
			}
			try
			{
				string depot = ImportTexture(text);
				Edit((VfxAsset x) =>
				{
					x.Emitters[i].Renderer.Textures[slot] = depot;
				}, null, structure: true);
			}
			catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is NotSupportedException || ex is UnauthorizedAccessException) ? true : false)
			{
				Status?.Invoke(Loc.F("The picture could not be read: {0}", ex.Message));
			}
		};
		stackPanel.Children.Add(search);
		stackPanel.Children.Add(list);
		stackPanel.Children.Add(button);
		stackPanel.Children.Add(VfxFields.Hint(Loc.T("Sheets (8x8, 2x2...) set the material's columns and rows when chosen from the suggestions.")));
		flyout.Opening += (object? _, object _) =>
		{
			Fill();
		};
		return flyout;
		void Fill()
		{
			list.Items.Clear();
			string text = search.Text.Trim();
			if (text.Length == 0)
			{
				(string, string, FxShader, int, int)[] suggestedTextures = VfxCatalog.SuggestedTextures;
				for (int j = 0; j < suggestedTextures.Length; j++)
				{
					(string, string, FxShader, int, int) tuple = suggestedTextures[j];
					list.Items.Add(new ListViewItem
					{
						Content = Loc.T(tuple.Item2) + " · " + System.IO.Path.GetFileName(tuple.Item1),
						Tag = tuple
					});
				}
			}
			else
			{
				Func<string, int, IReadOnlyList<string>> findTextures = FindTextures;
				if (findTextures != null)
				{
					foreach (string item in findTextures(text, 200))
					{
						list.Items.Add(new ListViewItem
						{
							Content = item,
							Tag = item
						});
					}
				}
			}
		}
	}

	private void LightDetails(int k, VfxLight l)
	{
		Head("\ue781", l.Name, Loc.T("A point light the effect shines (a flash, a glow)"));
		VfxSelection owner = new VfxSelection(VfxPart.Light, -1, k);
		Add(VfxFields.Row(Loc.T("Name"), VfxFields.Text(l.Name, (string t) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Name = t;
			}, null, structure: true);
		})));
		Add(VfxFields.Row(Loc.T("Enabled"), VfxFields.Toggle(l.Enabled, (bool on) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Enabled = on;
			});
		})));
		Add(VfxFields.Row(Loc.T("From (s)"), VfxFields.Number(l.Begin, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Begin = (float)v;
			}, "lb");
		}, 0.0, 600.0, 0.05, 2)));
		Add(VfxFields.Row(Loc.T("For (s)"), VfxFields.Number(l.Duration, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Duration = (float)v;
			}, "ld");
		}, 0.0, 600.0, 0.05, 2), Loc.T("0: to the end of the effect")));
		Add(VfxFields.Row(Loc.T("Offset (m)"), VfxFields.Numbers(l.Offset, 3, (int c, double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Offset[c] = (float)v;
			}, "lo" + c);
		}, -100.0, 100.0, 0.05)));
		string label = Loc.T("Color");
		float[] color = l.Color;
		int num = 0;
		float[] array = new float[1 + color.Length];
		ReadOnlySpan<float> readOnlySpan = new ReadOnlySpan<float>(color);
		readOnlySpan.CopyTo(new Span<float>(array).Slice(num, readOnlySpan.Length));
		num += readOnlySpan.Length;
		array[num] = 1f;
		Add(VfxFields.Row(label, VfxFields.ColorButton(array, (float[] rgba) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Color = rgba[..3];
			}, "lc");
		})));
		Add(VfxFields.Value(Loc.T("Radius"), l.Radius, 1, color: false, "m", Loc.T("Over the light's time"), (VfxValue v, string merge) =>
		{
			SetValue(owner, "radius", v, (merge.Length > 0) ? ("lr" + merge) : null);
		}, () =>
		{
			EditCurve(owner, "radius", 1, color: false, Loc.F("{0} · radius", l.Name));
		}));
		Add(VfxFields.Value(Loc.T("Intensity"), l.Intensity, 1, color: false, "", Loc.T("Over the light's time"), (VfxValue v, string merge) =>
		{
			SetValue(owner, "intensity", v, (merge.Length > 0) ? ("li" + merge) : null);
		}, () =>
		{
			EditCurve(owner, "intensity", 1, color: false, Loc.F("{0} · intensity", l.Name));
		}));
		Add(VfxFields.Row(Loc.T("Exposure (EV)"), VfxFields.Number(l.Ev, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Lights[k].Ev = (float)v;
			}, "lev");
		}, -10.0, 20.0, 0.5, 1)));
		Add(VfxFields.Hint(Loc.T("The scene shows where the light is and how far it reaches; it lights the world in the game.")));
	}

	private void SoundDetails(int k, VfxSound s)
	{
		Head("\ue767", (s.Event.Length > 0) ? s.Event : Loc.T("Sound"), Loc.T("A sound event of the game, played at a moment of the time line"));
		AutoSuggestBox autoSuggestBox = new AutoSuggestBox
		{
			Text = s.Event,
			PlaceholderText = Loc.T("Search the game's sounds (magic, fire, explosion...)"),
			QueryIcon = new SymbolIcon(Symbol.Find)
		};
		autoSuggestBox.TextChanged += (AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs e) =>
		{
			if (e.Reason == AutoSuggestionBoxTextChangeReason.UserInput && FindSounds != null)
			{
				sender.ItemsSource = ((sender.Text.Trim().Length < 2) ? null : FindSounds(sender.Text.Trim()).Take(60).ToList());
			}
		};
		autoSuggestBox.SuggestionChosen += (AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs e) =>
		{
			sender.Text = (e.SelectedItem as string) ?? sender.Text;
		};
		autoSuggestBox.QuerySubmitted += (AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs e) =>
		{
			string name = ((e.ChosenSuggestion as string) ?? sender.Text).Trim();
			Edit((VfxAsset x) =>
			{
				x.Sounds[k].Event = name;
			}, null, structure: true);
		};
		Add(VfxFields.Row(Loc.T("Event"), autoSuggestBox));
		Add(VfxFields.Row(Loc.T("At (s)"), VfxFields.Number(s.Begin, (double v) =>
		{
			Edit((VfxAsset x) =>
			{
				x.Sounds[k].Begin = (float)v;
			}, "sb");
		}, 0.0, 600.0, 0.05, 2)));
		Button button = new Button
		{
			Content = Labelled("\ue768", Loc.T("Listen")),
			IsEnabled = (s.Event.Length > 0)
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			PlaySound?.Invoke(s.Event, Vector3.Zero);
		};
		Add(button);
	}

	private void BuildStack()
	{
		VfxAsset asset = _document.Asset;
		VfxSelection selection = _document.Selection;
		StackPanel.Children.Clear();
		StackPanel.Children.Add(StackRow("\ue945", asset.Name, Loc.F("{0:0.##} s · {1}", asset.Length, asset.Loop ? Loc.T("loops") : Loc.T("plays once")), EffectColor, selection.Part == VfxPart.Effect, () =>
		{
			_document.Select(VfxSelection.Effect);
		}, indent: false, bold: true));
		for (int num = 0; num < asset.Emitters.Count; num++)
		{
			StackPanel.Children.Add(EmitterCard(num));
		}
		DropDownButton dropDownButton = new DropDownButton
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Left,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		dropDownButton.Content = Labelled("\ue710", Loc.T("Add emitter"));
		MenuFlyout menuFlyout = new MenuFlyout
		{
			Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft
		};
		VfxPresets.Preset[] emitters = VfxPresets.Emitters;
		foreach (VfxPresets.Preset preset in emitters)
		{
			VfxPresets.Preset p = preset;
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = Loc.T(p.Label),
				Icon = new FontIcon
				{
					Glyph = p.Glyph
				}
			};
			ToolTipService.SetToolTip(menuFlyoutItem, Loc.T(p.Description));
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				_document.AddEmitter(p.Make());
			};
			menuFlyout.Items.Add(menuFlyoutItem);
		}
		dropDownButton.Flyout = menuFlyout;
		StackPanel.Children.Add(dropDownButton);
		Grid grid = new Grid
		{
			ColumnSpacing = 6.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		Button button = new Button
		{
			Content = Labelled("\ue781", Loc.T("Add light")),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Left
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_document.Edit((VfxAsset x) =>
			{
				x.Lights.Add(new VfxLight
				{
					Name = Loc.T("Light") + " " + (x.Lights.Count + 1)
				});
			}, structure: true);
			_document.Select(new VfxSelection(VfxPart.Light, -1, _document.Asset.Lights.Count - 1));
		};
		Button button2 = new Button
		{
			Content = Labelled("\ue767", Loc.T("Add sound")),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Left
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			_document.Edit((VfxAsset x) =>
			{
				x.Sounds.Add(new VfxSound());
			}, structure: true);
			_document.Select(new VfxSelection(VfxPart.Sound, -1, _document.Asset.Sounds.Count - 1));
		};
		Grid.SetColumn(button2, 1);
		grid.Children.Add(button);
		grid.Children.Add(button2);
		StackPanel.Children.Add(grid);
		for (int num3 = 0; num3 < asset.Lights.Count; num3++)
		{
			int index = num3;
			VfxLight vfxLight = asset.Lights[num3];
			StackPanel.Children.Add(StackRow("\ue781", vfxLight.Name, Loc.F("from {0:0.##} s · radius {1}", vfxLight.Begin, VfxFields.Summary(vfxLight.Radius, 1, "m")), ColorHelper.FromArgb(byte.MaxValue, 214, 160, 60), selection.Part == VfxPart.Light && selection.Index == num3, () =>
			{
				_document.Select(new VfxSelection(VfxPart.Light, -1, index));
			}, indent: false, bold: false, enabled: true, null, () =>
			{
				_document.Edit((VfxAsset x) =>
				{
					x.Lights.RemoveAt(index);
				}, structure: true);
			}));
		}
		for (int num4 = 0; num4 < asset.Sounds.Count; num4++)
		{
			int index2 = num4;
			VfxSound vfxSound = asset.Sounds[num4];
			StackPanel.Children.Add(StackRow("\ue767", (vfxSound.Event.Length > 0) ? vfxSound.Event : Loc.T("(no sound chosen)"), Loc.F("at {0:0.##} s", vfxSound.Begin), ColorHelper.FromArgb(byte.MaxValue, 120, 200, 140), selection.Part == VfxPart.Sound && selection.Index == num4, () =>
			{
				_document.Select(new VfxSelection(VfxPart.Sound, -1, index2));
			}, indent: false, bold: false, enabled: true, null, () =>
			{
				_document.Edit((VfxAsset x) =>
				{
					x.Sounds.RemoveAt(index2);
				}, structure: true);
			}));
		}
	}

	private static StackPanel Labelled(string glyph, string text)
	{
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8.0,
			Children = 
			{
				(UIElement)new FontIcon
				{
					Glyph = glyph,
					FontSize = 13.0
				},
				(UIElement)new TextBlock
				{
					Text = text
				}
			}
		};
	}

	private Border EmitterCard(int index)
	{
		VfxEmitter vfxEmitter = _document.Asset.Emitters[index];
		VfxSelection selection = _document.Selection;
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 1.0
		};
		Grid head = new Grid
		{
			ColumnSpacing = 4.0,
			Padding = new Thickness(4.0, 4.0, 2.0, 4.0),
			Background = new SolidColorBrush((selection.Part == VfxPart.Emitter && selection.Emitter == index) ? ColorHelper.FromArgb(byte.MaxValue, 40, 54, 76) : ColorHelper.FromArgb(byte.MaxValue, 42, 44, 49))
		};
		head.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		head.ColumnDefinitions.Add(new ColumnDefinition());
		head.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		head.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		CheckBox enabled = new CheckBox
		{
			IsChecked = vfxEmitter.Enabled,
			MinWidth = 0.0,
			Padding = new Thickness(0.0),
			Margin = new Thickness(2.0, 0.0, 0.0, 0.0)
		};
		ToolTipService.SetToolTip(enabled, Loc.T("Enabled"));
		enabled.Click += (object _, RoutedEventArgs _) =>
		{
			_document.Edit((VfxAsset a) =>
			{
				a.Emitters[index].Enabled = enabled.IsChecked == true;
			});
		};
		head.Children.Add(enabled);
		TextBlock textBlock = new TextBlock
		{
			Text = vfxEmitter.Name,
			FontWeight = VfxFields.SemiBold,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis,
			Opacity = (vfxEmitter.Enabled ? 1.0 : 0.55)
		};
		Grid.SetColumn(textBlock, 1);
		head.Children.Add(textBlock);
		ToggleButton solo = new ToggleButton
		{
			IsChecked = vfxEmitter.Solo,
			Content = new FontIcon
			{
				Glyph = "\ue7b3",
				FontSize = 12.0
			},
			Padding = new Thickness(5.0, 3.0, 5.0, 3.0),
			MinWidth = 0.0,
			MinHeight = 0.0
		};
		ToolTipService.SetToolTip(solo, Loc.T("Solo: play only this emitter (and the other solo ones) here"));
		solo.Click += (object _, RoutedEventArgs _) =>
		{
			_document.Edit((VfxAsset a) =>
			{
				a.Emitters[index].Solo = solo.IsChecked == true;
			});
		};
		Grid.SetColumn(solo, 2);
		head.Children.Add(solo);
		Button button = new Button
		{
			Content = new FontIcon
			{
				Glyph = "\ue712",
				FontSize = 12.0
			},
			Style = VfxFields.Res("IconButtonStyle"),
			Padding = new Thickness(5.0, 3.0, 5.0, 3.0),
			MinWidth = 0.0,
			MinHeight = 0.0
		};
		MenuFlyout menu = new MenuFlyout();
		Item(Loc.T("Duplicate"), "\ue8c8", () =>
		{
			_document.DuplicateEmitter(index);
		});
		Item(Loc.T("Move up"), "\ue74a", () =>
		{
			_document.MoveEmitter(index, index - 1);
			_document.Select(new VfxSelection(VfxPart.Emitter, index - 1));
		}, index > 0);
		Item(Loc.T("Move down"), "\ue74b", () =>
		{
			_document.MoveEmitter(index, index + 1);
			_document.Select(new VfxSelection(VfxPart.Emitter, index + 1));
		}, index < _document.Asset.Emitters.Count - 1);
		menu.Items.Add(new MenuFlyoutSeparator());
		Item(Loc.T("Delete"), "\ue74d", () =>
		{
			_document.RemoveEmitter(index);
		});
		button.Flyout = menu;
		Grid.SetColumn(button, 3);
		head.Children.Add(button);
		head.Tapped += (object _, TappedRoutedEventArgs args) =>
		{
			DependencyObject dependencyObject = args.OriginalSource as DependencyObject;
			while ((object)dependencyObject != null && dependencyObject != head)
			{
				if ((dependencyObject is CheckBox || dependencyObject is Button || dependencyObject is ToggleButton) ? true : false)
				{
					return;
				}
				dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
			}
			_document.Select(new VfxSelection(VfxPart.Emitter, index));
		};
		stackPanel.Children.Add(head);
		string text = ((vfxEmitter.SpawnRate.Mode == FxValue.Mode.Constant && vfxEmitter.SpawnRate.A[0] == 0f) ? "" : Loc.F("{0}/s", VfxFields.Summary(vfxEmitter.SpawnRate, 1))) + ((vfxEmitter.Bursts.Count > 0) ? (((vfxEmitter.SpawnRate.A[0] == 0f && vfxEmitter.SpawnRate.Mode == FxValue.Mode.Constant) ? "" : " · ") + Loc.F("{0} bursts", vfxEmitter.Bursts.Count)) : "") + " · " + ((vfxEmitter.Loops <= 0) ? Loc.T("forever") : Loc.F("{0} × {1:0.##} s", vfxEmitter.Loops, vfxEmitter.Duration));
		stackPanel.Children.Add(StackRow("\ue916", Loc.T("Emission"), text.TrimStart(new char[2] { ' ', '·' }), EmissionColor, selection.Part == VfxPart.Emission && selection.Emitter == index, () =>
		{
			_document.Select(new VfxSelection(VfxPart.Emission, index));
		}, indent: true));
		VfxStage[] array = new VfxStage[2]
		{
			VfxStage.Spawn,
			VfxStage.Update
		};
		foreach (VfxStage vfxStage in array)
		{
			stackPanel.Children.Add(StageHeader(index, vfxStage));
			for (int num2 = 0; num2 < vfxEmitter.Modules.Count; num2++)
			{
				VfxModule vfxModule = vfxEmitter.Modules[num2];
				VfxModuleDef def = vfxModule.Def;
				if (def.Stage == vfxStage)
				{
					int index2 = num2;
					stackPanel.Children.Add(ModuleRow(index, index2, vfxModule, def, selection.Part == VfxPart.Module && selection.Emitter == index && selection.Index == num2));
				}
			}
		}
		VfxRenderer r = vfxEmitter.Renderer;
		string text2 = r.Textures.Values.FirstOrDefault();
		string text3;
		if (text2 != null)
		{
			text3 = System.IO.Path.GetFileNameWithoutExtension(text2);
		}
		else
		{
			text3 = ((r.Drawer == FxDrawer.Mesh) ? string.Join(", ", r.Meshes.Select(System.IO.Path.GetFileNameWithoutExtension)) : "");
		}
		string text4 = Loc.T(VfxCatalog.Drawers.FirstOrDefault(((FxDrawer Drawer, string Label, string Hint) d) => d.Drawer == r.Drawer).Label ?? r.Drawer.ToString());
		bool drawable = VfxCompiler.ToEmitter(vfxEmitter, 1u).Drawable;
		stackPanel.Children.Add(StackRow("\ue790", Loc.T("Render"), (drawable ? "" : Loc.T("not drawn here · ")) + text4 + ((text3.Length > 0) ? (" · " + text3) : ""), RenderColor, selection.Part == VfxPart.Renderer && selection.Emitter == index, () =>
		{
			_document.Select(new VfxSelection(VfxPart.Renderer, index));
		}, indent: true));
		return new Border
		{
			Child = stackPanel,
			CornerRadius = new CornerRadius(4.0),
			BorderThickness = new Thickness(1.0),
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			BorderBrush = ((selection.Emitter == index && selection.Part != VfxPart.Effect) ? VfxFields.Brush("AccentBrush") : VfxFields.Brush("HairlineBrush")),
			Background = VfxFields.Brush("CardBackgroundBrush")
		};
		void Item(string text5, string glyph, Action action, bool enabledItem = true)
		{
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = text5,
				Icon = new FontIcon
				{
					Glyph = glyph
				},
				IsEnabled = enabledItem
			};
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				action();
			};
			menu.Items.Add(menuFlyoutItem);
		}
	}

	private Grid StageHeader(int emitter, VfxStage stage)
	{
		Color color = ((stage == VfxStage.Spawn) ? SpawnColor : UpdateColor);
		Grid grid = new Grid
		{
			Padding = new Thickness(12.0, 5.0, 2.0, 1.0),
			ColumnSpacing = 4.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(new TextBlock
		{
			Text = ((stage == VfxStage.Spawn) ? Loc.T("Particle spawn") : Loc.T("Particle update")).ToUpperInvariant(),
			FontSize = 10.5,
			FontWeight = VfxFields.SemiBold,
			Foreground = new SolidColorBrush(color),
			VerticalAlignment = VerticalAlignment.Center,
			CharacterSpacing = 40
		});
		Button button = new Button
		{
			Content = new FontIcon
			{
				Glyph = "\ue710",
				FontSize = 11.0
			},
			Style = VfxFields.Res("IconButtonStyle"),
			Padding = new Thickness(5.0, 2.0, 5.0, 2.0),
			MinWidth = 0.0,
			MinHeight = 0.0
		};
		ToolTipService.SetToolTip(button, (stage == VfxStage.Spawn) ? Loc.T("Add a module run when a particle is born") : Loc.T("Add a module run over the particle's life"));
		MenuFlyout menuFlyout = new MenuFlyout();
		HashSet<FxModuleKind> hashSet = _document.Asset.Emitters[emitter].Modules.Select((VfxModule m) => m.Kind).ToHashSet();
		foreach (VfxModuleDef item in VfxCatalog.Modules.Where((VfxModuleDef vfxModuleDef) => vfxModuleDef.Stage == stage))
		{
			VfxModuleDef d = item;
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = Loc.T(d.Label) + (hashSet.Contains(d.Kind) ? "  ✓" : ""),
				Icon = new FontIcon
				{
					Glyph = d.Glyph
				}
			};
			ToolTipService.SetToolTip(menuFlyoutItem, Loc.T(d.Description));
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				_document.AddModule(emitter, d.Kind);
			};
			menuFlyout.Items.Add(menuFlyoutItem);
		}
		button.Flyout = menuFlyout;
		Grid.SetColumn(button, 1);
		grid.Children.Add(button);
		return grid;
	}

	private Grid ModuleRow(int emitter, int index, VfxModule module, VfxModuleDef def, bool selected)
	{
		VfxParam vfxParam = def.Params.FirstOrDefault((VfxParam p) => p.Type == VfxParamType.Value);
		string detail = (((object)vfxParam != null) ? VfxFields.Summary(module.Value(vfxParam.Key), vfxParam.Channels, vfxParam.Unit) : "");
		Grid row = StackRow(def.Glyph, Loc.T(def.Label), detail, (def.Stage == VfxStage.Spawn) ? SpawnColor : UpdateColor, selected, () =>
		{
			_document.Select(new VfxSelection(VfxPart.Module, emitter, index));
		}, indent: true, bold: false, module.Enabled, (bool on) =>
		{
			_document.Edit((VfxAsset a) =>
			{
				a.Emitters[emitter].Modules[index].Enabled = on;
			});
		}, () =>
		{
			_document.RemoveModule(emitter, index);
		});
		if (!def.Simulated)
		{
			ToolTipService.SetToolTip(row, Loc.T("Exported, not played by the editor"));
		}
		row.RightTapped += (object _, RightTappedRoutedEventArgs e) =>
		{
			MenuFlyout menuFlyout = new MenuFlyout();
			List<VfxModule> modules = _document.Asset.Emitters[emitter].Modules;
			int prev = modules.FindLastIndex(index - 1, (VfxModule x) => x.Def.Stage == def.Stage);
			int next = ((index + 1 < modules.Count) ? modules.FindIndex(index + 1, (VfxModule x) => x.Def.Stage == def.Stage) : (-1));
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = Loc.T("Move up"),
				Icon = new FontIcon
				{
					Glyph = "\ue74a"
				},
				IsEnabled = (index > 0 && prev >= 0)
			};
			menuFlyoutItem.Click += (object obj, RoutedEventArgs e2) =>
			{
				_document.MoveModule(emitter, index, prev);
				_document.Select(new VfxSelection(VfxPart.Module, emitter, prev));
			};
			MenuFlyoutItem menuFlyoutItem2 = new MenuFlyoutItem
			{
				Text = Loc.T("Move down"),
				Icon = new FontIcon
				{
					Glyph = "\ue74b"
				},
				IsEnabled = (next >= 0)
			};
			menuFlyoutItem2.Click += (object obj, RoutedEventArgs e2) =>
			{
				_document.MoveModule(emitter, index, next);
				_document.Select(new VfxSelection(VfxPart.Module, emitter, next));
			};
			MenuFlyoutItem menuFlyoutItem3 = new MenuFlyoutItem
			{
				Text = Loc.T("Delete"),
				Icon = new FontIcon
				{
					Glyph = "\ue74d"
				}
			};
			menuFlyoutItem3.Click += (object obj, RoutedEventArgs e2) =>
			{
				_document.RemoveModule(emitter, index);
			};
			menuFlyout.Items.Add(menuFlyoutItem);
			menuFlyout.Items.Add(menuFlyoutItem2);
			menuFlyout.Items.Add(new MenuFlyoutSeparator());
			menuFlyout.Items.Add(menuFlyoutItem3);
			menuFlyout.ShowAt(row, e.GetPosition(row));
			e.Handled = true;
		};
		return row;
	}

	private static Grid StackRow(string glyph, string title, string detail, Color color, bool selected, Action select, bool indent = false, bool bold = false, bool enabled = true, Action<bool>? toggle = null, Action? remove = null)
	{
		Grid grid = new Grid
		{
			ColumnSpacing = 6.0,
			Padding = new Thickness(indent ? 8 : 4, 4.0, 2.0, 4.0),
			MinHeight = 30.0,
			Background = new SolidColorBrush(selected ? ColorHelper.FromArgb(byte.MaxValue, 44, 60, 86) : Colors.Transparent)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(3.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(new Border
		{
			Background = new SolidColorBrush(color),
			CornerRadius = new CornerRadius(1.5),
			Opacity = (enabled ? 1.0 : 0.35)
		});
		if (toggle != null)
		{
			CheckBox box = new CheckBox
			{
				IsChecked = enabled,
				MinWidth = 0.0,
				Padding = new Thickness(0.0),
				Margin = new Thickness(0.0, -6.0, -6.0, -6.0)
			};
			box.Click += (object _, RoutedEventArgs _) =>
			{
				toggle(box.IsChecked == true);
			};
			Grid.SetColumn(box, 1);
			grid.Children.Add(box);
		}
		FontIcon fontIcon = new FontIcon
		{
			Glyph = glyph,
			FontSize = 13.0,
			Foreground = new SolidColorBrush(color),
			Opacity = (enabled ? 1.0 : 0.45)
		};
		Grid.SetColumn(fontIcon, 2);
		grid.Children.Add(fontIcon);
		StackPanel stackPanel = new StackPanel
		{
			Opacity = (enabled ? 1.0 : 0.5),
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = (bold ? 14.0 : 12.5),
			FontWeight = (bold ? VfxFields.SemiBold : FontWeights.Normal),
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		if (detail.Length > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = detail,
				FontSize = 11.0,
				Foreground = VfxFields.Brush("TextTertiaryBrush"),
				TextTrimming = TextTrimming.CharacterEllipsis
			});
		}
		Grid.SetColumn(stackPanel, 3);
		grid.Children.Add(stackPanel);
		if (remove != null)
		{
			Button button = VfxFields.IconButton("\ue711", Loc.T("Delete"), remove, 10.0);
			button.Opacity = 0.6;
			Grid.SetColumn(button, 4);
			grid.Children.Add(button);
		}
		grid.Tapped += (object _, TappedRoutedEventArgs e) =>
		{
			DependencyObject dependencyObject = e.OriginalSource as DependencyObject;
			while ((object)dependencyObject != null && dependencyObject != grid)
			{
				if ((dependencyObject is CheckBox || dependencyObject is Button) ? true : false)
				{
					return;
				}
				dependencyObject = VisualTreeHelper.GetParent(dependencyObject);
			}
			select();
		};
		grid.PointerEntered += (object _, PointerRoutedEventArgs _) =>
		{
			if (!selected)
			{
				grid.Background = new SolidColorBrush(ColorHelper.FromArgb(byte.MaxValue, 48, 50, 56));
			}
		};
		grid.PointerExited += (object _, PointerRoutedEventArgs _) =>
		{
			if (!selected)
			{
				grid.Background = new SolidColorBrush(Colors.Transparent);
			}
		};
		return grid;
	}

	private void OnPlaceInWorld(object sender, RoutedEventArgs e)
	{
		PlaceInWorld?.Invoke();
	}

	public VfxWorkspace()
	{
		InitializeComponent();
		Timeline.Seek = (float t) =>
		{
			_viewport?.Seek(t);
		};
		Timeline.SelectPart = (VfxSelection s) =>
		{
			_document.Select(s);
		};
		Timeline.EditAsset = (Action<VfxAsset> change, string merge) =>
		{
			_document.Edit(change, structure: false, merge);
		};
		Curves.Changed = OnCurveChanged;
		VfxPresets.EffectPreset[] effects = VfxPresets.Effects;
		foreach (VfxPresets.EffectPreset effectPreset in effects)
		{
			MenuFlyoutItem menuFlyoutItem = new MenuFlyoutItem
			{
				Text = Loc.T(effectPreset.Label),
				Icon = new FontIcon
				{
					Glyph = effectPreset.Glyph
				}
			};
			ToolTipService.SetToolTip(menuFlyoutItem, Loc.T(effectPreset.Description));
			VfxPresets.EffectPreset p = effectPreset;
			menuFlyoutItem.Click += (object _, RoutedEventArgs _) =>
			{
				NewEffect(p.Make());
			};
			NewMenu.Items.Add(menuFlyoutItem);
		}
		PreviewKeyDown += OnKeys;
		Loaded += (object _, RoutedEventArgs _) =>
		{
			Loc.Translate(this);
		};
	}

	internal void Attach(GameArchiveIndex index, VfxLibrary library)
	{
		if (_index != index || _library != library)
		{
			_index = index;
			_library = library;
			_viewport?.Dispose();
			_viewport = new VfxViewport(Scene, index, library)
			{
				Active = IsOpen
			};
			_viewport.Sound = (string name, Vector3 at) =>
			{
				PlaySound?.Invoke(name, at);
			};
			_viewport.Frame += OnSceneFrame;
			library.Changed += () =>
			{
				DispatcherQueue.TryEnqueue(RefreshLibrary);
			};
			Bind(_document);
			_viewport.FrameEffect();
			RefreshLibrary();
		}
	}

	internal void SetOpen(bool open)
	{
		IsOpen = open;
		Visibility = ((!open) ? Visibility.Collapsed : Visibility.Visible);
		VfxViewport viewport = _viewport;
		if (viewport != null)
		{
			viewport.Active = open;
		}
		if (open)
		{
			Refresh(force: true);
			RefreshLibrary();
			Scene.Focus(FocusState.Programmatic);
		}
	}

	internal void Open(VfxAsset asset)
	{
		Bind(new VfxDocument(asset));
		_viewport?.FrameEffect();
	}

	internal void NewEffect(VfxAsset asset)
	{
		if (ConfirmLeave())
		{
			asset.Id = "";
			Open(asset);
			Status?.Invoke(Loc.F("New effect: {0}. Save it to keep it in your library.", asset.Name));
		}
	}

	private bool ConfirmLeave()
	{
		if (_document.Dirty && _document.Asset.Emitters.Count > 0 && _library != null)
		{
			Save();
		}
		return true;
	}

	private void Bind(VfxDocument document)
	{
		_document.Changed -= OnDocumentChanged;
		_document.SelectionChanged -= OnSelectionChanged;
		_document = document;
		_document.Changed += OnDocumentChanged;
		_document.SelectionChanged += OnSelectionChanged;
		_curve = null;
		_shownStructure = -1L;
		_shownRevision = -1L;
		_shownDetails = new VfxSelection((VfxPart)(-1));
		_viewport?.Show(_document.Asset, restart: true);
		Refresh(force: true);
	}

	private void OnDocumentChanged(bool structure)
	{
		_viewport?.Show(_document.Asset);
		Refresh();
	}

	private void OnSelectionChanged()
	{
		Refresh();
	}

	private void Refresh(bool force = false)
	{
		VfxAsset asset = _document.Asset;
		if (NameBox.FocusState == FocusState.Unfocused)
		{
			NameBox.Text = asset.Name;
		}
		DirtyDot.Visibility = ((!_document.Dirty) ? Visibility.Collapsed : Visibility.Visible);
		UndoButton.IsEnabled = _document.CanUndo;
		RedoButton.IsEnabled = _document.CanRedo;
		bool flag = _shownDetails != _document.Selection;
		if ((force | flag) || _shownStructure != _document.StructureRevision || _shownRevision != _document.Revision)
		{
			BuildStack();
			_shownStructure = _document.StructureRevision;
		}
		if ((force | flag) || (_shownRevision != _document.Revision && !EditingDetails()))
		{
			BuildDetails();
			_shownDetails = _document.Selection;
		}
		_shownRevision = _document.Revision;
		Timeline.Show(asset, _document.Selection);
		VfxViewport viewport = _viewport;
		if (viewport != null)
		{
			viewport.HighlightEmitter = _document.Selection.Emitter;
		}
		RefreshCurve(!force);
		SceneNote.Visibility = ((asset.Emitters.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		SceneNote.Text = Loc.T("This effect has no emitter yet: add one from the stack on the left (Add emitter).");
	}

	private bool EditingDetails()
	{
		DependencyObject dependencyObject = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
		DependencyObject dependencyObject2 = dependencyObject;
		while ((object)dependencyObject2 != null)
		{
			if (dependencyObject2 == DetailsPanel)
			{
				bool flag = ((dependencyObject is TextBox || dependencyObject is NumberBox) ? true : false);
				if (!flag && (!(dependencyObject is FrameworkElement frameworkElement) || !(frameworkElement.Parent is NumberBox)))
				{
					return IsInside(dependencyObject, typeof(NumberBox));
				}
				return true;
			}
			dependencyObject2 = VisualTreeHelper.GetParent(dependencyObject2);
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

	internal VfxAsset? Save()
	{
		if (_library == null)
		{
			return null;
		}
		byte[] thumbnailPng = Thumbnail();
		VfxAsset vfxAsset = _library.Save(_document.Asset, thumbnailPng);
		_document.MarkSaved(vfxAsset);
		Status?.Invoke(Loc.F("{0} saved in your effects library.", vfxAsset.Name));
		Refresh();
		return vfxAsset;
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
		if (_library == null)
		{
			return;
		}
		string query = LibrarySearch.Text.Trim();
		List<LibraryRow> list = (from a in _library.List()
			where query.Length == 0 || a.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
			select new LibraryRow(a.Id, a.Name, Loc.F("{0} emitters · {1:0.#} s{2}", a.Emitters.Count, a.Length, a.Loop ? Loc.T(" · loops") : ""))).ToList();
		LibraryList.Items.Clear();
		foreach (LibraryRow item in list)
		{
			LibraryList.Items.Add(LibraryItem(item));
		}
		LibraryEmpty.Visibility = ((list.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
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
		Image image = new Image
		{
			Width = 48.0,
			Height = 36.0,
			Stretch = Stretch.UniformToFill
		};
		string text = _library.ThumbnailPath(row.Id);
		if (File.Exists(text))
		{
			image.Source = new BitmapImage(new Uri(text))
			{
				CreateOptions = BitmapCreateOptions.IgnoreImageCache
			};
		}
		grid.Children.Add(new Border
		{
			Child = image,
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
			Style = VfxFields.Res("HintStyle")
		});
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		return grid;
	}

	private void OnLibrarySearch(object sender, TextChangedEventArgs e)
	{
		RefreshLibrary();
	}

	private async void OnImportPackage(object sender, RoutedEventArgs e)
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
			ImportPackage(text);
		}
	}

	internal IReadOnlyList<VfxAsset> ImportPackage(string path, string? prefix = null)
	{
		if (_library == null)
		{
			return Array.Empty<VfxAsset>();
		}
		try
		{
			IReadOnlyList<VfxAsset> readOnlyList = _library.ImportPackage(path, prefix);
			if (readOnlyList.Count > 0)
			{
				ConfirmLeave();
				Open(readOnlyList[0]);
			}
			Status?.Invoke(Loc.F("{0} effects imported into your library.", readOnlyList.Count));
			RefreshLibrary();
			return readOnlyList;
		}
		catch (Exception ex) when ((ex is IOException || ex is InvalidDataException || ex is JsonException || ex is UnauthorizedAccessException) ? true : false)
		{
			Status?.Invoke(Loc.F("The package could not be imported: {0}", ex.Message));
			return Array.Empty<VfxAsset>();
		}
	}

	internal string ImportTexture(string file, string? name = null)
	{
		if (_library == null)
		{
			throw new InvalidOperationException("The library is not available.");
		}
		return _library.SaveTexture(name ?? System.IO.Path.GetFileNameWithoutExtension(file), VfxTextureFiles.ToPng(file));
	}

	private void OnLibraryItem(object sender, ItemClickEventArgs e)
	{
		if (e.ClickedItem is FrameworkElement { Tag: LibraryRow tag })
		{
			VfxAsset vfxAsset = _library?.Get(tag.Id);
			if (vfxAsset != null && !(tag.Id == _document.Asset.Id))
			{
				ConfirmLeave();
				Open(vfxAsset);
				LeftTabs.SelectedItem = StackTab;
			}
		}
	}

	private void OnLibraryRightTapped(object sender, RightTappedRoutedEventArgs e)
	{
		if (_library == null || !(e.OriginalSource is DependencyObject dependencyObject))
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
		Item(Loc.T("Duplicate"), "\ue8c8", () =>
		{
			_library.Duplicate(row.Id);
		});
		Item(Loc.T("Delete"), "\ue74d", () =>
		{
			_library.Delete(row.Id);
			if (row.Id == _document.Asset.Id)
			{
				VfxAsset vfxAsset = _document.Asset.Clone();
				vfxAsset.Id = "";
				Open(vfxAsset);
			}
			Status?.Invoke(Loc.F("{0} deleted from your effects library.", row.Name));
		});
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
		Save();
	}

	private void OnUndo(object sender, RoutedEventArgs e)
	{
		_document.Undo();
	}

	private void OnRedo(object sender, RoutedEventArgs e)
	{
		_document.Redo();
	}

	private void OnNameCommitted(object sender, RoutedEventArgs e)
	{
		string name = NameBox.Text.Trim();
		if (name.Length > 0 && name != _document.Asset.Name)
		{
			_document.Edit((VfxAsset a) =>
			{
				a.Name = name;
			});
		}
		else
		{
			NameBox.Text = _document.Asset.Name;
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

	private async void OnOpenGame(object sender, RoutedEventArgs e)
	{
		if (_index == null || GameEffects == null)
		{
			return;
		}
		IReadOnlyList<string> paths = GameEffects();
		TextBox search = new TextBox
		{
			PlaceholderText = Loc.T("Search the game's effects (fire, smoke, spark, explosion, magic, blood...)")
		};
		ListView list = new ListView
		{
			Height = 380.0,
			SelectionMode = ListViewSelectionMode.Single
		};
		TextBlock count = new TextBlock
		{
			Style = VfxFields.Res("HintStyle")
		};
		search.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Fill();
		};
		StackPanel stackPanel = new StackPanel
		{
			Spacing = 8.0,
			Width = 620.0
		};
		stackPanel.Children.Add(VfxFields.Hint(Loc.T("A copy of what you choose opens here: its emitters, modules, timings, pictures and material settings. What the editor does not draw (screen effects, beams, heat haze, liquids) is kept as it is.")));
		stackPanel.Children.Add(search);
		stackPanel.Children.Add(list);
		stackPanel.Children.Add(count);
		Fill();
		ContentDialog dialog = new ContentDialog
		{
			XamlRoot = XamlRoot,
			Title = Loc.T("Start from a game effect"),
			Content = stackPanel,
			PrimaryButtonText = Loc.T("Open a copy"),
			CloseButtonText = Loc.T("Cancel"),
			DefaultButton = ContentDialogButton.Primary
		};
		bool picked = false;
		list.DoubleTapped += (object _, DoubleTappedRoutedEventArgs _) =>
		{
			if (list.SelectedItem is string)
			{
				picked = true;
				dialog.Hide();
			}
		};
		if (((await dialog.ShowAsync() == ContentDialogResult.Primary) | picked) && list.SelectedItem is string path)
		{
			OpenGame(path);
		}
		void Fill()
		{
			string[] words = search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			List<string> list2 = paths.Where((string p) => words.All((string w) => p.Contains(w, StringComparison.OrdinalIgnoreCase))).Take(400).ToList();
			list.Items.Clear();
			foreach (string item in list2)
			{
				list.Items.Add(item);
			}
			count.Text = Loc.F("{0} shown of {1:N0} effects and particle systems", list2.Count, paths.Count);
		}
	}

	internal bool OpenGame(string path)
	{
		if (_index == null)
		{
			return false;
		}
		string text = System.IO.Path.GetFileNameWithoutExtension(path).Replace('_', ' ');
		VfxAsset vfxAsset = null;
		if (path.EndsWith(".effect", StringComparison.OrdinalIgnoreCase))
		{
			FxEffect fxEffect = _index.ReadEffect(path);
			if (fxEffect != null)
			{
				vfxAsset = VfxCompiler.FromGame(fxEffect, (string p) => _index.ReadParticleSystem(p), text);
				goto IL_0076;
			}
		}
		FxSystem fxSystem = _index.ReadParticleSystem(path);
		if (fxSystem != null)
		{
			vfxAsset = VfxCompiler.FromGame(fxSystem, text, "game:" + path);
		}
		goto IL_0076;
		IL_0076:
		if (vfxAsset == null)
		{
			Status?.Invoke(Loc.F("{0} could not be read.", System.IO.Path.GetFileName(path)));
			return false;
		}
		NewEffect(vfxAsset);
		int num = Enumerable.Count(vfxAsset.Emitters, (VfxEmitter e) => !VfxCompiler.ToEmitter(e, 1u).Drawable);
		Status?.Invoke((num == 0) ? Loc.F("A copy of {0} is open. Save it to keep it.", text) : Loc.F("A copy of {0} is open; {1} of its emitters are not drawn by the editor (kept as they are).", text, num));
		return true;
	}

	private void OnViewToggle(object sender, RoutedEventArgs e)
	{
		VfxViewport viewport = _viewport;
		if (viewport != null)
		{
			viewport.ShowGrid = GridToggle.IsChecked == true;
			viewport.ShowShapes = ShapesToggle.IsChecked == true;
			viewport.ShowBounds = BoundsToggle.IsChecked == true;
		}
	}

	private void OnMotionChoice(object sender, SelectionChangedEventArgs e)
	{
		VfxViewport viewport = _viewport;
		if (viewport != null && MotionChoice.SelectedItem is ComboBoxItem { Tag: string tag } && Enum.TryParse<VfxViewport.MotionKind>(tag, out var result))
		{
			viewport.Motion = result;
			viewport.Restart();
		}
	}

	private void OnBackdropChoice(object sender, SelectionChangedEventArgs e)
	{
		VfxViewport viewport = _viewport;
		if (viewport != null && BackdropChoice.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			float[] array = (from x in tag.Split(',')
				select float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
			viewport.Background = new Vector3(array[0], array[1], array[2]);
		}
	}

	private void OnLeftTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
	{
		bool flag = sender.SelectedItem == LibraryTab;
		StackScroll.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		LibraryPane.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			RefreshLibrary();
		}
	}

	private void OnBottomTab(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
	{
		bool flag = sender.SelectedItem == CurveTab;
		Timeline.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		CurvePane.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (flag)
		{
			RefreshCurve(keepRange: true);
		}
	}

	private void OnRestart(object sender, RoutedEventArgs e)
	{
		_viewport?.Restart();
	}

	private void OnPlayPause(object sender, RoutedEventArgs e)
	{
		SetPlaying(!(_viewport?.Playing ?? true));
	}

	internal void SetPlaying(bool playing)
	{
		if (_viewport != null)
		{
			_viewport.Playing = playing;
			PlayIcon.Glyph = (playing ? "\ue769" : "\ue768");
		}
	}

	private void OnLoopToggle(object sender, RoutedEventArgs e)
	{
		VfxViewport viewport = _viewport;
		if (viewport != null)
		{
			viewport.LoopPlayback = LoopToggle.IsChecked == true;
		}
	}

	private void OnSpeedChoice(object sender, SelectionChangedEventArgs e)
	{
		VfxViewport viewport = _viewport;
		if (viewport != null && SpeedChoice.SelectedItem is ComboBoxItem { Tag: string tag })
		{
			viewport.Speed = float.Parse(tag, CultureInfo.InvariantCulture);
		}
	}

	private void OnSceneFrame()
	{
		VfxViewport viewport = _viewport;
		if (viewport != null)
		{
			Timeline.SetTime(viewport.Time);
			double num = (double)Environment.TickCount64 / 1000.0;
			if (!(num - _statsAt < 0.2))
			{
				_statsAt = num;
				TimeText.Text = Loc.F("{0:0.00} s / {1:0.0#} s", viewport.Time, _document.Asset.Length);
				var (num2, num3) = viewport.Emitters;
				StatsText.Text = Loc.F("{0:N0} particles · {1} of {2} emitters drawn · {3:0} fps", viewport.Particles, num2, num3, viewport.Fps) + (viewport.Failed ? ("\n" + Loc.F("The 3D scene stopped: {0}", viewport.Failure)) : "");
			}
		}
	}

	private void OnKeys(object sender, KeyRoutedEventArgs e)
	{
		object focusedElement = FocusManager.GetFocusedElement(XamlRoot);
		bool flag = ((focusedElement is TextBox || focusedElement is AutoSuggestBox) ? true : false);
		bool flag2 = flag || IsInside(focusedElement as DependencyObject, typeof(NumberBox)) || IsInside(focusedElement as DependencyObject, typeof(TextBox));
		bool flag3 = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
		if (flag3 && e.Key == VirtualKey.S)
		{
			Save();
			e.Handled = true;
		}
		else if (!flag2)
		{
			if (flag3 && e.Key == VirtualKey.Z)
			{
				_document.Undo();
				e.Handled = true;
			}
			else if (flag3 && e.Key == VirtualKey.Y)
			{
				_document.Redo();
				e.Handled = true;
			}
			else if (flag3 && e.Key == VirtualKey.D && _document.Selection.Emitter >= 0)
			{
				_document.DuplicateEmitter(_document.Selection.Emitter);
				e.Handled = true;
			}
			else if (e.Key == VirtualKey.Space)
			{
				SetPlaying(!(_viewport?.Playing ?? true));
				e.Handled = true;
			}
			else if (e.Key == VirtualKey.F)
			{
				_viewport?.FrameEffect();
				e.Handled = true;
			}
			else if (e.Key == VirtualKey.Delete)
			{
				DeleteSelected();
				e.Handled = true;
			}
			else if (e.Key == VirtualKey.Escape && _document.Selection != VfxSelection.Effect)
			{
				_document.Select(VfxSelection.Effect);
				e.Handled = true;
			}
		}
	}

	private void DeleteSelected()
	{
		VfxSelection s = _document.Selection;
		switch (s.Part)
		{
		case VfxPart.Module:
			_document.RemoveModule(s.Emitter, s.Index);
			break;
		case VfxPart.Emitter:
			_document.RemoveEmitter(s.Emitter);
			break;
		case VfxPart.Light:
			_document.Edit((VfxAsset a) =>
			{
				a.Lights.RemoveAt(s.Index);
			}, structure: true);
			break;
		case VfxPart.Sound:
			_document.Edit((VfxAsset a) =>
			{
				a.Sounds.RemoveAt(s.Index);
			}, structure: true);
			break;
		case VfxPart.Emission:
		case VfxPart.Renderer:
			break;
		}
	}

	internal void EditCurve(VfxSelection owner, string key, int channels, bool color, string title)
	{
		_curve = (owner, key, channels, color, title);
		BottomTabs.SelectedItem = CurveTab;
		RefreshCurve(keepRange: false);
	}

	private void RefreshCurve(bool keepRange)
	{
		CurveSide.Children.Clear();
		(VfxSelection, string, int, bool, string)? curve = _curve;
		object obj;
		if (curve.HasValue)
		{
			(VfxSelection, string, int, bool, string) valueOrDefault = curve.GetValueOrDefault();
			obj = CurveValue(valueOrDefault.Item1, valueOrDefault.Item2);
		}
		else
		{
			obj = null;
		}
		VfxValue value = (VfxValue)obj;
		if (value == null || value.Mode != FxValue.Mode.Curve)
		{
			Curves.Show(null, 1, color: false, "");
			CurveSide.Children.Add(VfxFields.Hint(Loc.T("No curve is open. Set a value of a module to Curve, then use its edit button.")));
			return;
		}
		(VfxSelection Owner, string Key, int Channels, bool Color, string Title) value2 = _curve.Value;
		int item = value2.Channels;
		bool item2 = value2.Color;
		string item3 = value2.Title;
		Curves.Show(value, item, item2, item3, keepRange);
		CurveSide.Children.Add(new TextBlock
		{
			Text = item3,
			FontWeight = VfxFields.SemiBold,
			TextWrapping = TextWrapping.Wrap
		});
		CurveSide.Children.Add(VfxFields.Hint(Loc.T("Across: the particle's life (0 to 100 %). Drag keys; double-click adds one; right-click removes one; Shift moves every channel together.")));
		Button button = new Button
		{
			Content = Loc.T("Fit the view"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			Curves.FitRange();
		};
		CurveSide.Children.Add(button);
		Button button2 = new Button
		{
			Content = Loc.T("Reset to a straight line"),
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			VfxValue vfxValue = value.Clone();
			VfxKey vfxKey = vfxValue.Keys[0].Clone();
			List<VfxKey> keys = vfxValue.Keys;
			VfxKey vfxKey2 = keys[keys.Count - 1].Clone();
			vfxKey.Time = 0f;
			vfxKey2.Time = 1f;
			int num = 2;
			List<VfxKey> list = new List<VfxKey>(num);
			CollectionsMarshal.SetCount(list, num);
			Span<VfxKey> span = CollectionsMarshal.AsSpan(list);
			span[0] = vfxKey;
			span[1] = vfxKey2;
			vfxValue.Keys = list;
			OnCurveChanged(vfxValue, "");
		};
		CurveSide.Children.Add(button2);
	}

	private void OnCurveChanged(VfxValue value, string merge)
	{
		(VfxSelection, string, int, bool, string)? curve = _curve;
		if (curve.HasValue)
		{
			(VfxSelection, string, int, bool, string) valueOrDefault = curve.GetValueOrDefault();
			SetValue(valueOrDefault.Item1, valueOrDefault.Item2, value, (merge.Length > 0) ? ("curve-" + valueOrDefault.Item2) : null);
		}
	}

	private VfxValue? CurveValue(VfxSelection owner, string key)
	{
		VfxAsset asset = _document.Asset;
		try
		{
			return owner.Part switch
			{
				VfxPart.Module => asset.Emitters[owner.Emitter].Modules[owner.Index].Value(key), 
				VfxPart.Emission => asset.Emitters[owner.Emitter].SpawnRate, 
				VfxPart.Light => (key == "radius") ? asset.Lights[owner.Index].Radius : asset.Lights[owner.Index].Intensity, 
				_ => null, 
			};
		}
		catch (ArgumentOutOfRangeException)
		{
			return null;
		}
	}

	private void SetValue(VfxSelection owner, string key, VfxValue value, string? merge)
	{
		_document.Edit((VfxAsset a) =>
		{
			switch (owner.Part)
			{
			case VfxPart.Module:
				a.Emitters[owner.Emitter].Modules[owner.Index].Values[key] = value.Clone();
				break;
			case VfxPart.Emission:
				a.Emitters[owner.Emitter].SpawnRate = value.Clone();
				break;
			case VfxPart.Light:
				if (key == "radius")
				{
					a.Lights[owner.Index].Radius = value.Clone();
				}
				else
				{
					a.Lights[owner.Index].Intensity = value.Clone();
				}
				break;
			case VfxPart.Renderer:
				break;
			}
		}, structure: false, merge);
	}

	[GeneratedCode("Microsoft.UI.Xaml.Markup.Compiler", " 3.0.0.2609")]
	[DebuggerNonUserCode]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("ms-appx:///Vfx/VfxWorkspace.xaml");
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
			Timeline = target.As<VfxTimeline>();
			break;
		case 4:
			CurvePane = target.As<Grid>();
			break;
		case 5:
			CurveSide = target.As<StackPanel>();
			break;
		case 6:
			Curves = target.As<VfxCurveEditor>();
			break;
		case 7:
			BottomTabs = target.As<SelectorBar>();
			BottomTabs.SelectionChanged += OnBottomTab;
			break;
		case 8:
			TimelineTab = target.As<SelectorBarItem>();
			break;
		case 9:
			CurveTab = target.As<SelectorBarItem>();
			break;
		case 10:
			target.As<Button>().Click += OnRestart;
			break;
		case 11:
			PlayButton = target.As<Button>();
			PlayButton.Click += OnPlayPause;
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
			StackColumn = target.As<ColumnDefinition>();
			break;
		case 17:
			DetailsColumn = target.As<ColumnDefinition>();
			break;
		case 18:
			DetailsPanel = target.As<StackPanel>();
			break;
		case 19:
			DetailsGlyph = target.As<FontIcon>();
			break;
		case 20:
			DetailsTitle = target.As<TextBlock>();
			break;
		case 21:
			DetailsSubtitle = target.As<TextBlock>();
			break;
		case 22:
			Scene = target.As<SwapChainPanel>();
			break;
		case 23:
			SceneNote = target.As<TextBlock>();
			break;
		case 24:
			StatsText = target.As<TextBlock>();
			break;
		case 25:
			LeftTabs = target.As<SelectorBar>();
			LeftTabs.SelectionChanged += OnLeftTab;
			break;
		case 26:
			StackScroll = target.As<ScrollViewer>();
			break;
		case 27:
			LibraryPane = target.As<Grid>();
			break;
		case 28:
			LibrarySearch = target.As<TextBox>();
			LibrarySearch.TextChanged += OnLibrarySearch;
			break;
		case 29:
			target.As<Button>().Click += OnImportPackage;
			break;
		case 30:
			LibraryList = target.As<ListView>();
			LibraryList.ItemClick += OnLibraryItem;
			LibraryList.RightTapped += OnLibraryRightTapped;
			break;
		case 31:
			LibraryEmpty = target.As<TextBlock>();
			break;
		case 32:
			StackPanel = target.As<StackPanel>();
			break;
		case 33:
			StackTab = target.As<SelectorBarItem>();
			break;
		case 34:
			LibraryTab = target.As<SelectorBarItem>();
			break;
		case 35:
			GridToggle = target.As<ToggleButton>();
			GridToggle.Click += OnViewToggle;
			break;
		case 36:
			ShapesToggle = target.As<ToggleButton>();
			ShapesToggle.Click += OnViewToggle;
			break;
		case 37:
			BoundsToggle = target.As<ToggleButton>();
			BoundsToggle.Click += OnViewToggle;
			break;
		case 38:
			MotionChoice = target.As<ComboBox>();
			MotionChoice.SelectionChanged += OnMotionChoice;
			break;
		case 39:
			BackdropChoice = target.As<ComboBox>();
			BackdropChoice.SelectionChanged += OnBackdropChoice;
			break;
		case 40:
			BackButton = target.As<Button>();
			BackButton.Click += OnBack;
			break;
		case 41:
			NameBox = target.As<TextBox>();
			NameBox.LostFocus += OnNameCommitted;
			NameBox.KeyDown += OnNameKey;
			break;
		case 42:
			DirtyDot = target.As<Ellipse>();
			break;
		case 43:
			target.As<Button>().Click += OnOpenGame;
			break;
		case 44:
			SaveButton = target.As<Button>();
			SaveButton.Click += OnSave;
			break;
		case 45:
			target.As<Button>().Click += OnPlaceInWorld;
			break;
		case 46:
			UndoButton = target.As<Button>();
			UndoButton.Click += OnUndo;
			break;
		case 47:
			RedoButton = target.As<Button>();
			RedoButton.Click += OnRedo;
			break;
		case 48:
			NewMenu = target.As<MenuFlyout>();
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
