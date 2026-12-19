// SPDX-License-Identifier: GPL-3.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NCWE.Core;
using NCWE.Studio.Session;

namespace NCWE.Studio;

// Inspector ▸ Shadows: whether a project mesh casts the sun's shadow and the lamps' shadows. Default leaves it
// to the mesh file; an invisible shadow box (box_game_invisible_shadows_on) needs Always to stop light leaking
// through a wall.
public sealed partial class MainWindow
{
    private ComboBox? _castShadowsBox, _castLocalShadowsBox;

    private void ShowMeshShadows(StudioSession s, ScenePlacement? selected)
    {
        var meshes = selected is null ? [] : s.SelectedIds.Select(s.Document.TryGetObject).OfType<ScenePlacement>().Where(o => o.Added is not null).ToArray();
        bool shown = meshes.Length > 0 && meshes.Length == s.SelectedIds.Count;
        MeshShadowsSection.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (!shown) return;
        if (_castShadowsBox is null)
        {
            MeshShadowsPanel.Children.Add(new TextBlock
            {
                Style = (Style)Application.Current.Resources["HintStyle"], TextWrapping = TextWrapping.Wrap,
                Text = Loc.T("Default leaves it to the mesh. An invisible shadow box needs Always on both to stop light leaking through a wall.")
            });
            _castShadowsBox = ShadowBox(Loc.T("Sun shadow"));
            _castLocalShadowsBox = ShadowBox(Loc.T("Lamp shadows"));
        }
        var first = meshes[0].Added!.Shadows ?? new MeshShadows();
        bool wasUpdating = _updatingInspector;
        _updatingInspector = true;
        _castShadowsBox.SelectedIndex = MeshShadows.Modes.IndexOf(first.Cast);
        _castLocalShadowsBox!.SelectedIndex = MeshShadows.Modes.IndexOf(first.Local);
        _updatingInspector = wasUpdating;
    }

    private ComboBox ShadowBox(string header)
    {
        var box = new ComboBox { Header = header, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (string mode in MeshShadows.Modes) box.Items.Add(Loc.T(mode));
        box.SelectionChanged += OnMeshShadows;
        MeshShadowsPanel.Children.Add(box);
        return box;
    }

    private void OnMeshShadows(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingInspector || Session is not { } s || s.SelectedIds.Count == 0 || _castShadowsBox is null || _castLocalShadowsBox is null) return;
        if (_castShadowsBox.SelectedIndex < 0 || _castLocalShadowsBox.SelectedIndex < 0) return;
        var shadows = new MeshShadows(MeshShadows.Modes[_castShadowsBox.SelectedIndex], MeshShadows.Modes[_castLocalShadowsBox.SelectedIndex]);
        var ids = s.SelectedIds.ToArray();
        s.ApplyDocument(() => s.Document.SetMeshShadows(ids, shadows));
    }
}
