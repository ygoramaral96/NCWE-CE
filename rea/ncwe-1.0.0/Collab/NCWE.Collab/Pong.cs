using System;

namespace NCWE.Collab;

public sealed record Pong(long T, DateTimeOffset ServerTime) : ServerMessage;
