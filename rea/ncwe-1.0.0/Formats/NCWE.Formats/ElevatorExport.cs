using System.Collections.Immutable;
using NCWE.Core;

namespace NCWE.Formats;

public sealed record ElevatorExport(ImmutableArray<PreparedNode> Nodes, ImmutableArray<DeviceEntry> Devices, ImmutableArray<PersistentEntry> States, AuthoredCollision? Shaft, ImmutableArray<(string Key, string Text)> Texts = default(ImmutableArray<(string Key, string Text)>));
