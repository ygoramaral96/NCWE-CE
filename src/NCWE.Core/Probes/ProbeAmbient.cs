// SPDX-License-Identifier: GPL-3.0-only
// The ambient light a reflection probe gives: six colours, one for each way a surface can face, and their mix at a point.
// Read in the game (2.5), in the compute passes of staticshader_final.cache:
// - m_reflectionProbeSH: a probe's six colours are the mean of its relit cube about each axis, weighed by the squared cosine,
//   the sky's part included. The lighting pass weighs the six by the squared normal and mixes the probes (ProbeMix).
// - m_reflectionProbeRelight: a texel that saw the sky takes the sky's colour times a float of the probe, a surface its albedo
//   times its light: the sun, the probe's lamps (windowed inverse square, no shadow) and the ambient cube of a probe.
// Taken here from the names, not read: that the float is the node's skyScale, and that the probe lighting the surfaces is the
// probe itself, bounce after bounce (the node's neighborMode picks it in the game).
// Not in here: the emission of the captured surfaces, the node's simple fog.
// The sky's part is measured against the open sky of the view being drawn: a probe that saw nothing but sky, at a sky scale of 1,
// lights a surface as the open sky does there. So a sky scale of 0.5 is half the light of the street, as in the game,
// whatever brightness the editor draws its sky with.
using System.Numerics;

namespace NCWE.Core;

// What a probe's light depends on besides its box. Capture: the .envprobe. Sky: the node's skyScale, 0 with hideSkyColor.
public sealed record ProbeLight(string Capture, float Sky, bool InShadow, uint LightChannels, Vector3 CaptureOffset);

// A patch of a probe's capture, in the probe's frame: the way it lies, how far, how it faces, its diffuse colour, the share of it that
// is sky and the solid angle it fills.
public readonly record struct ProbeSurfel(Vector3 Direction, float Distance, Vector3 Normal, Vector3 Albedo, float Sky, float Solid);

// A lamp as the editor's direct light draws it (view space). Source2: what is added to the squared distance. OneSided: an area
// light that shines from its front only, by the cosine to its axis. A capsule counts as a lamp at its middle.
public readonly record struct ProbeLamp(Vector3 Position, float Radius, Vector3 Color, float Source2, Vector3 Axis, float CosInner, float CosOuter, bool Cone, bool Linear, uint Channels, bool OneSided = false)
{
    // The light a surface of normal n gets at p, in the unit of the ambient: times the albedo, it is what the surface shows.
    public Vector3 At(Vector3 p, Vector3 n)
    {
        var to = Position - p;
        float d2 = to.LengthSquared();
        if (d2 >= Radius * Radius || d2 < 1e-8f) return default;
        var l = to / MathF.Sqrt(d2);
        float facing = Vector3.Dot(n, l);
        if (facing <= 0) return default;
        float ratio = d2 / (Radius * Radius), window = 1 - ratio * ratio;
        float cone = Cone ? Math.Clamp((Vector3.Dot(-l, Axis) - CosOuter) / Math.Max(CosInner - CosOuter, 1e-3f), 0, 1) : OneSided ? Math.Clamp(Vector3.Dot(-l, Axis), 0, 1) : 1;
        return Color * (window * window * (Linear ? 1 : 1 / (d2 + Source2)) * facing * cone);
    }
}

// The sky and the sun of a view (view space). Sky: the colour drawn that way. Open: what a surface facing that way gets under the
// open sky. Sun: its colour over pi, so that times the cosine and the albedo it is what a sunlit surface shows.
public sealed record ProbeSky(Func<Vector3, Vector3> Sky, Func<Vector3, Vector3> Open, Vector3 SunDirection, Vector3 Sun);

// Six colours, +X -X +Y -Y +Z -Z of view space: the light of the surfaces the probe saw, and of the sky at a sky scale of 1.
// SkyMirror: the sky's part for a reflection, in the brightness the sky is drawn with.
public sealed record ProbeColors(Vector3[] Surfaces, Vector3[] Sky, Vector3[] SkyMirror)
{
    public Vector3 Ambient(int axis, float skyScale) => Surfaces[axis] + Sky[axis] * skyScale;
    public Vector3 Mirror(int axis, float skyScale) => Surfaces[axis] + SkyMirror[axis] * skyScale;
}

public static class ProbeAmbient
{
    // Light between the captured surfaces goes on until a round adds less than this share of the sum: the game feeds each frame's
    // ambient into the next, without end. The limit is for a capture of nearly white surfaces, which would hardly settle.
    private const float Settled = .001f;
    private const int MostRounds = 128;

