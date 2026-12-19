// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Immutable;

namespace NCWE.Core;

// Whether a project mesh casts the sun's shadow (castShadows) and the lamps' shadows (castLocalShadows):
// Default leaves it to the mesh file, Always and Never override it. An invisible box that only casts
// (box_game_invisible_shadows_on) needs Always to stop a room's lamps and the sun leaking through a wall.
public sealed record MeshShadows(string Cast = "Default", string Local = "Default")
{
    public static readonly ImmutableArray<string> Modes = ["Default", "Always", "Never"];

    [System.Text.Json.Serialization.JsonIgnore] public bool IsDefault => Cast == "Default" && Local == "Default";

    public MeshShadows Validated()
    {
        if (!Modes.Contains(Cast) || !Modes.Contains(Local)) throw new InvalidDataException($"Mesh shadows are {string.Join(", ", Modes)}.");
        return this;
    }
}
