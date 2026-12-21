// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;

namespace NCWE.Studio.Session;

// Destructible props (Inspector ▸ Destructible prop, MCP set_physics): changes the objects' settings in one undo step. A game
// mesh is replaced by a project copy; the copies take the originals' place in the selection.
internal sealed partial class StudioSession
{
    public IReadOnlyList<string>? SetPhysics(IReadOnlyCollection<string> ids, Func<PropPhysics?, PropPhysics?> change, string undoName)
    {
        if (ids.Count == 0 || RefuseRemoteLocked(ids)) return null;
        IReadOnlyList<string> result = [];
        if (!Apply(() => result = Document.SetPhysics(ids, change, undoName))) return null;
        if (ids.Any(_selectionSet.Contains) && !result.SequenceEqual(ids)) SelectMany(result, recordHistory: false);
        return result;
    }
}
