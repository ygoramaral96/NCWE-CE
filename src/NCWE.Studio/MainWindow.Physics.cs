// SPDX-License-Identifier: GPL-3.0-only
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using NCWE.Core;
using NCWE.Formats;
using NCWE.Studio.Session;

namespace NCWE.Studio;

// Inspector ▸ Destructible prop: writes a mesh as the game's destructible node (it rolls, tips over or breaks when punched,
// bumped or shot). Every value starts as the game's own for the mesh (or for the mesh named in "Behave like"); a value
// changed here overrides it, and its ↺ button gives the game's back. A copy of a game destructible keeps its node's values.
public sealed partial class MainWindow
{
    private enum PhysicsKind { Bool, Number, Text, Mask, Choice }
    private sealed record PhysicsField(string Label, string Tip, PhysicsKind Kind, Func<PropPhysics, object?> Get, Func<PropPhysics, object?, PropPhysics> Set, Func<DestructibleTemplate, object> Game);

    private static readonly PhysicsField[] PhysicsFields =
    [
        new("Body", "SimulationType. Kinematic: still until hit, then moves (TurnDynamicOnImpulse). Dynamic: always moves. Static: never moves.", PhysicsKind.Choice,
            p => p.SimulationType, (p, v) => p with { SimulationType = (string?)v }, t => t.SimulationType),
        new("Starts moving when hit", "TurnDynamicOnImpulse", PhysicsKind.Bool, p => p.TurnDynamicOnImpulse, (p, v) => p with { TurnDynamicOnImpulse = (bool?)v }, t => t.TurnDynamicOnImpulse),
        new("Breaks into pieces", "IsDestructible", PhysicsKind.Bool, p => p.IsDestructible, (p, v) => p with { IsDestructible = (bool?)v }, t => t.IsDestructible),
        new("Sleeps until touched", "StartInactive", PhysicsKind.Bool, p => p.StartInactive, (p, v) => p with { StartInactive = (bool?)v }, t => t.StartInactive),
        new("Pieces in one aggregate", "UseAggregate", PhysicsKind.Bool, p => p.UseAggregate, (p, v) => p with { UseAggregate = (bool?)v }, t => t.UseAggregate),
        new("Pieces collide with each other", "EnableSelfCollisionInAggregate", PhysicsKind.Bool, p => p.EnableSelfCollisionInAggregate, (p, v) => p with { EnableSelfCollisionInAggregate = (bool?)v }, t => t.EnableSelfCollisionInAggregate),
        new("Workspot", "IsWorkspot: NPCs and the player can use it (sit on a chair)", PhysicsKind.Bool, p => p.IsWorkspot, (p, v) => p with { IsWorkspot = (bool?)v }, t => t.IsWorkspot),
        new("Accumulates damage", "AccumulateDamage", PhysicsKind.Bool, p => p.AccumulateDamage, (p, v) => p with { AccumulateDamage = (bool?)v }, t => t.AccumulateDamage),
        new("Damage threshold", "DamageThreshold: the smallest hit that counts", PhysicsKind.Number, p => p.DamageThreshold, (p, v) => p with { DamageThreshold = (float?)v }, t => t.DamageThreshold),
        new("Damage endurance", "DamageEndurance: damage it takes before breaking", PhysicsKind.Number, p => p.DamageEndurance, (p, v) => p with { DamageEndurance = (float?)v }, t => t.DamageEndurance),
        new("Impulse to damage", "ImpulseToDamage: how much a push counts as damage", PhysicsKind.Number, p => p.ImpulseToDamage, (p, v) => p with { ImpulseToDamage = (float?)v }, t => t.ImpulseToDamage),
        new("Collision preset", "Preset (e.g. World Dynamic, Debris)", PhysicsKind.Text, p => p.Preset, (p, v) => p with { Preset = (string?)v }, t => t.Preset),
        new("Break effect", "FracturingEffect: a game .effect played when it breaks (empty: none)", PhysicsKind.Text, p => p.FracturingEffect, (p, v) => p with { FracturingEffect = (string?)v }, t => t.FracturingEffect),
        new("Systems notified", "SystemsToNotifyFlags", PhysicsKind.Mask, p => p.SystemsToNotifyFlags, (p, v) => p with { SystemsToNotifyFlags = v is ulong n ? (ushort)Math.Min(n, ushort.MaxValue) : null }, t => (ulong)t.SystemsToNotifyFlags),
        new("Simulation mask 1", "FilterData ▸ SimulationFilter.Mask1", PhysicsKind.Mask, p => p.SimMask1, (p, v) => p with { SimMask1 = (ulong?)v }, t => t.SimMask1),
        new("Simulation mask 2", "FilterData ▸ SimulationFilter.Mask2", PhysicsKind.Mask, p => p.SimMask2, (p, v) => p with { SimMask2 = (ulong?)v }, t => t.SimMask2),
        new("Query mask 1", "FilterData ▸ QueryFilter.Mask1", PhysicsKind.Mask, p => p.QueryMask1, (p, v) => p with { QueryMask1 = (ulong?)v }, t => t.QueryMask1),
        new("Query mask 2", "FilterData ▸ QueryFilter.Mask2", PhysicsKind.Mask, p => p.QueryMask2, (p, v) => p with { QueryMask2 = (ulong?)v }, t => t.QueryMask2),
    ];

