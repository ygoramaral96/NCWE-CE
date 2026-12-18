using System.Text.Json.Serialization;

namespace NCWE.Core.Animation;

[JsonConverter(typeof(JsonStringEnumConverter<AnimSourceKind>))]
public enum AnimSourceKind
{
	File,
	Game,
	Empty
}
