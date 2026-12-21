// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Core.Lights;

// A light placed just above a project mesh is usually inside its luminaire or above a ceiling: with shadows on,
// the mesh blocks it and the room stays dark (NetWatch stairs and ceiling lights, proven in the game). Up to 40 cm
// above a mesh's pivot and within 60 cm of it across is flagged; the export lists it, it changes nothing.
public static class CoveredLights
{
    public const float Above = .40f, Across = .60f;

    public sealed record Finding(string Light, Vector3 Position, string Mesh, float Height)
    {
        public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Light \"{Light}\" ({Position.X:0.00}, {Position.Y:0.00}, {Position.Z:0.00}) is {Height * 100:0} cm above mesh {Mesh}: inside its luminaire or above a ceiling? With shadows on, the mesh blocks it.");
    }

    public static IReadOnlyList<Finding> Find(ChangeSet changes)
    {
        var meshes = changes.Added.Values.ToArray();
        var found = new List<Finding>();
        foreach (var light in changes.Elements.Values.Where(e => e.Properties.Kind == ElementKind.Light && e.Properties.Shadows).OrderBy(e => e.Name, StringComparer.Ordinal))
        {
            Vector3 p = light.Transform.Position;
            foreach (var mesh in meshes)
            {
                Vector3 q = mesh.Transform.Position;
                float up = p.Z - q.Z;
                if (up < 0 || up > Above || Vector2.Distance(new(p.X, p.Y), new(q.X, q.Y)) >= Across) continue;
                found.Add(new(light.Name, p, Path.GetFileName(mesh.Mesh.Path.Replace('\\', '/')), up));
                break;
            }
        }
        return found;
    }
}
