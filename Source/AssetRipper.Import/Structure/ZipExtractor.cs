using AssetRipper.Import.Logging;
using AssetRipper.IO.Files;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;

namespace AssetRipper.Import.Structure;

internal sealed class ZipExtractor(FileSystem fileSystem) : IDisposable
{
	private readonly List<string> temporaryDirectories = [];

	private const string ZipExtension = ".zip";
	private const string ApkExtension = ".apk";
	private const string ApksExtension = ".apks";
	private const string ApkPlusExtension = ".apk+";
	private const string ObbExtension = ".obb";
	private const string XapkExtension = ".xapk";
	private const string VpkExtension = ".vpk"; //PS Vita
	private const string IpaExtension = ".ipa"; //iOS App Store Package
	private const string XapExtension = ".xap"; //Windows Phone App Package
	private const string AppxExtension = ".appx"; //Windows 8/10 App Package
	private const uint ZipNormalMagic = 0x04034B50;
	private const uint ZipEmptyMagic = 0x06054B50;
	private const uint ZipSpannedMagic = 0x08074B50;

	public List<string> Process(IEnumerable<string> paths)
	{
		List<string> result = [];
		foreach (string path in paths)
		{
			string? extension = GetFileExtension(path, fileSystem);
			bool nested = extension is ApksExtension or ApkPlusExtension or XapkExtension;
			if ((!nested && extension is not (ZipExtension or ApkExtension or ObbExtension or VpkExtension or IpaExtension or XapExtension or AppxExtension))
				|| !HasCompatibleMagic(path, fileSystem))
			{
				result.Add(path);
				continue;
			}

			string outputDirectory = fileSystem.Directory.CreateTemporary();
			temporaryDirectories.Add(outputDirectory);
			if (nested)
			{
				ExtractXapk(path, outputDirectory);
			}
			else
			{
				DecompressZipArchive(path, outputDirectory, fileSystem);
			}
			result.Add(outputDirectory);
		}
		return result;
	}

	private void ExtractXapk(string xapkFilePath, string outputDirectory)
	{
		string intermediateDirectory = fileSystem.Directory.CreateTemporary();
		try
		{
			DecompressZipArchive(xapkFilePath, intermediateDirectory, fileSystem);
			foreach (string filePath in fileSystem.Directory.EnumerateFiles(intermediateDirectory, "*", SearchOption.AllDirectories))
			{
				if (GetFileExtension(filePath, fileSystem) == ApkExtension)
				{
					DecompressZipArchive(filePath, outputDirectory, fileSystem);
				}
			}
		}
		finally
		{
			TryDeleteTemporaryDirectory(intermediateDirectory);
		}
	}

	public void Dispose()
	{
		foreach (string directory in temporaryDirectories)
		{
			TryDeleteTemporaryDirectory(directory);
		}
		temporaryDirectories.Clear();
	}

	private void TryDeleteTemporaryDirectory(string directory)
	{
		try
		{
			if (fileSystem.Directory.Exists(directory))
			{
				fileSystem.Directory.Delete(directory);
			}
		}
		catch (Exception exception)
		{
			Logger.Warning(LogCategory.Import, $"Failed to clean up temporary extraction directory '{directory}': {exception.Message}");
		}
	}

	internal static void DecompressZipArchive(string zipFilePath, string outputDirectory, FileSystem fileSystem)
	{
		Logger.Info(LogCategory.Import, $"Decompressing files...{Environment.NewLine}\tFrom: {zipFilePath}{Environment.NewLine}\tTo: {outputDirectory}");
		using Stream stream = fileSystem.File.OpenRead(zipFilePath);
		using IArchive archive = ZipArchive.OpenArchive(stream);
		foreach (IArchiveEntry entry in archive.Entries)
		{
			WriteEntryToDirectory(entry, outputDirectory, fileSystem);
		}
	}

	private static void WriteEntryToDirectory(IArchiveEntry entry, string outputDirectory, FileSystem fileSystem)
	{
		string filePath;
		string fullOutputDirectory = fileSystem.Path.GetFullPath(outputDirectory);

		if (!fileSystem.Directory.Exists(fullOutputDirectory))
		{
			throw new ExtractionException($"Directory does not exist to extract to: {fullOutputDirectory}");
		}

		string fileName = fileSystem.Path.GetFileName(entry.Key ?? throw new NullReferenceException("Entry Key is null")) ?? throw new NullReferenceException("File is null");
		fileName = FileSystem.FixInvalidFileNameCharacters(fileName);

		string directory = fileSystem.Path.GetDirectoryName(entry.Key ?? throw new NullReferenceException("Entry Key is null")) ?? throw new NullReferenceException("Directory is null");
		string fullDirectory = fileSystem.Path.GetFullPath(fileSystem.Path.Join(fullOutputDirectory, directory));
		if (!IsPathWithinDirectory(fileSystem, fullOutputDirectory, fullDirectory))
		{
			throw new ExtractionException("Entry is trying to create a directory outside of the destination directory.");
		}

		if (!fileSystem.Directory.Exists(fullDirectory))
		{
			fileSystem.Directory.Create(fullDirectory);
		}
		// Archive entries can normalize to the same platform filename. Preserve every
		// payload by allocating a deterministic unique name instead of truncating an
		// earlier entry through File.Create.
		if (!entry.IsDirectory)
		{
			fileName = fileSystem.GetUniqueName(fullDirectory, fileName, FileSystem.MaxFileNameLength);
		}
		filePath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(fullDirectory, fileName));
		if (!IsPathWithinDirectory(fileSystem, fullOutputDirectory, filePath))
		{
			throw new ExtractionException("Entry is trying to create a file or directory outside of the destination directory.");
		}

		if (!entry.IsDirectory)
		{
			using Stream stream = fileSystem.File.Create(filePath);
			entry.WriteTo(stream);
		}
		else if (!fileSystem.Directory.Exists(filePath))
		{
			fileSystem.Directory.Create(filePath);
		}
	}

	private static bool IsPathWithinDirectory(FileSystem fileSystem, string directory, string path)
	{
		string relativePath = fileSystem.Path.GetRelativePath(directory, path);
		return !fileSystem.Path.IsPathRooted(relativePath)
			&& relativePath != ".."
			&& !relativePath.StartsWith("../", StringComparison.Ordinal)
			&& !relativePath.StartsWith("..\\", StringComparison.Ordinal);
	}

	private static string? GetFileExtension(string path, FileSystem fileSystem)
	{
		if (fileSystem.File.Exists(path))
		{
			return fileSystem.Path.GetExtension(path).ToLowerInvariant();
		}
		else
		{
			return null;
		}
	}

	private static bool HasCompatibleMagic(string path, FileSystem fileSystem)
	{
		uint magic = GetMagicNumber(path, fileSystem);
		return magic == ZipNormalMagic || magic == ZipEmptyMagic || magic == ZipSpannedMagic;
	}

	private static uint GetMagicNumber(string path, FileSystem fileSystem)
	{
		using Stream stream = fileSystem.File.OpenRead(path);
		return new BinaryReader(stream).ReadUInt32();
	}
}
