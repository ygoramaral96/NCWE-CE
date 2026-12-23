// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;

namespace NCWE.Studio.Session;

// Hide, isolate and lock: editor view states. Hidden and locked flags live in the outliner
// (objects and folders; saved with the project, undoable, never exported). Isolation shows only
// chosen objects until it is left; it is not saved.
internal sealed partial class StudioSession
{
    private (ProjectOutliner Source, IReadOnlySet<string> Hidden, IReadOnlySet<string> Locked)? _flags;
    private (ProjectOutliner Source, string[] Ids)? _sunCaps;
    private bool _showSunCaps;
    private HashSet<string>? _isolated;

    // Objects hidden by their own flag or a hidden folder.
    public IReadOnlySet<string> HiddenIds => Flags().Hidden;
    // Objects locked by their own flag or a locked folder: clicks go through them and edits skip them.
    public IReadOnlySet<string> LockedIds => Flags().Locked;
    public IReadOnlySet<string>? Isolated => _isolated;
    public long VisibilityVersion { get; private set; }

    // They follow the outliner alone (it is replaced whole when it changes): not every sector that comes or goes.
    private (ProjectOutliner Source, IReadOnlySet<string> Hidden, IReadOnlySet<string> Locked) Flags()
    {
        var outliner = Outliner;
        if (_flags is { } cached && ReferenceEquals(cached.Source, outliner)) return cached;
        var hidden = outliner.Flagged(locked: false);
        if (_showSunCaps && SunCaps.Count > 0) hidden = hidden.Except(SunCaps).ToHashSet(StringComparer.Ordinal);
        var flags = (outliner, hidden, outliner.Flagged(locked: true));
        _flags = flags;
        return flags;
    }

    // The meshes marked to keep the sun out of a room (OutlinerEntry.SunCap): hidden, until they alone are asked for.
    public IReadOnlyList<string> SunCaps
    {
        get
        {
            var outliner = Outliner;
            if (_sunCaps is not { } cached || !ReferenceEquals(cached.Source, outliner))
                _sunCaps = cached = (outliner, [.. outliner.Entries.Where(e => e.Value.SunCap).Select(e => e.Key)]);
            return cached.Ids;
        }
    }

    // Shows them with everything else as it is: what was hidden for another reason stays hidden. Not saved.
    public bool ShowSunCaps
    {
        get => _showSunCaps;
        set
        {
            if (_showSunCaps == value) return;
            _showSunCaps = value; _flags = null; VisibilityVersion++; _sceneDirty = true;
            if (!value && _selection.Any(HiddenIds.Contains)) SelectMany(_selection.Where(id => !HiddenIds.Contains(id)).ToArray(), recordHistory: false);
        }
    }

    // Marked, a mesh of the project is hidden; unmarked, it shows again.
    public bool SetSunCaps(IEnumerable<string> ids, bool on)
    {
        var meshes = ids.Where(id => Document.Project.Changes.Added.ContainsKey(id) && Outliner.EntryOf(id).SunCap != on).Distinct().ToArray();
        if (meshes.Length == 0) { Status = on ? Loc.T("Select meshes of the project that are not sun caps yet.") : Loc.T("None of these is a sun cap."); return false; }
        if (!EditVisibility(o => o.SetSunCaps(meshes, on), on ? Loc.T("Mark as sun cap") : Loc.T("No longer a sun cap"))) return false;
        if (_selection.Any(HiddenIds.Contains)) SelectMany(_selection.Where(id => !HiddenIds.Contains(id)).ToArray(), recordHistory: false);
        Status = on ? Loc.F("{0} sun cap(s) marked and hidden; they are exported as before.", meshes.Length) : Loc.F("{0} mesh(es) no longer sun caps.", meshes.Length);
        return true;
    }

    // The game's invisible boxes that only cast a shadow, not marked yet: nothing else is told by its mesh alone.
    public string[] LikelySunCaps() => [.. Document.Project.Changes.Added.Values.Where(a => !Outliner.EntryOf(a.Id).SunCap && a.Mesh.Path[(a.Mesh.Path.LastIndexOf('\\') + 1)..] is var name
        && name.Contains("invisible", StringComparison.OrdinalIgnoreCase) && name.Contains("shadow", StringComparison.OrdinalIgnoreCase)).Select(a => a.Id)];

