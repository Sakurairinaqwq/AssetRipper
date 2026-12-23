namespace AssetRipper.GUI.Web;

internal static class ExportDirectoryValidator
{
	public static bool IsValid(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return false;
		}

		string fullPath;
		try
		{
			fullPath = Path.GetFullPath(path);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
		{
			return false;
		}

		string normalizedPath = Path.TrimEndingDirectorySeparator(fullPath);
		string? root = Path.GetPathRoot(normalizedPath);
		if (root is not null
			&& string.Equals(normalizedPath, Path.TrimEndingDirectorySeparator(root), PathComparison))
		{
			return false;
		}

		string directoryName = Path.GetFileName(normalizedPath);
		return !directoryName.Equals("Desktop", PathComparison)
			&& !directoryName.Equals("Documents", PathComparison)
			&& !directoryName.Equals("Downloads", PathComparison);
	}

	private static StringComparison PathComparison => OperatingSystem.IsWindows()
		? StringComparison.OrdinalIgnoreCase
		: StringComparison.Ordinal;
}
