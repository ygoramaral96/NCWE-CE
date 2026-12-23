// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;
using NCWE.Core;
using NCWE.Core.Lights;

namespace NCWE.Studio.Session;

// The probes and the zone made for a room follow its walls: after a step that changed pieces near them, the room is
// read again once the meshes are in their place, and what it asks for now goes into that same step. A room next door
// shares the wall, so that it is read too. What was changed by hand since is left as it is.
internal sealed partial class StudioSession
{
    private EditorDocument? _followed;
    private readonly HashSet<string> _roomsTouched = new(StringComparer.Ordinal);
    private double _touchedAt;
    private bool _followingRoom;
    // The project as the last step that touched a room left it: with any other step since, the light takes a step of its own.
    private ChangeSet? _touchedChanges;
    // Farther than this from the view, the pieces of a room may not be loaded: it waits until the view comes near.
    private const float FollowReach = 60;
    private const double FollowDelay = 1.2;

    private IEnumerable<RoomLight> RoomsToFollow => _roomsTouched.Select(id => Document.RoomLights.GetValueOrDefault(id)).OfType<RoomLight>().Where(l => Vector3.Distance(l.At, Coordinates.ViewToGame(Camera.Eye)) < FollowReach);

    // Something is about to follow: an automation waits for it.
    public bool RoomFollowPending => Settings.RoomLightFollows && (_followingRoom || _roomsTouched.Count > 0 && RoomsToFollow.Any());

    // Once a frame.
    public void FollowRooms()
    {
        if (!ReferenceEquals(_followed, Document))
        {
            if (_followed is { } old) old.Edited -= NoteTouchedRooms;
            _followed = Document; _roomsTouched.Clear(); Document.Edited += NoteTouchedRooms;
        }
        if (_roomsTouched.Count == 0 || _followingRoom || _now - _touchedAt < FollowDelay || Document.ReadOnly) return;
        if (!Settings.RoomLightFollows) { _roomsTouched.Clear(); return; }
        if (StreamMetrics is { } m && (m.PendingSectors > 0 || m.PendingMeshes > 0 || m.ActiveWorkers > 0)) return;
        if (RoomsToFollow.FirstOrDefault() is { } light) _ = FollowRoom(light);
    }

    private void NoteTouchedRooms(ProjectData before, ProjectData after, string name)
    {
        // What is undone or redone had its light with it.
        if (name.StartsWith("Undo ", StringComparison.Ordinal) || name.StartsWith("Redo ", StringComparison.Ordinal)) { _roomsTouched.Clear(); return; }
        var touched = RoomFollow.Touched(before.Changes, after.Changes, id => Document.TryGetObject(id)?.Original?.Transform.Position);
        if (touched.IsEmpty) return;
        _roomsTouched.UnionWith(touched); (_touchedAt, _touchedChanges) = (_now, after.Changes);
    }

    // Its walls may have come over the point it is found by, or gone past it, so that another room is there now.
    private async Task<RoomReading> FindRoom(EditorDocument document, RoomLight light)
    {
        var places = RoomFollow.Places(light); var others = document.RoomLights.Values.Where(l => l.Id != light.Id && !l.Made.IsDefaultOrEmpty).ToArray(); RoomReading? first = null, best = null; int most = 0, closed = 0;
        foreach (var place in places)
        {
            if (best?.Survey?.Contains(place) == true || closed > 3) continue;
            var read = await MeasureRoom(place); first ??= read; if (read.Survey is not { } room) { closed++; continue; }
            int held = RoomFollow.Held(room, places); if (held * 2 > places.Length) return read;
            // The room of another light, that this one only reaches into now.
            if (held > most && !others.Any(l => room.Contains(l.At))) (best, most) = (read, held);
        }
        return best ?? first!;
    }

    private async Task FollowRoom(RoomLight light)
    {
        _followingRoom = true; var document = Document; var changes = document.Project.Changes;
        try
        {
            var read = await FindRoom(document, light);
            var (boxes, around) = read.Survey is { } room ? await Task.Run(() => RoomProbes.Fit(room) is var fit ? (fit, RoomProbes.Joined(room, fit)) : default) : default;
            if (!ReferenceEquals(document, Document) || !_roomsTouched.Contains(light.Id)) return;
            // Changed meanwhile: read again when that has settled.
            if (!ReferenceEquals(changes, document.Project.Changes)) { _touchedAt = _now; return; }
            _roomsTouched.Remove(light.Id);
            if (read.Survey is null) { Status = Loc.T("The walls do not close the room any more: its probes and zone stay as they were."); return; }
            // Two rooms made one: the first one's light goes over the whole, the other's stays where it is.
            if (document.RoomLights.Values.Where(l => !l.Made.IsDefaultOrEmpty && read.Survey.Contains(l.At)).MinBy(l => l.Id, StringComparer.Ordinal) is { } first && first.Id != light.Id) return;
            var done = document.FollowRoom(light.Id, read.Survey, boxes, around, NearestCapture(light.At), i => Loc.F("Room probe {0}", i + 1), i => Loc.F("Room zone {0}", i + 1), ReferenceEquals(changes, _touchedChanges));
            if (done == RoomFollowed.Followed) { ElementVersion++; _touchedChanges = document.Project.Changes; Status = Loc.T("The room's probes and zone followed its walls"); }
            else if (done == RoomFollowed.ByHand) Status = Loc.T("The walls changed. What you adjusted by hand in the room's light stays: make it again to fit them");
        }
        catch (Exception ex) { _roomsTouched.Remove(light.Id); Error = ex.Message; }
        finally { _followingRoom = false; }
    }

    // Of the room shown: null, nothing was made for it here; false, changed by hand since, so that it stays.
    public bool? RoomFollows => _roomReading?.Survey is { } room && Document.RoomLightOf(room) is { Made.IsDefaultOrEmpty: false } light ? !Document.ChangedByHand(light) : null;

    public void SetRoomLightFollows(bool on) { if (Settings.RoomLightFollows == on) return; Settings.RoomLightFollows = on; Settings.Save(); }
}