    // Their boxes, since an invisible mesh shows nothing of itself.
    private void BuildSunCapOverlay()
    {
        if (!_showSunCaps) return;
        var eye = Coordinates.ViewToGame(Camera.Eye);
        foreach (string id in SunCaps)
        {
            if (!IsShown(id) || _selectionSet.Contains(id) || !Document.Project.Changes.Added.TryGetValue(id, out var item) || System.Numerics.Vector3.DistanceSquared(item.Transform.Position, eye) > InteriorRange * InteriorRange
                || !_assets.TryGetValue(MeshKeyFor(id, item.Mesh), out var mesh)) continue;
            NCWE.Render.D3DRenderer.AddBox(_renderer.OverlayLines, mesh.Bounds, item.Transform.ViewMatrix, SunCapColor);
        }
    }
    private static readonly System.Numerics.Vector4 SunCapColor = new(1, .62f, .18f, 1);

    public bool IsShown(string id) => !HiddenIds.Contains(id) && (_isolated is null || _isolated.Contains(id));
    public bool IsLocked(string id) => LockedIds.Contains(id) || RemoteLockOwner?.Invoke(id) is not null;
    // Collaboration: who else is editing this object (their selection locks it for everyone else).
    public Func<string, string?>? RemoteLockOwner { get; set; }
    public string LockedMessage(string id) => RemoteLockOwner?.Invoke(id) is { } who ? Loc.F("{0} is editing it: wait until they select something else.", who) : Loc.T("Locked: unlock it to move it (L or the outliner).");
    public bool IsPickable(string id) => IsShown(id) && !IsLocked(id);

    // The selection minus locked objects, for edits; tells the user when some were left out.
    internal IReadOnlyList<ScenePlacement> EditableSelection(string action)
    {
        var all = SelectedObjects().Where(o => o.CanEdit && !o.Deleted).ToArray();
        var free = all.Where(o => !IsLocked(o.Id)).ToArray();
        if (free.Length < all.Length)
            Status = all.Where(o => IsLocked(o.Id)).Select(o => RemoteLockOwner?.Invoke(o.Id)).OfType<string>().FirstOrDefault() is { } who
                ? Loc.F("{0} object{1} not {2}: {3} is editing {4}.", all.Length - free.Length, (all.Length - free.Length == 1 ? "" : "s"), action, who, (all.Length - free.Length == 1 ? Loc.T("it") : Loc.T("them")))
                : Loc.F("{0} locked object{1} not {2} (unlock: L or the outliner).", all.Length - free.Length, (all.Length - free.Length == 1 ? "" : "s"), action);
        return free;
    }

    private bool EditVisibility(Func<ProjectOutliner, ProjectOutliner> change, string name)
    {
        bool ok = EditOutliner(change, name);
        if (ok) { VisibilityVersion++; _sceneDirty = true; }
        return ok;
    }

    // H: hides the selection (and deselects it).
    public void HideSelected()
    {
        var ids = _selection.ToArray();
        if (SelectedRoadId is { } road) ids = [.. ids, road];
        if (SelectedLane is { } lane) ids = [.. ids, LaneEntryId(lane)];
        if (ids.Length == 0) { Status = Loc.T("Select what to hide first."); return; }
        if (EditVisibility(o => o.SetHidden(ids, [], true), ids.Length == 1 ? Loc.T("Hide") : Loc.F("Hide {0} objects", ids.Length)))
        {
            if (SelectedRoadId is not null) SelectRoad(null);
            if (SelectedLane is not null) SelectLane(null);
            Select(null, recordHistory: false);
            Status = Loc.F("{0} object{1} hidden · Alt+H shows everything again.", ids.Length, (ids.Length == 1 ? "" : "s"));
        }
    }

