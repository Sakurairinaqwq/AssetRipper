using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Import.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Platforms;
using AssetRipper.Processing;

namespace AssetRipper.Export.UnityProjects.Project;

public class StreamingAssetsPostExporter : IPostExporter
{
	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		PlatformGameStructure? platform = gameData.PlatformStructure;
		if (platform is null)
		{
			return;
		}

		if (settings.ImportSettings.StreamingAssetsMode == StreamingAssetsMode.Ignore)
		{
			return;
		}

		string? inputDirectory = platform.StreamingAssetsPath;
		if (!string.IsNullOrEmpty(inputDirectory) && platform.FileSystem.Directory.Exists(inputDirectory))
		{
			if (HasSourceReparsePoint(platform.FileSystem, inputDirectory, inputDirectory))
			{
				Logger.Warning(LogCategory.Export, "Skipping StreamingAssets copy because the source directory is a reparse point.");
				return;
			}

			Logger.Info(LogCategory.Export, "Copying streaming assets...");
			string outputDirectory = fileSystem.Path.Join(settings.AssetsPath, "StreamingAssets");
			if (!PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, outputDirectory, "StreamingAssets"))
			{
				return;
			}

			string? excludedOutputDirectory = null;
			if (ReferenceEquals(platform.FileSystem, fileSystem)
				&& PostExporterPathGuard.IsWithinDirectory(platform.FileSystem, inputDirectory, outputDirectory))
			{
				string relativeOutputPath = platform.FileSystem.Path.GetRelativePath(inputDirectory, outputDirectory);
				if (relativeOutputPath is "." or "")
				{
					Logger.Warning(LogCategory.Export, "Skipping StreamingAssets copy because the output directory is the source directory.");
					return;
				}

				// WebGL uses the build root as its StreamingAssets directory. If the
				// project is exported into that same root, exclude its generated project
				// subtree so recursive enumeration cannot copy its own output.
				excludedOutputDirectory = platform.FileSystem.Path.GetFullPath(outputDirectory);
			}

			fileSystem.Directory.Create(outputDirectory);

			foreach (string directory in EnumerateDirectories(platform.FileSystem, inputDirectory, excludedOutputDirectory))
			{
				string relativePath = platform.FileSystem.Path.GetRelativePath(inputDirectory, directory);
				string outputPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(outputDirectory, relativePath));
				if (!PostExporterPathGuard.IsWithinDirectory(fileSystem, outputDirectory, outputPath)
					|| !PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, outputPath, "a StreamingAssets directory"))
				{
					continue;
				}

				fileSystem.Directory.Create(outputPath);
			}

			foreach (string file in EnumerateFiles(platform.FileSystem, inputDirectory, excludedOutputDirectory))
			{
				string relativePath = platform.FileSystem.Path.GetRelativePath(inputDirectory, file);
				string newFile = fileSystem.Path.GetFullPath(fileSystem.Path.Join(outputDirectory, relativePath));
				if (!PostExporterPathGuard.IsWithinDirectory(fileSystem, outputDirectory, newFile)
					|| !PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, newFile, "a StreamingAssets file"))
				{
					continue;
				}

				string temporaryFile = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, newFile);
				bool committed = false;
				try
				{
					using (Stream readStream = platform.FileSystem.File.OpenRead(file))
					using (Stream writeStream = fileSystem.File.Create(temporaryFile))
					{
						long? expectedByteCount = null;
						if (readStream.CanSeek)
						{
							readStream.Position = 0;
							expectedByteCount = readStream.Length - readStream.Position;
						}

						byte[] buffer = new byte[81920];
						long copiedByteCount = 0;
						int bytesRead;
						while ((bytesRead = readStream.Read(buffer, 0, buffer.Length)) > 0)
						{
							writeStream.Write(buffer, 0, bytesRead);
							copiedByteCount += bytesRead;
						}

						if (expectedByteCount is long expected && copiedByteCount < expected)
						{
							throw new EndOfStreamException($"Streaming asset '{file}' ended after {copiedByteCount} bytes, but reported {expected} bytes remaining.");
						}
					}

					fileSystem.File.Move(temporaryFile, newFile, overwrite: true);
					committed = true;
				}
				finally
				{
					if (!committed)
					{
						AtomicExportFile.TryDelete(fileSystem, temporaryFile);
					}
				}
			}
		}
	}

	private static IEnumerable<string> EnumerateDirectories(FileSystem fileSystem, string rootDirectory, string? excludedDirectory)
	{
		Stack<string> pendingDirectories = new();
		pendingDirectories.Push(rootDirectory);
		while (pendingDirectories.Count > 0)
		{
			string currentDirectory = pendingDirectories.Pop();
			foreach (string directory in fileSystem.Directory.EnumerateDirectories(currentDirectory, "*", SearchOption.TopDirectoryOnly))
			{
				if (HasSourceReparsePoint(fileSystem, rootDirectory, directory)
					|| IsExcluded(fileSystem, rootDirectory, excludedDirectory, directory))
				{
					continue;
				}

				pendingDirectories.Push(directory);
				yield return directory;
			}
		}
	}

	private static IEnumerable<string> EnumerateFiles(FileSystem fileSystem, string rootDirectory, string? excludedDirectory)
	{
		Stack<string> pendingDirectories = new();
		pendingDirectories.Push(rootDirectory);
		while (pendingDirectories.Count > 0)
		{
			string currentDirectory = pendingDirectories.Pop();
			foreach (string directory in fileSystem.Directory.EnumerateDirectories(currentDirectory, "*", SearchOption.TopDirectoryOnly))
			{
				if (!HasSourceReparsePoint(fileSystem, rootDirectory, directory)
					&& !IsExcluded(fileSystem, rootDirectory, excludedDirectory, directory))
				{
					pendingDirectories.Push(directory);
				}
			}

			foreach (string file in fileSystem.Directory.EnumerateFiles(currentDirectory, "*", SearchOption.TopDirectoryOnly))
			{
				if (!HasSourceReparsePoint(fileSystem, rootDirectory, file)
					&& !IsExcluded(fileSystem, rootDirectory, excludedDirectory, file))
				{
					yield return file;
				}
			}
		}
	}

	private static bool IsExcluded(FileSystem fileSystem, string rootDirectory, string? excludedDirectory, string path)
	{
		if (excludedDirectory is null)
		{
			return false;
		}

		string fullPath = fileSystem.Path.GetFullPath(path);
		return PostExporterPathGuard.IsWithinDirectory(fileSystem, excludedDirectory, fullPath)
			|| (!string.Equals(fullPath, fileSystem.Path.GetFullPath(rootDirectory), StringComparison.Ordinal)
				&& PostExporterPathGuard.IsWithinDirectory(fileSystem, fullPath, excludedDirectory));
	}

	private static bool HasSourceReparsePoint(FileSystem fileSystem, string rootDirectory, string path)
	{
		string fullPath = fileSystem.Path.GetFullPath(path);
		string pathRoot = GetPathRoot(fileSystem, fullPath);
		return fileSystem.Directory.HasReparsePointInPath(pathRoot, fullPath);
	}

	private static string GetPathRoot(FileSystem fileSystem, string fullPath)
	{
		string pathRoot = fullPath;
		while (true)
		{
			string? parentPath = fileSystem.Path.GetDirectoryName(pathRoot);
			if (string.IsNullOrEmpty(parentPath) || string.Equals(parentPath, pathRoot, StringComparison.Ordinal))
			{
				return pathRoot;
			}
			pathRoot = parentPath;
		}
	}
}
