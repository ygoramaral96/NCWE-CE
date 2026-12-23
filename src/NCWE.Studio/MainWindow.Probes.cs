// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NCWE.Core;
using NCWE.Studio.Session;

namespace NCWE.Studio;

public sealed partial class MainWindow
{
    private ElementProperties? _shownProbe;
    private string? _shownProbeId;

    private void ShowProbeEditor(StudioSession session, ScenePlacement? selected)
    {
        var p = selected?.ElementProperties;
        bool show = p?.Kind is ElementKind.ReflectionProbe or ElementKind.IndirectLight;
        ProbeSection.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) { _shownProbe = null; _shownProbeId = null; return; }
        ProbeEditor.IsHitTestVisible = selected!.CanEdit && !selected.Deleted && !session.Document.ReadOnly;
        if (p == _shownProbe && selected.Id == _shownProbeId) return;
        _shownProbe = p; _shownProbeId = selected.Id;
        ProbeEditor.Children.Clear();
        ProbeSection.Header = p!.Indirect is null ? Loc.T("ENV probe") : Loc.T("Indirect light");
        if (p.Indirect is { } indirect) { ShowIndirectEditor(selected.Id, indirect, selected.Transform.Scale); return; }
        var settings = p.Probe ?? new ReflectionProbeSettings();
        var id = selected.Id;
        void Apply(Func<ReflectionProbeSettings, ReflectionProbeSettings> change)
        {
            if (Session is not { Selected: { } item } s || item.Id != id || item.ElementProperties is not { } current) return;
            if (s.UpdateSelectedElement(current with { Probe = change(current.Probe ?? new()) }, Loc.T("Edit ENV probe")) && s.SelectedId == id)
                _shownProbe = s.SelectedElementProperties; // keep focus while typing; undo or external changes still refresh the controls
        }
        void Number(string label, double value, double min, double max, Func<ReflectionProbeSettings, float, ReflectionProbeSettings> set)
        {
            var box = new NumberBox { Header = Loc.T(label), Value = Math.Round(value, 4), Minimum = min, Maximum = max, SmallChange = max <= 1 ? .05 : 1 };
            box.ValueChanged += (_, args) => { if (double.IsFinite(args.NewValue)) Apply(p => set(p, (float)args.NewValue)); };
            ProbeEditor.Children.Add(box);
        }
        void Choice(string label, string[] choices, string value, Func<ReflectionProbeSettings, string, ReflectionProbeSettings> set)
        {
            var box = new ComboBox { Header = Loc.T(label), ItemsSource = choices.Select(ProbeModeLabel).ToArray(), SelectedIndex = Array.IndexOf(choices, value), HorizontalAlignment = HorizontalAlignment.Stretch };
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) Apply(p => set(p, choices[box.SelectedIndex])); };
            ProbeEditor.Children.Add(box);
        }
        ProbeEditor.Children.Add(new TextBlock { Text = Loc.T("Scale sets the box half extents in metres. The inner box blends into the outer box. Lighting is evaluated in game using the chosen baked probe."), TextWrapping = TextWrapping.Wrap });
        Choice("Ambient contribution", [.. ReflectionProbeSettings.AmbientModes], settings.AmbientMode, (p,v) => p with { AmbientMode = v });
        Choice("Neighbor blending", [.. ReflectionProbeSettings.NeighborModes], settings.NeighborMode, (p,v) => p with { NeighborMode = v });
        Number("Blend edge X", settings.EdgeScale.X, 0, 1, (p,v) => p with { EdgeScale = p.EdgeScale with { X = v } });
        Number("Blend edge Y", settings.EdgeScale.Y, 0, 1, (p,v) => p with { EdgeScale = p.EdgeScale with { Y = v } });
        Number("Blend edge Z", settings.EdgeScale.Z, 0, 1, (p,v) => p with { EdgeScale = p.EdgeScale with { Z = v } });
        Number("Emissive scale", settings.EmissiveScale, 0, 1000, (p,v) => p with { EmissiveScale = v });
        Number("Streaming distance (m)", settings.StreamingDistance, .1, 10000, (p,v) => p with { StreamingDistance = v });
        Number("Priority", settings.Priority, 0, 255, (p,v) => p with { Priority = (int)v });
        Number("Light channels (mask)", settings.LightChannels, 0, 4095, (p,v) => p with { LightChannels = (uint)v });
        Number("Volume channels (mask)", settings.VolumeChannels, 0, 4095, (p,v) => p with { VolumeChannels = (uint)v });
        var shadow = new CheckBox { Content = Loc.T("All in shadow"), IsChecked = settings.AllInShadow };
        shadow.Click += (_, _) => Apply(p => p with { AllInShadow = shadow.IsChecked == true });
        ProbeEditor.Children.Add(shadow);
        var sky = new CheckBox { Content = Loc.T("Hide sky colour"), IsChecked = settings.HideSkyColor };
        ToolTipService.SetToolTip(sky, Loc.T("The probe adds no sky colour: an interior stops taking the sky's tint."));
        sky.Click += (_, _) => Apply(p => p with { HideSkyColor = sky.IsChecked == true });
        ProbeEditor.Children.Add(sky);
        Number("Sky scale", settings.SkyScale, 0, 100, (p,v) => p with { SkyScale = v });
    }

    // A volume of indirect light, the game's (then a copy of the project's takes its place) or the project's: its shape
    // is moved, turned and sized with the tools.
    private void ShowIndirectEditor(string id, NCWE.Core.Lights.IndirectLightSettings light, Vector3 scale)
    {
        void Apply(Func<NCWE.Core.Lights.IndirectLightSettings, NCWE.Core.Lights.IndirectLightSettings> change)
        {
            if (Session is not { Selected: { } item } s || item.Id != id || item.ElementProperties is not { Indirect: { } now } current) return;
            if (s.UpdateSelectedElement(current with { Indirect = change(now) }, Loc.T("Edit indirect light")) && s.SelectedId == id) _shownProbe = s.SelectedElementProperties;
        }
        ProbeEditor.Children.Add(new TextBlock { Text = StudioSession.DescribeIndirect(light, scale), TextWrapping = TextWrapping.Wrap, FontSize = 12 });
        ProbeEditor.Children.Add(new TextBlock { Text = Loc.T("The game lights surfaces inside it with the bounced light it has stored for the place. It should end at walls, not in the middle of a room, and not cover another one. Studio does not show what it does."), TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = .75 });
        var priority = new NumberBox { Header = Loc.T("Priority"), Value = light.Priority, Minimum = 0, Maximum = 1000, SmallChange = 1 };
        priority.ValueChanged += (_, args) => { if (double.IsFinite(args.NewValue)) Apply(l => l with { Priority = (uint)args.NewValue }); };
        ProbeEditor.Children.Add(priority);
        var groups = NCWE.Core.Lights.IndirectLightSettings.Groups;
        var group = new ComboBox { Header = Loc.T("Group"), ItemsSource = groups.ToArray(), SelectedIndex = groups.IndexOf(light.Group), HorizontalAlignment = HorizontalAlignment.Stretch };
        group.SelectionChanged += (_, _) => { if (group.SelectedIndex >= 0) Apply(l => l with { Group = groups[group.SelectedIndex] }); };
        ProbeEditor.Children.Add(group);
        var inside = new CheckBox { Content = Loc.T("Interior"), IsChecked = light.Interior }; inside.Click += (_, _) => Apply(l => l with { Interior = inside.IsChecked == true }); ProbeEditor.Children.Add(inside);
        var runtime = new CheckBox { Content = Loc.T("Runtime"), IsChecked = light.Runtime }; runtime.Click += (_, _) => Apply(l => l with { Runtime = runtime.IsChecked == true }); ProbeEditor.Children.Add(runtime);
    }

    private static string ProbeModeLabel(string value) => value switch
    {
        "eNO_AMBIENT_CONTRIBUTION" => Loc.T("No ambient contribution"),
        "eALLOW_AMBIENT_CONTRIBUTION" => Loc.T("Contribute to ambient light"),
        "eOVERRIDE_GI_AMBIENT" => Loc.T("Override GI ambient"),
        "eCLOSEST" => Loc.T("Closest probe"),
        "eONLY_GLOBAL" => Loc.T("Global probe only"),
        "eONLY_SELF" => Loc.T("This probe only"),
        "eFILL_SURROUNDING" => Loc.T("Fill surrounding probes"),
        _ => value
    };
}
