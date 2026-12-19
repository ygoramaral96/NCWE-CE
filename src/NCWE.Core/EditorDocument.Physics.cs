// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

// Destructible props: a mesh written as the game's destructible node, with the game's values for its mesh or the
// project's own. A game mesh changed here is replaced by a project copy (as with a material).
public sealed partial class EditorDocument
{
    // Why the destructible settings of an object cannot be changed (null: they can).
    public string? PhysicsRefusal(string id)
    {
        if (TryGetObject(id) is not { } item) return "Unknown object.";
        if (!item.CanEdit || item.Deleted) return item.Diagnostic ?? "This object cannot be edited.";
        if (item.Mesh is null || item.ElementProperties is not null || item.IsCollision) return "Only meshes can be destructible props.";
        if (item.Original is not { } original) return null;
        if (original.OccluderNode || original.Entity is not null || !original.EntityParts.IsDefaultOrEmpty || !original.Deformation.IsDefaultOrEmpty)
            return "Only plain meshes can be destructible props.";
        if (original.InstanceOffsets.Length > 1) return "This node draws its mesh several times: it cannot be copied into the project.";
        bool supported = original.Source.InstanceIndex >= 0 ? original.Support == PlacementSupport.InstancedMesh
            : NodeFamilies.IsStaticMesh(original.Source.NodeType) || original.Source.NodeType == NodeFamilies.Destructible;
        return supported ? null : "This node family cannot be copied into the project.";
    }

    // Changes the destructible settings of each object (null: a static mesh) in one undo step. Returns the ids now holding
    // them, in the given order (a copy's id for a game mesh).
    public IReadOnlyList<string> SetPhysics(IEnumerable<string> ids, Func<PropPhysics?, PropPhysics?> change, string name = "Destructible prop")
    {
        var changes = Project.Changes;
        var result = new List<string>();
        foreach (string id in ids.Distinct(StringComparer.Ordinal))
        {
            if (PhysicsRefusal(id) is { } reason) throw new InvalidOperationException(reason);
            var item = GetObject(id);
            var current = item.Physics;
            var next = change(current)?.Validated();
            if (next == current) { result.Add(id); continue; }
            if (item.Added is { } added)
            {
                // A copy of a game destructible node made static becomes a mesh node of its own.
                var template = added.Template is { NodeType: NodeFamilies.Destructible } && next is null ? null : added.Template;
                changes = changes with { Added = changes.Added.SetItem(id, added with { Physics = next, Template = template }) };
                result.Add(id);
                continue;
            }
            var original = item.Original!;
            // A whole node keeps every property of the game's (a static mesh node made destructible gets a destructible node
            // at export, and gets its own back when switched off); a game destructible switched off and an instance become
            // mesh nodes of their own.
            bool keepNode = original.Source.InstanceIndex < 0 && !(original.Source.NodeType == NodeFamilies.Destructible && next is null);
            string copyId = NewObjectId();
            var copy = new AuthoredPlacement(copyId, item.Name, original.Mesh!, (keepNode ? item.Transform : item.CopyTransform).Validated())
            {
                Template = keepNode ? original.Source : null, Replaces = [id], Occluder = original.Occluder, Physics = next,
                StreamingDistance = original.MaxStreamingDistance is > 0 and <= AuthoredPlacement.MaxStreamingDistance ? original.MaxStreamingDistance : null
            };
            changes.Modified.TryGetValue(id, out var existing);
            changes = changes with { Modified = changes.Modified.SetItem(id, new(original.Source, existing?.Transform, true) { DisabledShapes = existing?.DisabledShapes ?? [] }), Added = changes.Added.Add(copyId, copy) };
            // The copy keeps the original's place in the outliner (folder, tag, label).
            if ((changes.Outliner ?? ProjectOutliner.Empty).Entries.GetValueOrDefault(id) is { } entry)
                changes = changes with { Outliner = (changes.Outliner ?? ProjectOutliner.Empty).Update([copyId], _ => entry) };
            result.Add(copyId);
        }
        if (changes != Project.Changes) Execute(name, changes);
        return result;
    }
}
