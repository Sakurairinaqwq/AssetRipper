using AssetRipper.Export.Configuration;
using AssetRipper.Import.Logging;

namespace AssetRipper.Export.UnityProjects.Project;

internal static class PostExporterPathGuard
{
	public static bool IsSafeOutputPath(FileSystem fileSystem, FullConfiguration settings, string outputPath, string description)
	{
		string exportRootPath = fileSystem.Path.GetFullPath(settings.ExportRootPath);
		string fullOutputPath = fileSystem.Path.GetFullPath(outputPath);
		if (!IsWithinDirectory(fileSystem, exportRootPath, fullOutputPath)
			|| fileSystem.Directory.HasReparsePointInPath(exportRootPath, fullOutputPath))
		{
			Logger.Warning(LogCategory.Export, $"Skipping {description} because its output path contains a reparse point or is outside the export directory.");
			return false;
		}

		return true;
	}

	public static bool IsWithinDirectory(FileSystem fileSystem, string directoryPath, string targetPath)
	{
		string fullDirectoryPath = fileSystem.Path.GetFullPath(directoryPath);
		string fullTargetPath = fileSystem.Path.GetFullPath(targetPath);
		string relativePath = fileSystem.Path.GetRelativePath(fullDirectoryPath, fullTargetPath);
		return !fileSystem.Path.IsPathRooted(relativePath)
			&& relativePath != ".."
			&& !relativePath.StartsWith("../", StringComparison.Ordinal)
			&& !relativePath.StartsWith("..\\", StringComparison.Ordinal);
	}
}
