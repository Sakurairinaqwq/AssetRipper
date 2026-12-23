using AssetRipper.Import.Structure;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects;
using AssetRipper.IO.Files;
using AssetRipper.Processing;
using SharpCompress.Common;
using System.IO.Compression;

namespace AssetRipper.Tests;

public class ZipExtractorTests
{
	[Test]
	[Arguments(false)]
	[Arguments(true)]
	public async Task ArchiveCannotEscapeToSiblingWithSharedDirectoryPrefix(bool createSiblingFirst)
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			string outputDirectory = Path.Join(workspace, "output");
			string siblingDirectory = Path.Join(workspace, "output-sibling");
			Directory.CreateDirectory(outputDirectory);
			if (createSiblingFirst)
			{
				Directory.CreateDirectory(siblingDirectory);
			}
			string archivePath = Path.Join(workspace, "escape.zip");
			WriteArchive(archivePath, "../output-sibling/escaped.bytes", [1, 2, 3]);

			await Assert.ThrowsAsync<ExtractionException>(() => Task.Run(() => ZipExtractor.DecompressZipArchive(archivePath, outputDirectory, LocalFileSystem.Instance)));
			await Assert.That(File.Exists(Path.Join(siblingDirectory, "escaped.bytes"))).IsFalse();
			await Assert.That(Directory.Exists(siblingDirectory)).IsEqualTo(createSiblingFirst);
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task ArchiveExtractsLegitimateNestedFile()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			string outputDirectory = Path.Join(workspace, "output");
			Directory.CreateDirectory(outputDirectory);
			string archivePath = Path.Join(workspace, "nested.zip");
			byte[] expected = [1, 2, 3];
			WriteArchive(archivePath, "nested/asset.bytes", expected);

			ZipExtractor.DecompressZipArchive(archivePath, outputDirectory, LocalFileSystem.Instance);

			byte[] actual = File.ReadAllBytes(Path.Join(outputDirectory, "nested", "asset.bytes"));
			await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task DistinctSanitizedArchiveNamesDoNotOverwriteEachOther()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			string outputDirectory = Path.Join(workspace, "output");
			Directory.CreateDirectory(outputDirectory);
			string archivePath = Path.Join(workspace, "sanitized-name-collision.zip");
			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			{
				using (Stream first = archive.CreateEntry("assets/a:b.bytes").Open())
				{
					first.Write([1]);
				}
				using (Stream second = archive.CreateEntry("assets/a,b.bytes").Open())
				{
					second.Write([2]);
				}
			}

			ZipExtractor.DecompressZipArchive(archivePath, outputDirectory, LocalFileSystem.Instance);

			string[] extractedFiles = Directory.GetFiles(Path.Join(outputDirectory, "assets"));
			await Assert.That(extractedFiles.Length).IsEqualTo(2);
			byte[][] contents = extractedFiles.Select(File.ReadAllBytes).ToArray();
			await Assert.That(contents.Any(bytes => bytes.SequenceEqual(new byte[] { 1 }))).IsTrue();
			await Assert.That(contents.Any(bytes => bytes.SequenceEqual(new byte[] { 2 }))).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task SanitizedFileNameDoesNotCollideWithExistingDirectory()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			string outputDirectory = Path.Join(workspace, "output");
			Directory.CreateDirectory(outputDirectory);
			string archivePath = Path.Join(workspace, "sanitized-file-directory-collision.zip");
			byte[] expected = [3, 4, 5];
			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			{
				archive.CreateEntry("assets/asset_.bytes/");
				using Stream file = archive.CreateEntry("assets/asset,.bytes").Open();
				file.Write(expected);
			}

			ZipExtractor.DecompressZipArchive(archivePath, outputDirectory, LocalFileSystem.Instance);

