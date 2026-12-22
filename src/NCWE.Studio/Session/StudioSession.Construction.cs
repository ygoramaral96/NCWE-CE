// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;
using NCWE.Render;

namespace NCWE.Studio.Session;

// The construction view: one storey at a time, open from above, without the walls in front of what
// is looked at (ConstructionCut). It follows the camera; the project and the export never see it.
internal sealed partial class StudioSession
{
    // How far around the place looked at the world is cut (metres), and how far that place may be.
    private const float CutRadius = 45, CutReach = 70;

    private ConstructionCut? _cut;
    private (float Level, float Top)? _storey;
    private float _cutLift;
    private Guid _cutProject;
    // Walls stand under the storey shown.
    private bool _storeyUnder;
    private ConstructionCut.Wall[] _cutWalls = [];
    private (PlacementGrid Grid, Vector3 Around)? _cutWallsOf;
    private (Vector3 Eye, Vector3 Forward, long Selection, bool Fronts, float Top)? _cutKey;

    public bool Constructing => _storey is not null;
    public (float Level, float Top)? Storey => _storey is { } s ? (s.Level, s.Top + _cutLift) : null;
    public IReadOnlyList<ConstructionCut.Wall> CutWalls => _cut?.Hidden ?? [];
    // An icon or a light over the storey is out of sight too.
    private bool CutAway(Vector3 game) => _cut is { } cut && Coordinates.GameToView(game) is var at && at.Y > cut.Top && new Vector2(at.X - cut.Focus.X, at.Z - cut.Focus.Z).Length() < cut.Radius;

    public void ToggleConstruction() { if (Constructing) ExitConstruction(); else EnterConstruction(); }

    // height (game Z): the storey there; without it, the one the view is centred on.
    public void EnterConstruction(float? height = null)
    {
        float at = height ?? (Selected is { } selected ? selected.Transform.Position.Z + .5f : SurfaceAhead());
        _cutWallsOf = null; RefreshCutWalls(Coordinates.GameToView(Coordinates.ViewToGame(Camera.Eye + Camera.Forward * 10) with { Z = at }));
        var storeys = ConstructionCut.Storeys(_cutWalls);
        // The highest storey under that height; bare ground is a storey of its own.
        var under = storeys.Where(s => s <= at + .6f).ToArray();
        SetStorey(under.Length > 0 && at - under[^1] < 8.5f ? under[^1] : at);
    }

    public void ExitConstruction()
    {
        if (_storey is null) return;
        _storey = null; _cut = null; _cutKey = null; _cutWallsOf = null; _cutWalls = []; _cutLift = 0; _renderer.Cut = null;
        ElementVersion++; Status = Loc.T("Construction view ended.");
    }

    // PageUp, PageDown: the next storey walls stand on; over the last one, the floor its walls would carry.
    public void StepStorey(int by)
    {
        if (_storey is not { } now) return;
        RefreshCutWalls(_cut?.Focus ?? Camera.Eye);
        var storeys = ConstructionCut.Storeys(_cutWalls);
        if (by > 0) SetStorey(storeys.Where(s => s > now.Level + 1.5f && s <= now.Top + 1).Append(now.Top).Min());
        else
        {
            var under = storeys.Where(s => s < now.Level - 1.5f).ToArray();
            if (under.Length > 0) SetStorey(under[^1]); else Status = Loc.T("There is no storey under this one here.");
        }
    }

    // Shift + PageUp, PageDown: the height of the cut, for a ceiling lower or higher than the walls say.
    public void LiftCut(float by)
    {
        if (_storey is not { } now) return;
        _cutLift = Math.Clamp(_cutLift + by, now.Level + .5f - now.Top, 12); _cutKey = null; DescribeStorey();
    }

    public void ToggleFrontWalls() { Settings.CutFrontWalls = !Settings.CutFrontWalls; Settings.Save(); _cutKey = null; if (Constructing) DescribeStorey(); }

    private void SetStorey(float level)
    {
        _cutLift = 0; _cutProject = Document.Project.Id; _storeyUnder = _cutWalls.Any(w => w.Low < level - 1.5f && w.High > level - 1); _storey = (level, ConstructionCut.TopOf(level, ConstructionCut.Storeys(_cutWalls), _cutWalls)); _cutKey = null;
        ElementVersion++; DescribeStorey();
    }

