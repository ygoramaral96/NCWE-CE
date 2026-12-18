namespace NCWE.Collab;

public sealed record BeginVersionResponse(CloudVersionInfo Version, UploadInstructions Upload);
