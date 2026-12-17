// SPDX-License-Identifier: GPL-3.0-only
using System.Numerics;

namespace NCWE.Formats;

public sealed record NativeWorkspotState(ulong Id, Vector3 Position, float Yaw, bool Enabled);
