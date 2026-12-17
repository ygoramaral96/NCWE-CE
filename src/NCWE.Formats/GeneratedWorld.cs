// SPDX-License-Identifier: GPL-3.0-only
namespace NCWE.Formats;

public sealed record GeneratedWorld(string BlockPath, GeneratedResource[] Resources, AuthoredResourceLocation[] Objects);
