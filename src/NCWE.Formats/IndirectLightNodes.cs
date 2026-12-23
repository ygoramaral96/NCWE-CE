// SPDX-License-Identifier: GPL-3.0-only
using NCWE.Core.Lights;
using WolvenKit.RED4.Types;

namespace NCWE.Formats;

// The game's volumes of baked indirect light (worldGIShapeNode), read and written whole: their shape is a mesh of
// its own in the node's axes. Read on 2.5: 989 of them, half of them boxes or prisms, the others up to hundreds of points.
public static class IndirectLightNodes
{
    // Null: a shape or a group Studio does not know; the node is then only moved or deleted.
    public static IndirectLightSettings? Read(worldGIShapeNode node)
    {
        if (node.Shape?.Chunk is not { Vertices: { } points, Indices: { } indices }) return null;
        var light = new IndirectLightSettings
        {
            Points = [.. points.Select(p => new System.Numerics.Vector3(p.X, p.Y, p.Z))], Triangles = [.. indices.Select(i => (int)(ushort)i)],
            Group = node.Group.ToString(), Priority = node.Priority, Interior = node.Interior, Runtime = node.Runtime
        };
        try { return light.Validated(); } catch (InvalidDataException) { return null; }
    }

    // As every one of the game's.
    internal static worldGIShapeNode New() => new()
    {
        IsVisibleInGame = true, Updated = true, Color = new CColor { Red = 133, Green = 191, Blue = 255, Alpha = 64 }
    };

    internal static void Apply(worldGIShapeNode node, IndirectLightSettings light)
    {
        // A copy of the game's keeps its shape as it is, unless another was given.
        if (Read(node) is not { } had || !had.Points.AsSpan().SequenceEqual(light.Points.AsSpan()) || !had.Triangles.AsSpan().SequenceEqual(light.Triangles.AsSpan()))
        {
            var shape = new GeometryShape();
            foreach (var p in light.Points) shape.Vertices.Add(new Vector3 { X = p.X, Y = p.Y, Z = p.Z });
            foreach (int i in light.Triangles) shape.Indices.Add((ushort)i);
            node.Shape = new CHandle<GeometryShape>(shape);
        }
        node.Group = Enum.Parse<Enums.rendGIGroup>(light.Group); node.Priority = light.Priority; node.Interior = light.Interior; node.Runtime = light.Runtime;
    }
}
