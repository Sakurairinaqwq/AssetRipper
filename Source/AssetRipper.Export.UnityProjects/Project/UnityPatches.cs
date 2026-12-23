using System.Text;
using AssetRipper.Import.Logging;

namespace AssetRipper.Export.UnityProjects.Project;

public static class UnityPatches
{
	private const string RelativePathToPatchesDirectory = "Assets/Editor/AssetRipperPatches/";

	/// <summary>
	/// For some asset types, the complete recovery must be assisted by scripts that run in the Unity Editor.
	/// This method copies a script file from a <see cref="string"/> to the exported project.
	/// </summary>
	/// <param name="text">The text of the patch</param>
	/// <param name="name">The name of the patch</param>
	/// <param name="exportDirectoryPath">The path of the exported project</param>
	public static void ApplyPatchFromText(string text, string name, string exportDirectoryPath, FileSystem fileSystem)
	{
		string exportRoot = fileSystem.Path.GetFullPath(exportDirectoryPath);
		string safeName = name.Replace('/', '_').Replace('\\', '_');
		safeName = FileSystem.FixInvalidFileNameCharacters(safeName).Trim().TrimEnd('.', ' ');
		if (string.IsNullOrEmpty(safeName))
		{
			safeName = "Patch";
		}
		string patchFileName = $"{safeName}.cs";
		string patchDirectoryPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(exportRoot, RelativePathToPatchesDirectory));
		string patchFilePath = fileSystem.Path.Join(patchDirectoryPath, patchFileName);
		if (!IsSafePath(fileSystem, exportRoot, patchDirectoryPath)
			|| !IsSafePath(fileSystem, exportRoot, patchFilePath))
		{
			Logger.Warning(LogCategory.Export, $"Skipping Unity patch '{name}' because its output path is unsafe.");
			return;
		}
		if (fileSystem.File.Exists(patchFilePath))
		{
			return;
		}

		fileSystem.Directory.Create(patchDirectoryPath);
		fileSystem.File.WriteAllBytes(patchFilePath, Encoding.UTF8.GetBytes(text));
	}

	private static bool IsSafePath(FileSystem fileSystem, string exportRoot, string path)
	{
		return PostExporterPathGuard.IsWithinDirectory(fileSystem, exportRoot, path)
			&& !fileSystem.Directory.HasReparsePointInPath(exportRoot, path);
	}
}