    private CheckBox? _physicsToggle;
    private TextBlock? _physicsHint;
    private StackPanel? _physicsDetails;
    private TextBox? _physicsLike;
    private readonly List<(PhysicsField Field, Control Editor, Button Reset)> _physicsRows = [];

    private void ShowPhysics(StudioSession s, ScenePlacement? selected)
    {
        var items = selected is null ? [] : s.SelectedIds.Select(s.Document.TryGetObject).OfType<ScenePlacement>().ToArray();
        bool shown = items.Length > 0 && items.Length == s.SelectedIds.Count && items.All(o => o.Mesh is not null && o.ElementProperties is null && !o.IsCollision && !o.Deleted);
        PhysicsSection.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (!shown) return;
        if (_physicsToggle is null) BuildPhysicsPanel();
        var refusal = items.Select(o => s.Document.PhysicsRefusal(o.Id)).FirstOrDefault(r => r is not null);
        var first = items[0];
        var physics = first.Physics;
        bool allOn = items.All(o => o.Physics is not null), allOff = items.All(o => o.Physics is null);
        _physicsToggle!.IsChecked = allOn ? true : allOff ? false : null;
        _physicsToggle.IsEnabled = refusal is null;
        string mesh = first.Mesh!.Path;
        var game = DestructibleTemplates.For(physics?.Like ?? mesh);
        var effective = physics is null ? game : game is not null ? DestructibleNodes.Overlay(game, physics) : physics.Complete ? DestructibleNodes.Overlay(new DestructibleTemplate(), physics) : null;
        _physicsHint!.Text = refusal is not null ? refusal
            : physics is null ? (game is not null
                ? Loc.T("Off: a static mesh. On: written as the game's destructible node, with the game's values for this mesh.")
                : Loc.T("Off: a static mesh. The game has no destructible node for this mesh: switch it on and name a similar mesh in \"Behave like\"."))
            : effective is null ? Loc.T("The game has no destructible node for this mesh: name a similar mesh in \"Behave like\", or the export fails.")
            : physics.LikeGame ? Loc.T("Every value is the game's for this mesh.")
            : game is null ? Loc.T("The values of the game node it was copied from (the game has no table entry for this mesh).")
            : Loc.F("{0} value(s) differ from the game's for this mesh (↺ gives the game's back).", PhysicsFields.Count(f => f.Get(physics) is { } v && !Equals(Normalize(v), Normalize(f.Game(game)))));
        _physicsDetails!.Visibility = physics is not null && refusal is null ? Visibility.Visible : Visibility.Collapsed;
        if (physics is null) return;
        _physicsLike!.Text = physics.Like ?? "";
        foreach (var (field, editor, reset) in _physicsRows)
        {
            object? own = field.Get(physics);
            object? value = own ?? (effective is null ? null : field.Game(effective));
            reset.Visibility = own is not null && (game is null || !Equals(Normalize(own), Normalize(field.Game(game)))) ? Visibility.Visible : Visibility.Collapsed;
            switch (editor)
            {
                case CheckBox box: box.IsChecked = value as bool?; break;
                case NumberBox number: number.Value = value is float f ? f : double.NaN; break;
                case ComboBox combo: combo.SelectedItem = value as string; break;
                case TextBox text: text.Text = value switch { null => "", ulong n => n.ToString(), ushort n => n.ToString(), _ => value.ToString() ?? "" }; break;
            }
        }
    }

    private static object Normalize(object v) => v switch { ushort n => (ulong)n, float f => Math.Round(f, 4), _ => v };

