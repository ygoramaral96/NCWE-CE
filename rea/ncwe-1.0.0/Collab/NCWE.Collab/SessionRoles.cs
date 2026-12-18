namespace NCWE.Collab;

public static class SessionRoles
{
	public const string Owner = "owner";

	public const string Editor = "editor";

	public const string Viewer = "viewer";

	public static bool IsValidAssignable(string? role)
	{
		if (role == "editor" || role == "viewer")
		{
			return true;
		}
		return false;
	}

	public static bool CanEdit(string role)
	{
		if (role == "owner" || role == "editor")
		{
			return true;
		}
		return false;
	}
}
