using System.Collections.Generic;
using System.Numerics;
using NCWE.Core;

namespace NCWE.Studio.Viewport;

internal sealed record CollabPeer(string Id, string Name, Vector4 Color, Vector3? Eye, Vector3 Forward, IReadOnlyList<Bounds3> Selection, string? Tool, bool Viewer);