    private void BuildPhysicsPanel()
    {
        _physicsToggle = new CheckBox { Content = Loc.T("Destructible prop (reacts to punches, bumps and bullets)"), IsThreeState = false, MinWidth = 0 };
        ToolTipService.SetToolTip(_physicsToggle, Loc.T("Writes the mesh as the game's destructible node. Leave props fixed to furniture or walls (monitor arms, drawers, cabinet doors) static."));
        _physicsToggle.Click += (_, _) =>
        {
            if (_updatingInspector || Session is not { } s) return;
            bool on = _physicsToggle.IsChecked == true;
            s.SetPhysics(s.SelectedIds.ToArray(), p => on ? p ?? new PropPhysics() : null, on ? "Make destructible" : "Make static");
        };
        _physicsHint = new TextBlock { Style = (Style)Application.Current.Resources["HintStyle"], TextWrapping = TextWrapping.Wrap };
        _physicsDetails = new StackPanel { Spacing = 6 };
        _physicsLike = new TextBox { Header = Loc.T("Behave like (game .mesh, empty: this mesh)"), PlaceholderText = @"base\...\chair.mesh" };
        CommitOnEnter(_physicsLike, text => ChangePhysics(p => p with { Like = string.IsNullOrWhiteSpace(text) ? null : text.Trim() }, "Destructible: behave like"));
        _physicsDetails.Children.Add(_physicsLike);
        var resetAll = new Button { Content = Loc.T("Use the game's values for this mesh"), HorizontalAlignment = HorizontalAlignment.Stretch };
        resetAll.Click += (_, _) => ChangePhysics(p => new PropPhysics { Like = p.Like }, "Destructible: game values");
        _physicsDetails.Children.Add(resetAll);
        foreach (var field in PhysicsFields)
        {
            Control editor;
            switch (field.Kind)
            {
                case PhysicsKind.Bool:
                    var box = new CheckBox { Content = Loc.T(field.Label), MinWidth = 0 };
                    box.Click += (_, _) => SetPhysicsField(field, box.IsChecked == true);
                    editor = box; break;
                case PhysicsKind.Number:
                    var number = new NumberBox { Header = Loc.T(field.Label), Minimum = 0, Maximum = 1e9, SmallChange = 1, LargeChange = 10, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, HorizontalAlignment = HorizontalAlignment.Stretch };
                    number.ValueChanged += (sender, _) => { if (double.IsFinite(sender.Value)) SetPhysicsField(field, (float)sender.Value); };
                    editor = number; break;
                case PhysicsKind.Choice:
                    var combo = new ComboBox { Header = Loc.T(field.Label), ItemsSource = PropPhysics.SimulationTypes, HorizontalAlignment = HorizontalAlignment.Stretch };
                    combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string chosen) SetPhysicsField(field, chosen); };
                    editor = combo; break;
                default:
                    var text = new TextBox { Header = Loc.T(field.Label) };
                    if (field.Kind == PhysicsKind.Mask) CommitOnEnter(text, t => { if (ulong.TryParse(t.Trim(), out var n)) SetPhysicsField(field, n); else _inspected = null; });
                    else CommitOnEnter(text, t => SetPhysicsField(field, t.Trim()));
                    editor = text; break;
            }
            ToolTipService.SetToolTip(editor, field.Tip);
            var reset = new Button { Content = "↺", Padding = new Thickness(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(4, 0, 0, 0) };
            ToolTipService.SetToolTip(reset, Loc.T("Use the game's value"));
            reset.Click += (_, _) => ChangePhysics(p => field.Set(p, null), "Destructible: game value");
            var row = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }, new ColumnDefinition { Width = GridLength.Auto } } };
            row.Children.Add(editor); row.Children.Add(reset); Grid.SetColumn(reset, 1);
            _physicsDetails.Children.Add(row);
            _physicsRows.Add((field, editor, reset));
        }
        PhysicsPanel.Children.Add(_physicsToggle);
        PhysicsPanel.Children.Add(_physicsHint);
        PhysicsPanel.Children.Add(_physicsDetails);
    }

    private static void CommitOnEnter(TextBox box, Action<string> commit)
    {
        string? shown = null;
        box.GotFocus += (_, _) => shown = box.Text;
        void Commit() { if (shown is not null && box.Text != shown) { shown = box.Text; commit(box.Text); } }
        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) { Commit(); e.Handled = true; } };
    }

    private void SetPhysicsField(PhysicsField field, object value) => ChangePhysics(p => field.Set(p, value), "Destructible: " + field.Label);

    private void ChangePhysics(Func<PropPhysics, PropPhysics> change, string undoName)
    {
        if (_updatingInspector || Session is not { } s || s.SelectedIds.Count == 0) return;
        s.SetPhysics(s.SelectedIds.ToArray(), p => p is null ? null : change(p), undoName);
    }
}
