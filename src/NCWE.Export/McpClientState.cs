// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Export;

public sealed record McpClientState(McpClientKind Kind, string Name, McpRegistration State, string ConfigPath, string? RegisteredCommand, bool CanEdit, string Snippet, string Restart);
