using System.Text.Json;
using System.Text.Json.Serialization;

namespace NCWE.Collab;

public static class CollabProtocol
{
	public const int Version = 1;

	public const string Subprotocol = "ncwe-collab.v1";

	public const string DefaultService = "https://collab.open77.dev/";

	public const int MaxMessageBytes = 1048576;

	public const int MaxOpBytes = 524288;

	public const int MaxPresenceBytes = 8192;

	public const int MaxChatLength = 2000;

	public const int MaxLockIds = 256;

	public const int MaxClientOpIdLength = 64;

	public static readonly JsonSerializerOptions Json = CreateJson();

	private static JsonSerializerOptions CreateJson()
	{
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
		jsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
		jsonSerializerOptions.AllowOutOfOrderMetadataProperties = true;
		jsonSerializerOptions.MakeReadOnly(populateMissingResolver: true);
		return jsonSerializerOptions;
	}
}