    private void DescribeStorey()
    {
        if (Storey is not { } s) return;
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        Status = Loc.F("Construction view · {0} · Page Up, Page Down: storey · Shift: height of the cut · {1}: {2}", StoreyText, "Alt+" + Settings.KeyFor("Construction"), Settings.CutFrontWalls ? Loc.T("show the walls in front") : Loc.T("hide the walls in front"));
    }

    public string StoreyText => Storey is { } s ? Loc.F("floor at {0} m, cut at {1} m", s.Level.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture), s.Top.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)) : "";

    // The height of what is in the middle of the view.
    private float SurfaceAhead()
    {
        var forward = Vector3.Normalize(Camera.Forward);
        // The middle one of a few rays side by side: one alone can slip through the seam of two parts.
        var side = MathF.Abs(forward.Y) < .99f ? Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)) : Vector3.UnitX; var up = Vector3.Cross(side, forward);
        var heights = new[] { (0f, 0f), (.02f, .007f), (-.02f, -.007f), (.007f, -.02f), (-.007f, .02f) }.Select(o =>
        {
            var ray = new Ray3(Camera.Eye, Vector3.Normalize(forward + side * o.Item1 + up * o.Item2));
            return Coordinates.ViewToGame(ray.Origin + ray.Direction * (Grid.Raycast(ray, 200, frontOnly: PickFronts) ?? 10)).Z;
        }).Order().ToArray();
        return heights[2];
    }

    // A storey without a floor yet: the cursor stands at its height, not on what is seen a storey below.
    // On the lowest one, ground that falls away beside the house is still ground.
    private Vector3 OnStorey(Vector3 point, Vector2 pixel, Vector2 viewport)
        => Storey is { } s && point.Z < s.Level - (_storeyUnder ? .5f : 2) && OnLevel(pixel, viewport, s.Level) is { } at ? at : point;

    // The walls around a place, read again when it is left or the world drawn changes.
    private void RefreshCutWalls(Vector3 around)
    {
        var grid = Grid;
        if (_cutWallsOf is { } of && ReferenceEquals(of.Grid, grid) && Vector3.Distance(of.Around, around) < 8) return;
        _cutWallsOf = (grid, around); _cutWalls = [.. grid.Walls(around, CutRadius + 10).Where(w => !IsStandIn(w.Id) && !w.Id.StartsWith(BuildGhostId, StringComparison.Ordinal))]; _cutKey = null;
    }

    // Once a frame, before it is drawn.
    private void UpdateConstruction()
    {
        if (Storey is not { } storey) return;
        // Another project: its storeys are elsewhere.
        if (_cutProject != Document.Project.Id) { ExitConstruction(); return; }
        var eye = Camera.Eye; var forward = Vector3.Normalize(Camera.Forward);
        // The place looked at, on the storey's floor; ahead at that height when the view is level.
        float drop = eye.Y - storey.Level, flat = new Vector2(forward.X, forward.Z).Length();
        float reach = forward.Y < -.02f && drop > 0 ? drop / -forward.Y * flat : CutReach;
        var focus = eye + (flat < 1e-4f ? Vector3.Zero : new Vector3(forward.X, 0, forward.Z) / flat * MathF.Min(reach, CutReach)); focus.Y = storey.Level;
        RefreshCutWalls(focus);
        var key = (eye, forward, SelectionVersion, Settings.CutFrontWalls, storey.Top);
        if (_cutKey == key) return;
        _cutKey = key;
        // What is selected stays in sight.
        var front = Settings.CutFrontWalls ? ConstructionCut.InFront(_cutWalls, eye, focus, storey.Level, CutRadius).Where(w => !_selectionSet.Contains(w.Id)).ToArray() : [];
        _renderer.Cut = _cut = new(focus, CutRadius, storey.Level, storey.Top, front);
    }

    // Where the hidden walls stand: their outline on the floor.
    private void ConstructionOverlay()
    {
        if (_cut is not { } cut) return;
        foreach (var wall in cut.Hidden)
        {
            var a = wall.Along * wall.HalfLength; var n = wall.Normal * wall.HalfThickness; var c = wall.Center with { Y = MathF.Max(wall.Low, cut.Level) + .03f };
            Vector3[] corners = [c - a - n, c + a - n, c + a + n, c - a + n];
            for (int i = 0; i < 4; i++) _renderer.OverlayLines.Add(new(corners[i], corners[(i + 1) % 4], new Vector4(1, .72f, .35f, .55f)));
        }
    }
}
