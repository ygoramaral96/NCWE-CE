using System;

namespace NCWE.Collab;

public sealed class CollabApiException(int status, string code, string message) : Exception(message)
{
	public int Status { get; } = status;

	public string Code { get; } = code;
}
