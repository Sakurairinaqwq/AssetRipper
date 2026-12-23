namespace AssetRipper.Processing;

internal static class OriginalPathHelper
{
	private const string DirectorySeparator = "/";
	private const string AssetsDirectory = AssetsKeyword + DirectorySeparator;
	private const string PackagesDirectory = "Packages" + DirectorySeparator;
	private const string AssetsKeyword = "Assets";

	internal static string EnsurePathNotRooted(string assetPath)
	{
		assetPath = assetPath.Replace('\\', '/');
		if (IsRootedPath(assetPath))
		{
			string[] splitPath = assetPath.Split('/');
			for (int i = 0; i < splitPath.Length; i++)
			{
				string pathSection = splitPath[i];
				if (string.Equals(pathSection, AssetsKeyword, StringComparison.OrdinalIgnoreCase)
					|| string.Equals(pathSection, "Packages", StringComparison.OrdinalIgnoreCase))
				{
					return string.Join(DirectorySeparator, new ReadOnlySpan<string?>(splitPath, i, splitPath.Length - i));
				}
			}
			return string.Empty;
		}
		else
		{
			return assetPath;
		}
	}

	internal static bool IsRootedPath(string assetPath)
	{
		return Path.IsPathRooted(assetPath)
			|| assetPath.StartsWith("//", StringComparison.Ordinal)
			|| (assetPath.Length >= 3
				&& char.IsAsciiLetter(assetPath[0])
				&& assetPath[1] == ':'
				&& assetPath[2] == '/');
	}

	internal static string EnsureStartsWithAssets(string assetPath)
	{
		if (assetPath.StartsWith(AssetsDirectory, StringComparison.Ordinal))
		{
			return assetPath;
		}
		else if (assetPath.StartsWith(AssetsDirectory, StringComparison.OrdinalIgnoreCase))
		{
			return $"{AssetsDirectory}{assetPath.AsSpan(AssetsDirectory.Length)}";
		}
		else if (assetPath.StartsWith(PackagesDirectory, StringComparison.Ordinal))
		{
			return assetPath;
		}
		else if (assetPath.StartsWith(PackagesDirectory, StringComparison.OrdinalIgnoreCase))
		{
			return $"{PackagesDirectory}{assetPath.AsSpan(PackagesDirectory.Length)}";
		}
		else
		{
			return AssetsDirectory + assetPath;
		}
	}
}
