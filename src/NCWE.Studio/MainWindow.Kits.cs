// SPDX-License-Identifier: GPL-3.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Studio.Session;
using WolvenKit.Common.FNV1A;

namespace NCWE.Studio;

// The Add tab's catalog of what rooms are made of: one card for each look of wall, floor and ceiling the
// game has, whatever the sizes (BuildCatalog). A wall goes on the cursor to draw with; a floor or a
// ceiling is what the rooms drawn from then on get.
public sealed partial class MainWindow
{
    private readonly Dictionary<string, LibraryItem> _kitCards = new(StringComparer.Ordinal);
    private BuildCatalog.Kind KitKind => KitFilter.SelectedIndex switch { 3 => BuildCatalog.Kind.Floor, 4 => BuildCatalog.Kind.Ceiling, _ => BuildCatalog.Kind.Wall };

    private static ArchiveResource? InGame(StudioSession s, string path) => s.Index?.Find(FNV1A64HashAlgorithm.HashString(path));

    private void ShowKitCatalog(string kind)
    {
        // On the tab of the wall in use; else indoor walls.
        int tab = kind switch { "Floors" => 3, "Ceilings" => 4, _ => BuildCatalog.Of(_settings.DrawKit) is { Style: var used } ? used.Windows ? 2 : used.Outside ? 1 : 0 : 0 };
        if (_addCategory == "Kits") AddSearch.Text = "";
        KitFilter.SelectedIndex = tab;
        ShowAddCategory("Kits");
    }

    private void OnKitFilter(object sender, SelectionChangedEventArgs e) { if (AddGrid is not null && _addCategory == "Kits") RefreshAddContent(); }

    private void ShowKits(StudioSession s)
    {
        var kind = KitKind; int tab = KitFilter.SelectedIndex;
        var terms = AddSearch.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cards = new List<LibraryItem>(); int all = 0;
        foreach (var style in BuildCatalog.Styles)
        {
            if (style.Kind != kind || kind == BuildCatalog.Kind.Wall && tab != (style.Windows ? 2 : style.Outside ? 1 : 0) || KitCard(s, style) is not { } card) continue;
            all++;
            if (terms.All(t => style.Name.Contains(t, StringComparison.OrdinalIgnoreCase) || style.Key.Contains(t, StringComparison.OrdinalIgnoreCase))) cards.Add(card);
        }
        string used = kind switch { BuildCatalog.Kind.Floor => _settings.DrawFloor, BuildCatalog.Kind.Ceiling => _settings.DrawCeiling, _ => _settings.DrawKit };
        _addChosen = BuildCatalog.Of(used) is { Style: var now } && _kitCards.TryGetValue(now.Key, out var chosen) && cards.Contains(chosen) ? chosen : null;
        AddGrid.Show(cards, Loc.T("No look has this name."), _addChosen);
        AddCount.Text = kind == BuildCatalog.Kind.Wall ? Loc.F("{0} of {1} looks · choose one, then drag on the floor · those with most sizes first", cards.Count, all)
            : Loc.F("{0} of {1} looks · the rooms you draw get the one you choose", cards.Count, all);
        UpdateKitChoice();
    }

    private LibraryItem? KitCard(StudioSession s, BuildCatalog.Style style)
    {
        if (_kitCards.TryGetValue(style.Key, out var card)) return card;
        // Not in this game's archives: the expansion is not installed.
        if (InGame(s, style.Shown.Path) is not { } resource) return null;
        return _kitCards[style.Key] = new LibraryItem(resource, false, "Architecture") { Name = style.Name, BadgeVisibility = Visibility.Collapsed };
    }

    private void ChooseKit(LibraryItem? item)
    {
        if (item is null || Session is not { } s || BuildCatalog.Of(item.Resource.Path) is not { Style: var style }) return;
        _addChosen = item;
        if (style.Kind == BuildCatalog.Kind.Wall)
        {
            s.SetPullArmed(false);
            PlaceFromLibrary(item.Resource, false, "default", false);
            s.Status = Loc.T("Drag on the floor to draw. The bar says what: a room, a wall, or walls around a floor. The cards change the look of the wall.");
        }
        else
        {
            // Choosing a floor means wanting one.
            bool floor = style.Kind == BuildCatalog.Kind.Floor;
            s.SetDraw(surfaces: Math.Max(_settings.DrawSurfaces, floor ? 1 : 2), floor: floor ? item.Resource.Path : null, ceiling: floor ? null : item.Resource.Path);
            if (!s.DrawsWalls) ArmLastWall(s);
            s.Status = Loc.F("The rooms you draw get this: {0}.", style.Name);
        }
        UpdateKitChoice();
    }

    // The wall drawn with last, on the cursor; the first time a common one.
    private void ArmLastWall(StudioSession s)
    {
        if ((InGame(s, _settings.DrawKit) ?? InGame(s, new StudioSettings().DrawKit)) is { } wall) PlaceFromLibrary(wall, false, "default", false);
    }

    private void UpdateKitChoice()
    {
        if (_addCategory != "Kits") return;
        var kind = KitKind; bool wall = kind == BuildCatalog.Kind.Wall;
        AddPlaceButtons.Visibility = RoadActions.Visibility = AddAppearanceBox.Visibility = CustomActions.Visibility = Visibility.Collapsed;
        KitMatchButton.Visibility = !wall && (kind == BuildCatalog.Kind.Floor ? _settings.DrawFloor : _settings.DrawCeiling).Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_addChosen is not { } item || BuildCatalog.Of(item.Resource.Path) is not { Style: var style }) { AddSelectionBar.Visibility = Visibility.Collapsed; return; }
        AddSelectionBar.Visibility = Visibility.Visible;
        static string Sizes(IEnumerable<float> sizes) => string.Join(" · ", sizes.Select(v => v.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture)));
        AddSelectionName.Text = style.Name;
        AddSelectionDetail.Text = wall ? Loc.F("Pieces of {0} m, {1} m high. Drag on the floor to draw with them.", Sizes(style.Lengths), Sizes(style.Heights))
            : Loc.F("Tiles of {0} m. The rooms you draw get them.", string.Join(" · ", style.Pieces.OrderBy(p => p.Length * p.Width).Select(p => $"{p.Length:0}×{p.Width:0}").Distinct()));
    }

    private void OnKitMatch(object sender, RoutedEventArgs e)
    {
        if (Session is not { } s) return;
        if (KitKind == BuildCatalog.Kind.Floor) s.SetDraw(floor: ""); else s.SetDraw(ceiling: "");
        RefreshAddContent();
    }
}
