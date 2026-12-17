// SPDX-License-Identifier: GPL-3.0-only
using System.Text.Json.Serialization;

namespace NCWE.Core.Animation;

[JsonConverter(typeof(JsonStringEnumConverter<AnimSourceKind>))]
public enum AnimSourceKind
{
	File,
	Game,
	Empty
}
