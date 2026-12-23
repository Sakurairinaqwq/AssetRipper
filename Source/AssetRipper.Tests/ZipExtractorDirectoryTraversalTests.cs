using AssetRipper.Import.Structure;
using AssetRipper.IO.Files;
using SharpCompress.Common;
using System.IO.Compression;

namespace AssetRipper.Tests;

public class ZipExtractorDirectoryTraversalTests
{
	[Test]
	public async Task DirectoryEntryCannotResolveToParentOfOutput()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorDirectoryTraversalTests.").FullName;
		try
		{
			string outputDirectory = Path.Join(workspace, "output");
			Directory.CreateDirectory(outputDirectory);
			string archivePath = Path.Join(workspace, "directory-traversal.zip");
			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			{
				archive.CreateEntry("child/../../");
			}

			await Assert.ThrowsAsync<ExtractionException>(() => Task.Run(() => ZipExtractor.DecompressZipArchive(archivePath, outputDirectory, LocalFileSystem.Instance)));
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}
}
