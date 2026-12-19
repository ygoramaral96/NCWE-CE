// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

// A project mesh written as the game's destructible prop node (worldInstancedDestructibleMeshNode): the body that
// reacts to punches and bumps comes from the node itself (a static mesh with a collision box is rigid whatever the
// box's preset says). Every value comes from the game's own node of the same mesh (DestructibleTemplates, read from the
// game's sectors), so a chair rolls and a box breaks with its own particles exactly as in the game. The mesh brings its
// own physics shapes.
public static class DestructibleNodes
{
    public static DestructibleTemplate TemplateFor(string meshPath, PropPhysics physics) =>
        DestructibleTemplates.For(physics.Like ?? meshPath) ?? throw new InvalidDataException(
            $"The game has no destructible node for {physics.Like ?? meshPath}: name a mesh whose behaviour to copy (like).");

    public static worldInstancedDestructibleMeshNode Create(CResourceAsyncReference<CMesh> mesh, string appearance, PropPhysics physics)
    {
        var t = TemplateFor(mesh.DepotPath.GetResolvedText() ?? "", physics);
        var node = new worldInstancedDestructibleMeshNode
        {
            Mesh = mesh, MeshAppearance = string.IsNullOrEmpty(appearance) ? "default" : appearance,
            SimulationType = Enum.Parse<Enums.physicsSimulationType>(t.SimulationType),
            FilterDataSource = Enums.physicsFilterDataSource.Parent,
            IsDestructible = t.IsDestructible, TurnDynamicOnImpulse = t.TurnDynamicOnImpulse, StartInactive = t.StartInactive,
            UseAggregate = t.UseAggregate, EnableSelfCollisionInAggregate = t.EnableSelfCollisionInAggregate, IsWorkspot = t.IsWorkspot,
            DamageThreshold = t.DamageThreshold, DamageEndurance = t.DamageEndurance, ImpulseToDamage = t.ImpulseToDamage, AccumulateDamage = t.AccumulateDamage,
            UseMeshNavmeshSettings = true, SystemsToNotifyFlags = t.SystemsToNotifyFlags, WindImpulseEnabled = true
        };
        node.FilterData = new physicsFilterData
        {
            Preset = t.Preset,
            SimulationFilter = new physicsSimulationFilter { Mask1 = t.SimMask1, Mask2 = t.SimMask2 },
            QueryFilter = new physicsQueryFilter { Mask1 = t.QueryMask1, Mask2 = t.QueryMask2 }
        };
        node.NavigationSetting = new NavGenNavigationSetting { NavmeshImpact = Enums.NavGenNavmeshImpact.Blocking };
        if (t.FracturingEffect.Length > 0) node.FracturingEffect = new CResourceAsyncReference<worldEffect>(t.FracturingEffect);
        // One instance, at the node's own placement (instances are relative to it).
        node.InstanceTransforms.Add(new Transform { Orientation = new Quaternion { R = 1 } });
        return node;
    }
}