    private static readonly Vector3[] Axes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];

    // The six colours seen by a surface of this normal.
    public static Vector3 Toward(ReadOnlySpan<Vector3> colors, Vector3 normal)
    {
        var sum = Vector3.Zero;
        for (int a = 0; a < 6; a++)
        {
            float c = Math.Max(Vector3.Dot(Axes[a], normal), 0);
            sum += colors[a] * (c * c);
        }
        return sum;
    }

    // rotation: the probe's. at: its capture point (view space). sunlit: whether the sun reaches each surfel, null for none.
    public static ProbeColors Light(ReadOnlySpan<ProbeSurfel> capture, Quaternion rotation, Vector3 at, ProbeSky sky, IReadOnlyList<ProbeLamp> lamps, float[]? sunlit)
    {
        int n = capture.Length;
        var directions = new Vector3[n];
        var normals = new Vector3[n];
        var albedo = new Vector3[n];
        var direct = new Vector3[n];
        var skies = new Vector3[n];
        var all = new Vector3[n];
        bool surfaces = false;
        for (int i = 0; i < n; i++)
        {
            var s = capture[i];
            var d = directions[i] = Coordinates.GameToView(Vector3.Transform(s.Direction, rotation));
            all[i] = sky.Sky(d);
            skies[i] = all[i] * s.Sky;
            if (s.Sky >= 1) continue;
            surfaces = true;
            var normal = normals[i] = Coordinates.GameToView(Vector3.Transform(s.Normal, rotation));
            albedo[i] = s.Albedo * (1 - s.Sky);
            var light = sunlit is null ? default : sky.Sun * (Math.Max(Vector3.Dot(normal, sky.SunDirection), 0) * sunlit[i]);
            var p = at + d * s.Distance;
            foreach (var lamp in lamps) light += lamp.At(p, normal);
            direct[i] = albedo[i] * light;
        }
        var weights = new float[n * 6];
        var total = new float[6];
        for (int i = 0; i < n; i++)
            for (int a = 0; a < 6; a++)
            {
                float c = Math.Max(Vector3.Dot(Axes[a], directions[i]), 0);
                total[a] += weights[i * 6 + a] = capture[i].Solid * c * c;
            }
        Vector3[] Mean(Vector3[] radiance)
        {
            var mean = new Vector3[6];
            for (int i = 0; i < n; i++)
            {
                if (radiance[i] == default) continue;
                for (int a = 0; a < 6; a++) mean[a] += radiance[i] * weights[i * 6 + a];
            }
            for (int a = 0; a < 6; a++) mean[a] /= Math.Max(total[a], 1e-12f);
            return mean;
        }
        // One round is linear in the six colours: hand[a, b] is how much of colour b the surfaces give back to colour a.
        var hand = new Vector3[6, 6];
        if (surfaces)
            for (int i = 0; i < n; i++)
            {
                if (albedo[i] == default) continue;
                for (int b = 0; b < 6; b++)
                {
                    float c = Math.Max(Vector3.Dot(Axes[b], normals[i]), 0);
                    if (c == 0) continue;
                    for (int a = 0; a < 6; a++) hand[a, b] += albedo[i] * (c * c * weights[i * 6 + a] / Math.Max(total[a], 1e-12f));
                }
            }
        // What the surfaces hand on of an ambient, all rounds together.
        Vector3[] Handed(Vector3[] first)
        {
            var sum = new Vector3[6];
            if (!surfaces) return sum;
            var round = first;
            for (int k = 0; k < MostRounds; k++)
            {
                var next = new Vector3[6];
                float added = 0, whole = 0;
                for (int a = 0; a < 6; a++)
                {
                    for (int b = 0; b < 6; b++) next[a] += hand[a, b] * round[b];
                    sum[a] += next[a];
                    added += Vector3.Dot(next[a], Vector3.One);
                    whole += Vector3.Dot(sum[a], Vector3.One);
                }
                if (added <= whole * Settled) break;
                round = next;
            }
            return sum;
        }
        static Vector3[] Plus(Vector3[] a, Vector3[] b) => [.. a.Zip(b, (x, y) => x + y)];

        Vector3[] seen = Mean(skies), whole = Mean(all), open = new Vector3[6];
        for (int a = 0; a < 6; a++)
            open[a] = sky.Open(Axes[a]) * new Vector3(Share(seen[a].X, whole[a].X), Share(seen[a].Y, whole[a].Y), Share(seen[a].Z, whole[a].Z));
        var handed = Handed(open);
        var lit = Mean(direct);
        return new(Plus(lit, Handed(lit)), Plus(open, handed), Plus(seen, handed));
    }

    private static float Share(float part, float whole) => whole > 1e-9f ? Math.Clamp(part / whole, 0, 1) : 0;

    // The ambient light at a point on a surface of this normal (view space), and how much of the point the probes cover: the
    // rest is the baked GI's. The shader's ProbeAmbient (MaterialRendering.cs) does the same. colors: each probe's six, in the
    // order of probes; with the Mirror ones and the reflected direction for a normal, it is what a rough surface reflects.
    public static (Vector3 Light, float Cover) At(IReadOnlyList<ProbeBox> probes, IReadOnlyList<Vector3[]> colors, Vector3 view, Vector3 normal, uint pixelChannels = 256, float giCoverage = 0)
    {
        var (shares, bare) = ProbeMix.At(probes, view, pixelChannels, giCoverage);
        var light = Vector3.Zero;
        for (int i = 0; i < shares.Length; i++)
            if (shares[i] > 0) light += Toward(colors[i], normal) * shares[i];
        return (light, 1 - bare);
    }
}
