// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core.MeshEditing;

namespace NCWE.Core.Lights;

// What a mesh is to a room's shell: by its name, and part by part by what its material is, since a pane is
// often the same mesh as a wall in another look, or one part of it.
public static class RoomPieces
{
    // Null: not part of any room's shell.
    public static RoomSurvey.Surface? SurfaceOf(string path, bool door = false)
    {
        if (door) return RoomSurvey.Surface.Door;
        string name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        bool Named(string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (Named("invisible")) return null;
        // What hangs in a window is the window, not a wall over it.
        if (Named("blinds") || Named("curtain")) return RoomSurvey.Surface.Window;
        // A wall module with a window or a door in it is a wall: its hole is seen as one.
        if (BuildCatalog.NamedWall(path)) return RoomSurvey.Surface.Solid;
        return WallFit.KindOf(path) switch
        {
            WallPieceKind.Window => RoomSurvey.Surface.Window, WallPieceKind.Door => RoomSurvey.Surface.Door,
            _ => Named("glass") ? RoomSurvey.Surface.Window : RoomSurvey.Surface.Solid
        };
    }

    // One part of a piece, by its material (null: not known).
    public static RoomSurvey.Surface? SurfaceOf(RoomSurvey.Surface? named, SurfaceMaterial? material) => material?.Kind switch
    {
        SurfaceKind.Decal or SurfaceKind.Hidden or SurfaceKind.LightGradient or SurfaceKind.Water or SurfaceKind.Foliage => null,
        SurfaceKind.Glass or SurfaceKind.Window when named == RoomSurvey.Surface.Solid => RoomSurvey.Surface.Window,
        _ => named
    };
}