    // Outliner eye: hides or shows objects and folders.
    public bool SetHidden(IReadOnlyCollection<string> objects, IReadOnlyCollection<string> folders, bool hidden)
    {
        if (objects.Count + folders.Count == 0) return false;
        if (!EditVisibility(o => o.SetHidden(objects, folders, hidden), hidden ? Loc.T("Hide") : Loc.T("Show"))) return false;
        if (hidden)
        {
            var gone = HiddenIds;
            if (_selection.Any(gone.Contains)) SelectMany(_selection.Where(id => !gone.Contains(id)).ToArray(), recordHistory: false);
            if (SelectedLane is { } lane && gone.Contains(LaneEntryId(lane))) SelectLane(null);
        }
        return true;
    }

    // Alt+H: every hidden object and folder shows again.
    public void RevealAll()
    {
        int count = HiddenIds.Count(id => !Outliner.EntryOf(id).SunCap) + Outliner.Folders.Values.Count(f => f.Hidden);
        if (count == 0 && _isolated is null && !Constructing) { Status = Loc.T("Nothing is hidden."); return; }
        if (count != 0) EditVisibility(o => o.Revealed(hidden: true, locked: false), Loc.T("Show everything"));
        if (_isolated is not null) ExitIsolation();
        ExitConstruction();
        Status = SunCaps.Count > 0 && !_showSunCaps ? Loc.F("Everything is shown again, but the {0} sun cap(s): the Interiors layer shows them.", SunCaps.Count) : Loc.T("Everything is shown again.");
    }

    // Shift+H: only the selection is drawn (the rest of the world too is hidden) until Shift+H again.
    public void ToggleIsolation()
    {
        if (_isolated is not null) { ExitIsolation(); Status = Loc.T("Isolation ended."); return; }
        var ids = _selection.ToHashSet(StringComparer.Ordinal);
        if (SelectedRoadId is { } road) ids.Add(road);
        if (ids.Count == 0) { Status = Loc.T("Select what to isolate first."); return; }
        _isolated = ids; VisibilityVersion++; _sceneDirty = true;
        Status = Loc.F("Isolated: {0} object{1} · Shift+H to see everything.", ids.Count, (ids.Count == 1 ? "" : "s"));
    }

    public void ExitIsolation()
    {
        if (_isolated is null) return;
        _isolated = null; VisibilityVersion++; _sceneDirty = true;
    }

    // L: locks the selection, or unlocks it when all of it is locked.
    public void ToggleLockSelected()
    {
        var ids = _selection.ToArray();
        if (SelectedRoadId is { } road) ids = [.. ids, road];
        if (SelectedLane is { } lane) ids = [.. ids, LaneEntryId(lane)];
        if (ids.Length == 0) { Status = Loc.T("Select what to lock first."); return; }
        bool locking = !ids.All(IsLocked);
        if (EditVisibility(o => o.SetLocked(ids, [], locking), locking ? Loc.T("Lock") : Loc.T("Unlock")))
            Status = locking ? Loc.F("{0} object{1} locked: clicks go through, edits skip {2} · L again or Alt+L to unlock.", ids.Length, (ids.Length == 1 ? "" : "s"), (ids.Length == 1 ? Loc.T("it") : Loc.T("them")))
                : Loc.F("{0} object{1} unlocked.", ids.Length, (ids.Length == 1 ? "" : "s"));
    }

    public bool SetLocked(IReadOnlyCollection<string> objects, IReadOnlyCollection<string> folders, bool locked)
        => objects.Count + folders.Count != 0 && EditVisibility(o => o.SetLocked(objects, folders, locked), locked ? Loc.T("Lock") : Loc.T("Unlock"));

    // Alt+L.
    public void UnlockAll()
    {
        if (LockedIds.Count == 0 && !Outliner.Folders.Values.Any(f => f.Locked)) { Status = Loc.T("Nothing is locked."); return; }
        if (EditVisibility(o => o.Revealed(hidden: false, locked: true), Loc.T("Unlock everything"))) Status = Loc.T("Everything is unlocked.");
    }
}
