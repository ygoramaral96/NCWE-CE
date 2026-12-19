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
    // The game's values for the mesh (or Like), with the project's overrides on top. A complete set of overrides (a copy of
    // a game node) needs no table entry.
    public static DestructibleTemplate TemplateFor(string meshPath, PropPhysics physics)
    {
        var game = DestructibleTemplates.For(physics.Like ?? meshPath) ?? (physics.Complete ? new DestructibleTemplate() : throw new InvalidDataException(
            $"The game has no destructible node for {physics.Like ?? meshPath}: name a mesh whose behaviour to copy (like)."));
        return Overlay(game, physics);
    }

    // The project's overrides on top of a set of values.
    public static DestructibleTemplate Overlay(DestructibleTemplate game, PropPhysics physics) => game with
    {
        SimulationType = physics.SimulationType ?? game.SimulationType, IsDestructible = physics.IsDestructible ?? game.IsDestructible,
        TurnDynamicOnImpulse = physics.TurnDynamicOnImpulse ?? game.TurnDynamicOnImpulse, StartInactive = physics.StartInactive ?? game.StartInactive,
        UseAggregate = physics.UseAggregate ?? game.UseAggregate, EnableSelfCollisionInAggregate = physics.EnableSelfCollisionInAggregate ?? game.EnableSelfCollisionInAggregate,
        IsWorkspot = physics.IsWorkspot ?? game.IsWorkspot, Preset = physics.Preset ?? game.Preset,
        SimMask1 = physics.SimMask1 ?? game.SimMask1, SimMask2 = physics.SimMask2 ?? game.SimMask2,
        QueryMask1 = physics.QueryMask1 ?? game.QueryMask1, QueryMask2 = physics.QueryMask2 ?? game.QueryMask2,
        DamageThreshold = physics.DamageThreshold ?? game.DamageThreshold, DamageEndurance = physics.DamageEndurance ?? game.DamageEndurance,
        ImpulseToDamage = physics.ImpulseToDamage ?? game.ImpulseToDamage, AccumulateDamage = physics.AccumulateDamage ?? game.AccumulateDamage,
        FracturingEffect = physics.FracturingEffect ?? game.FracturingEffect, SystemsToNotifyFlags = physics.SystemsToNotifyFlags ?? game.SystemsToNotifyFlags
    };

    // A copy of a game destructible node with the project's settings: its own values (or Like's) under the overrides.
    public static worldInstancedDestructibleMeshNode Apply(worldInstancedDestructibleMeshNode node, PropPhysics physics)
    {
        var values = physics.Like is { } like ? TemplateFor(like, physics) : Overlay(Read(node), physics);
        Set(node, values);
        return node;
    }

    // The values of a game node read from a sector.
    public static DestructibleTemplate Read(worldInstancedDestructibleMeshNode d)
    {
        var f = d.FilterData.Chunk;
        return new DestructibleTemplate
        {
            SimulationType = d.SimulationType.ToString(), IsDestructible = d.IsDestructible, TurnDynamicOnImpulse = d.TurnDynamicOnImpulse,
            StartInactive = d.StartInactive, UseAggregate = d.UseAggregate, EnableSelfCollisionInAggregate = d.EnableSelfCollisionInAggregate,
            IsWorkspot = d.IsWorkspot, Preset = f?.Preset.GetResolvedText() ?? "World Dynamic",
            SimMask1 = f?.SimulationFilter.Mask1 ?? 0, SimMask2 = f?.SimulationFilter.Mask2 ?? 0,
            QueryMask1 = f?.QueryFilter.Mask1 ?? 0, QueryMask2 = f?.QueryFilter.Mask2 ?? 0,
            DamageThreshold = d.DamageThreshold, DamageEndurance = d.DamageEndurance, ImpulseToDamage = d.ImpulseToDamage,
            AccumulateDamage = d.AccumulateDamage, FracturingEffect = d.FracturingEffect.DepotPath.GetResolvedText() ?? "",
            SystemsToNotifyFlags = (ushort)d.SystemsToNotifyFlags
        };
    }

    // Every value as a project override: a copy of the node behaves as the node, whatever the table says for its mesh.
    public static PropPhysics AsPhysics(DestructibleTemplate t) => new()
    {
        SimulationType = t.SimulationType, IsDestructible = t.IsDestructible, TurnDynamicOnImpulse = t.TurnDynamicOnImpulse, StartInactive = t.StartInactive,
        UseAggregate = t.UseAggregate, EnableSelfCollisionInAggregate = t.EnableSelfCollisionInAggregate, IsWorkspot = t.IsWorkspot, Preset = t.Preset,
        SimMask1 = t.SimMask1, SimMask2 = t.SimMask2, QueryMask1 = t.QueryMask1, QueryMask2 = t.QueryMask2,
        DamageThreshold = t.DamageThreshold, DamageEndurance = t.DamageEndurance, ImpulseToDamage = t.ImpulseToDamage, AccumulateDamage = t.AccumulateDamage,
        FracturingEffect = t.FracturingEffect, SystemsToNotifyFlags = t.SystemsToNotifyFlags
    };

    public static worldInstancedDestructibleMeshNode Create(CResourceAsyncReference<CMesh> mesh, string appearance, PropPhysics physics)
    {
        var t = TemplateFor(mesh.DepotPath.GetResolvedText() ?? "", physics);
        var node = new worldInstancedDestructibleMeshNode
        {
            Mesh = mesh, MeshAppearance = string.IsNullOrEmpty(appearance) ? "default" : appearance,
            FilterDataSource = Enums.physicsFilterDataSource.Parent, UseMeshNavmeshSettings = true, WindImpulseEnabled = true
        };
        Set(node, t);
        node.NavigationSetting = new NavGenNavigationSetting { NavmeshImpact = Enums.NavGenNavmeshImpact.Blocking };
        // One instance, at the node's own placement (instances are relative to it).
        node.InstanceTransforms.Add(new Transform { Orientation = new Quaternion { R = 1 } });
        return node;
    }

    private static void Set(worldInstancedDestructibleMeshNode node, DestructibleTemplate t)
    {
        node.SimulationType = Enum.Parse<Enums.physicsSimulationType>(t.SimulationType);
        node.IsDestructible = t.IsDestructible; node.TurnDynamicOnImpulse = t.TurnDynamicOnImpulse; node.StartInactive = t.StartInactive;
        node.UseAggregate = t.UseAggregate; node.EnableSelfCollisionInAggregate = t.EnableSelfCollisionInAggregate; node.IsWorkspot = t.IsWorkspot;
        node.DamageThreshold = t.DamageThreshold; node.DamageEndurance = t.DamageEndurance; node.ImpulseToDamage = t.ImpulseToDamage; node.AccumulateDamage = t.AccumulateDamage;
        node.SystemsToNotifyFlags = t.SystemsToNotifyFlags;
        node.FilterData = new physicsFilterData
        {
            Preset = t.Preset,
            SimulationFilter = new physicsSimulationFilter { Mask1 = t.SimMask1, Mask2 = t.SimMask2 },
            QueryFilter = new physicsQueryFilter { Mask1 = t.QueryMask1, Mask2 = t.QueryMask2 }
        };
        node.FracturingEffect = t.FracturingEffect.Length > 0 ? new CResourceAsyncReference<worldEffect>(t.FracturingEffect) : new CResourceAsyncReference<worldEffect>();
    }
}
