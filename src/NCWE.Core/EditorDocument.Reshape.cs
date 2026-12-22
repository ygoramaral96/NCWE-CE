// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Core;

public sealed partial class EditorDocument
{
    // Objects moved, project meshes taken away and others put in their place: one undo step (a wall
    // pulled, WallPull). A new object goes to the folder and wears the tag of the one it is `Like`;
    // what goes takes its attached collision along. Returns the new objects.
    public IReadOnlyList<string> Reshape(IReadOnlyDictionary<string, PlacementTransform> moves, IReadOnlyCollection<string> dropped, IReadOnlyCollection<(AuthoredPlacement Item, string Like)> added,
        IReadOnlyCollection<AuthoredCollision> collisions, string name)
    {
        var changes = Project.Changes; var gone = dropped.ToHashSet(StringComparer.Ordinal);
        foreach (var (id, transform) in WithLinked(moves))
        {
            var item = RequireEditable(id); var validated = transform.Validated();
            if (item.Transform != validated) changes = WithTransform(changes, item, validated);
        }
        foreach (string id in gone)
        {
            if (!changes.Added.ContainsKey(id)) throw new InvalidOperationException("Only a mesh of the project can be replaced.");
            changes = changes with { Added = changes.Added.Remove(id) };
        }
        changes = changes with { Collisions = changes.Collisions.RemoveRange(changes.Collisions.Values.Where(c => c.AttachedTo is { } owner && gone.Contains(owner)).Select(c => c.Id).ToArray()) };
        var outliner = changes.Outliner ?? ProjectOutliner.Empty;
        foreach (var (item, like) in added)
        {
            if (item.Mesh.Hash == 0 || string.IsNullOrWhiteSpace(item.Mesh.Path)) throw new InvalidDataException("An added object requires a resource reference.");
            if (!item.Id.StartsWith("a:", StringComparison.Ordinal) || changes.Added.ContainsKey(item.Id)) throw new InvalidOperationException("An added object needs a new a: identity.");
            changes = changes with { Added = changes.Added.Add(item.Id, item with { Transform = item.Transform.Validated() }) };
            if (outliner.Entries.GetValueOrDefault(like) is { } entry) outliner = outliner.Update([item.Id], _ => entry with { Label = null });
            foreach (var collision in collisions.Where(c => c.AttachedTo == item.Id))
            {
                changes = changes with { Collisions = changes.Collisions.Add(collision.Id, collision.Validated()) };
                if (outliner.Entries.GetValueOrDefault(like) is { } beside) outliner = outliner.Update([collision.Id], _ => beside with { Label = null });
            }
        }
        if (outliner != (changes.Outliner ?? ProjectOutliner.Empty)) changes = changes with { Outliner = outliner };
        if (changes != Project.Changes) Execute(name, changes);
        return [.. added.Select(a => a.Item.Id)];
    }
}