			string assetsDirectory = Path.Join(outputDirectory, "assets");
			await Assert.That(Directory.Exists(Path.Join(assetsDirectory, "asset_.bytes"))).IsTrue();
			string[] extractedFiles = Directory.GetFiles(assetsDirectory);
			await Assert.That(extractedFiles.Length).IsEqualTo(1);
			await Assert.That(Path.GetFileName(extractedFiles[0])).IsNotEqualTo("asset_.bytes");
			await Assert.That(File.ReadAllBytes(extractedFiles[0]).AsSpan().SequenceEqual(expected)).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task ApksArchiveExtractsApkStoredInNestedDirectory()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			LocalFileSystem fileSystem = new()
			{
				TemporaryDirectory = Path.Join(workspace, "temporary"),
			};
			string archivePath = Path.Join(workspace, "split-package.apks");
			byte[] expected = [4, 5, 6];
			byte[] apk = CreateArchiveBytes("assets/game.bytes", expected);
			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			using (Stream apkStream = archive.CreateEntry("splits/base-master.apk").Open())
			{
				apkStream.Write(apk);
			}

			using ZipExtractor extractor = new(fileSystem);
			string outputDirectory = extractor.Process([archivePath]).Single();
			byte[] actual = fileSystem.File.ReadAllBytes(fileSystem.Path.Join(outputDirectory, "assets", "game.bytes"));
			await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
			await Assert.That(Directory.GetDirectories(fileSystem.TemporaryDirectory)).Count().IsEqualTo(1);
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task FailedBatchReleasesEarlierArchivesWithoutDeletingUserPaths()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipBatch.").FullName;
		try
		{
			LocalFileSystem fileSystem = new() { TemporaryDirectory = Path.Join(workspace, "temporary") };
			string inputDirectory = Directory.CreateDirectory(Path.Join(fileSystem.TemporaryDirectory, "user-input")).FullName;
			string first = Path.Join(workspace, "valid.zip");
			string second = Path.Join(workspace, "invalid.zip");
			string raw = Path.Join(inputDirectory, "raw.obb");
			File.WriteAllBytes(raw, [1, 2, 3, 4]);
			WriteArchive(first, "assets/data.bytes", [1]);
			WriteArchive(second, "../outside.bytes", [2]);

			await Assert.That(() => GameStructure.Load([inputDirectory, raw, first, second], fileSystem, new())).Throws<ExtractionException>();

			await Assert.That(Directory.GetDirectories(fileSystem.TemporaryDirectory).Single()).IsEqualTo(inputDirectory);
			await Assert.That(File.Exists(raw)).IsTrue();
			await Assert.That(File.Exists(first)).IsTrue();
			await Assert.That(File.Exists(second)).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task ArchiveIsAvailableUntilImportedGameIsDisposed()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipLifetime.").FullName;
		try
		{
			LocalFileSystem fileSystem = new() { TemporaryDirectory = Path.Join(workspace, "temporary") };
			string input = Path.Join(workspace, "sample.zip");
			using (Stream sample = typeof(ZipExtractorTests).Assembly.GetManifestResourceStream("AssetRipper.Tests.Samples.arknights-2.5.04-custom-compression.unityfs")!)
			using (ZipArchive archive = ZipFile.Open(input, ZipArchiveMode.Create))
			using (Stream entry = archive.CreateEntry("sample.unityfs", CompressionLevel.NoCompression).Open())
			{
				sample.CopyTo(entry);
			}

			ExportHandler exporter = new(new FullConfiguration());
			string extracted;
			using (GameData data = exporter.Load([input], fileSystem))
			{
				await Assert.That(data.GameBundle.HasAnyAssetCollections()).IsTrue();
				extracted = Directory.GetFiles(fileSystem.TemporaryDirectory, "sample.unityfs", SearchOption.AllDirectories).Single();
				await Assert.That(File.Exists(extracted)).IsTrue();
			}
			await Assert.That(Directory.Exists(Path.GetDirectoryName(extracted))).IsFalse();
			await Assert.That(File.Exists(input)).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task FailedZipExtractionRemovesPartialTemporaryOutput()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			string temporaryDirectory = Path.Join(workspace, "temporary");
			Directory.CreateDirectory(temporaryDirectory);
			LocalFileSystem fileSystem = new() { TemporaryDirectory = temporaryDirectory };
			string archivePath = Path.Join(workspace, "partial.zip");
			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			{
				using (Stream file = archive.CreateEntry("assets/valid.bytes").Open())
				{
					file.Write([1, 2, 3]);
				}
				using (Stream file = archive.CreateEntry("../outside.bytes").Open())
				{
					file.Write([4]);
				}
			}

			await Assert.That(() => GameStructure.Load([archivePath], fileSystem, new())).Throws<ExtractionException>();
			await Assert.That(Directory.GetDirectories(temporaryDirectory).Length).IsEqualTo(0);
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task FailedNestedApkExtractionRemovesIntermediateAndPartialOutput()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			string temporaryDirectory = Path.Join(workspace, "temporary");
			Directory.CreateDirectory(temporaryDirectory);
			LocalFileSystem fileSystem = new() { TemporaryDirectory = temporaryDirectory };
			string archivePath = Path.Join(workspace, "split-package.apks");

			byte[] apkBytes;
			using (MemoryStream apkStream = new())
			{
				using (ZipArchive apk = new(apkStream, ZipArchiveMode.Create, leaveOpen: true))
				{
					using (Stream file = apk.CreateEntry("assets/valid.bytes").Open())
					{
						file.Write([1, 2, 3]);
					}
					using (Stream file = apk.CreateEntry("../outside.bytes").Open())
					{
						file.Write([4]);
					}
				}
				apkBytes = apkStream.ToArray();
			}

			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			using (Stream apk = archive.CreateEntry("splits/base-master.apk").Open())
			{
				apk.Write(apkBytes);
			}

			await Assert.That(() => GameStructure.Load([archivePath], fileSystem, new())).Throws<ExtractionException>();
			await Assert.That(Directory.GetDirectories(temporaryDirectory).Length).IsEqualTo(0);
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task UppercaseZipExtensionIsRecognized()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			LocalFileSystem fileSystem = new()
			{
				TemporaryDirectory = Path.Join(workspace, "temporary"),
			};
			string archivePath = Path.Join(workspace, "game.ZIP");
			byte[] expected = [7, 8, 9];
			WriteArchive(archivePath, "assets/game.bytes", expected);

			using ZipExtractor extractor = new(fileSystem);
			string outputDirectory = extractor.Process([archivePath]).Single();
			byte[] actual = fileSystem.File.ReadAllBytes(fileSystem.Path.Join(outputDirectory, "assets", "game.bytes"));
			await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task ApksArchiveExtractsApkWithUppercaseExtension()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ZipExtractorTests.").FullName;
		try
		{
			LocalFileSystem fileSystem = new()
			{
				TemporaryDirectory = Path.Join(workspace, "temporary"),
			};
			string archivePath = Path.Join(workspace, "split-package.APks");
			byte[] expected = [10, 11, 12];
			byte[] apk = CreateArchiveBytes("assets/game.bytes", expected);
			using (FileStream stream = File.Create(archivePath))
			using (ZipArchive archive = new(stream, ZipArchiveMode.Create))
			using (Stream apkStream = archive.CreateEntry("splits/base-master.APK").Open())
			{
				apkStream.Write(apk);
			}

			using ZipExtractor extractor = new(fileSystem);
			string outputDirectory = extractor.Process([archivePath]).Single();
			byte[] actual = fileSystem.File.ReadAllBytes(fileSystem.Path.Join(outputDirectory, "assets", "game.bytes"));
			await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	private static void WriteArchive(string path, string entryName, byte[] content)
	{
		using FileStream stream = File.Create(path);
		using ZipArchive archive = new(stream, ZipArchiveMode.Create);
		using Stream entryStream = archive.CreateEntry(entryName).Open();
		entryStream.Write(content);
	}

	private static byte[] CreateArchiveBytes(string entryName, byte[] content)
	{
		using MemoryStream stream = new();
		using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
		using (Stream entryStream = archive.CreateEntry(entryName).Open())
		{
			entryStream.Write(content);
		}
		return stream.ToArray();
	}
}
