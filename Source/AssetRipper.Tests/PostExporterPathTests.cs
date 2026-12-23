using AssetRipper.Assets;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Serialized;
using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Export.UnityProjects.Scripts;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Configuration;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Import.Structure.Platforms;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class PostExporterPathTests
{
	[Test]
	public async Task ProjectVersionPostExporterSkipsReparsePointOutput()
	{
		FullConfiguration settings = CreateSettings();
		ReparsePointTestFileSystem fileSystem = new((_, targetPath) => targetPath.EndsWith("ProjectVersion.txt", StringComparison.Ordinal));

		new ProjectVersionPostExporter().DoPostExport(null!, settings, fileSystem);

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.File.Exists(fileSystem.Path.Join(settings.ProjectSettingsPath, "ProjectVersion.txt"))).IsFalse();
	}

	[Test]
	public async Task ProjectVersionPostExporterPreservesExistingFileWhenWriteFails()
	{
		FullConfiguration settings = CreateSettings();
		VirtualFileSystem storage = new();
		storage.Directory.Create(settings.ProjectSettingsPath);
		string path = storage.Path.Join(settings.ProjectSettingsPath, "ProjectVersion.txt");
		byte[] original = System.Text.Encoding.UTF8.GetBytes("existing project version");
		storage.File.WriteAllBytes(path, original);
		ThrowingTemporaryFileSystem fileSystem = new(storage);

		await Assert.That(() => new ProjectVersionPostExporter().DoPostExport(null!, settings, fileSystem)).Throws<IOException>();
		await Assert.That(storage.File.ReadAllBytes(path).SequenceEqual(original)).IsTrue();
		await Assert.That(storage.Directory.GetFiles(settings.ProjectSettingsPath, "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task PackageManifestPostExporterSkipsReparsePointOutput()
	{
		FullConfiguration settings = CreateSettings();
		ReparsePointTestFileSystem fileSystem = new((_, targetPath) => targetPath.EndsWith("manifest.json", StringComparison.Ordinal));

		new PackageManifestPostExporter().DoPostExport(null!, settings, fileSystem);

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.File.Exists(fileSystem.Path.Join(settings.ProjectRootPath, "Packages", "manifest.json"))).IsFalse();
	}

	[Test]
	public async Task PackageManifestPostExporterPreservesExistingFileWhenWriteFails()
	{
		FullConfiguration settings = CreateSettings();
		VirtualFileSystem storage = new();
		string packagesDirectory = storage.Path.Join(settings.ProjectRootPath, "Packages");
		storage.Directory.Create(packagesDirectory);
		string path = storage.Path.Join(packagesDirectory, "manifest.json");
		byte[] original = System.Text.Encoding.UTF8.GetBytes("{ \"keep\": true }");
		storage.File.WriteAllBytes(path, original);
		ThrowingTemporaryFileSystem fileSystem = new(storage);

		await Assert.That(() => new PackageManifestPostExporter().DoPostExport(null!, settings, fileSystem)).Throws<IOException>();
		await Assert.That(storage.File.ReadAllBytes(path).SequenceEqual(original)).IsTrue();
		await Assert.That(storage.Directory.GetFiles(packagesDirectory, "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task StreamingAssetsPostExporterCopiesSafeFilesAndSkipsReparsePointChildren()
	{
		FullConfiguration settings = CreateSettings();
		settings.ImportSettings.StreamingAssetsMode = StreamingAssetsMode.Extract;
		const string sourceDirectory = "/game/StreamingAssets";
		VirtualFileSystem sourceFileSystem = new();
		sourceFileSystem.Directory.Create(sourceDirectory);
		sourceFileSystem.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "safe.bin"), [1, 2, 3]);
		sourceFileSystem.Directory.Create(sourceFileSystem.Path.Join(sourceDirectory, "linked"));
		sourceFileSystem.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "linked", "outside.bin"), [4, 5, 6]);

		TestPlatformGameStructure platform = new(sourceFileSystem, sourceDirectory);
		GameData gameData = CreateGameData(platform);
		ReparsePointTestFileSystem outputFileSystem = new((_, targetPath) => targetPath.Contains("/StreamingAssets/linked", StringComparison.Ordinal));

		new StreamingAssetsPostExporter().DoPostExport(gameData, settings, outputFileSystem);

		string safeOutputPath = outputFileSystem.Path.Join(settings.AssetsPath, "StreamingAssets", "safe.bin");
		string linkedOutputPath = outputFileSystem.Path.Join(settings.AssetsPath, "StreamingAssets", "linked", "outside.bin");
		byte[] actualSafeBytes = outputFileSystem.File.ReadAllBytes(safeOutputPath);
		await Assert.That(actualSafeBytes.SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();
		await Assert.That(outputFileSystem.File.Exists(linkedOutputPath)).IsFalse();
	}

	[Test]
	public async Task StreamingAssetsPostExporterSkipsSourceReparsePointFilesAndDirectories()
	{
		FullConfiguration settings = CreateSettings();
		settings.ImportSettings.StreamingAssetsMode = StreamingAssetsMode.Extract;
		const string sourceDirectory = "/game/StreamingAssets";
		ReparsePointTestFileSystem sourceFileSystem = new((_, target) =>
			target.Contains("/linked", StringComparison.Ordinal) || target.EndsWith("linked-file.bin", StringComparison.Ordinal));
		sourceFileSystem.Storage.Directory.Create(sourceDirectory);
		sourceFileSystem.Storage.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "safe.bin"), [1, 2, 3]);
		sourceFileSystem.Storage.Directory.Create(sourceFileSystem.Path.Join(sourceDirectory, "linked"));
		sourceFileSystem.Storage.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "linked", "outside.bin"), [4, 5, 6]);
		sourceFileSystem.Storage.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "linked-file.bin"), [7, 8, 9]);

		TestPlatformGameStructure platform = new(sourceFileSystem, sourceDirectory);
		GameData gameData = CreateGameData(platform);
		VirtualFileSystem outputFileSystem = new();

		new StreamingAssetsPostExporter().DoPostExport(gameData, settings, outputFileSystem);

		string outputDirectory = outputFileSystem.Path.Join(settings.AssetsPath, "StreamingAssets");
		string safeOutputPath = outputFileSystem.Path.Join(outputDirectory, "safe.bin");
		string linkedOutputPath = outputFileSystem.Path.Join(outputDirectory, "linked", "outside.bin");
		string linkedFileOutputPath = outputFileSystem.Path.Join(outputDirectory, "linked-file.bin");
		await Assert.That(outputFileSystem.File.Exists(safeOutputPath)).IsTrue();
		await Assert.That(outputFileSystem.File.Exists(linkedOutputPath)).IsFalse();
		await Assert.That(outputFileSystem.File.Exists(linkedFileOutputPath)).IsFalse();
	}

	[Test]
	public async Task StreamingAssetsPostExporterSkipsSourceReparsePointRoot()
	{
		FullConfiguration settings = CreateSettings();
		settings.ImportSettings.StreamingAssetsMode = StreamingAssetsMode.Extract;
		const string sourceDirectory = "/game/StreamingAssets";
		ReparsePointTestFileSystem sourceFileSystem = new((_, target) =>
			string.Equals(target, sourceDirectory, StringComparison.Ordinal));
		sourceFileSystem.Storage.Directory.Create(sourceDirectory);
		sourceFileSystem.Storage.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "safe.bin"), [1, 2, 3]);
		TestPlatformGameStructure platform = new(sourceFileSystem, sourceDirectory);
		GameData gameData = CreateGameData(platform);
		VirtualFileSystem outputFileSystem = new();

		new StreamingAssetsPostExporter().DoPostExport(gameData, settings, outputFileSystem);

		string outputDirectory = outputFileSystem.Path.Join(settings.AssetsPath, "StreamingAssets");
		await Assert.That(outputFileSystem.Directory.Exists(outputDirectory)).IsFalse();
	}

	[Test]
	public async Task StreamingAssetsPostExporterPreservesExistingTargetWhenCopyFails()
	{
		FullConfiguration settings = CreateSettings();
		settings.ImportSettings.StreamingAssetsMode = StreamingAssetsMode.Extract;
		const string sourceDirectory = "/game/StreamingAssets";
		VirtualFileSystem sourceFileSystem = new();
		sourceFileSystem.Directory.Create(sourceDirectory);
		sourceFileSystem.File.WriteAllBytes(sourceFileSystem.Path.Join(sourceDirectory, "safe.bin"), [1, 2, 3]);
		TestPlatformGameStructure platform = new(sourceFileSystem, sourceDirectory);
		GameData gameData = CreateGameData(platform);

		VirtualFileSystem storage = new();
		string outputDirectory = storage.Path.Join(settings.AssetsPath, "StreamingAssets");
		storage.Directory.Create(outputDirectory);
		string outputPath = storage.Path.Join(outputDirectory, "safe.bin");
		storage.File.WriteAllBytes(outputPath, [91, 92, 93]);
		ThrowingTemporaryFileSystem fileSystem = new(storage, failTemporaryDelete: true);
		IOException? copyException = null;
		try
		{
			new StreamingAssetsPostExporter().DoPostExport(gameData, settings, fileSystem);
		}
		catch (IOException exception)
		{
			copyException = exception;
		}

		await Assert.That(copyException?.Message).IsEqualTo("Simulated streaming asset write failure.");
		await Assert.That(storage.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 91, 92, 93 })).IsTrue();
		await Assert.That(storage.Directory.GetFiles(outputDirectory, "*.tmp", SearchOption.TopDirectoryOnly).Length).IsEqualTo(1);
	}

	[Test]
	public async Task StreamingAssetsPostExporterRejectsPrematureEndAndPreservesExistingTarget()
	{
		FullConfiguration settings = CreateSettings();
		settings.ImportSettings.StreamingAssetsMode = StreamingAssetsMode.Extract;
		const string sourceDirectory = "/game/StreamingAssets";
		ShortReadFileSystem sourceFileSystem = new(sourceDirectory, "safe.bin", [1, 2, 3], 2);
		TestPlatformGameStructure platform = new(sourceFileSystem, sourceDirectory);
		GameData gameData = CreateGameData(platform);

		VirtualFileSystem storage = new();
		string outputDirectory = storage.Path.Join(settings.AssetsPath, "StreamingAssets");
		storage.Directory.Create(outputDirectory);
		string outputPath = storage.Path.Join(outputDirectory, "safe.bin");
		storage.File.WriteAllBytes(outputPath, [91, 92, 93]);

		await Assert.That(() => new StreamingAssetsPostExporter().DoPostExport(gameData, settings, storage)).Throws<EndOfStreamException>();
		await Assert.That(storage.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 91, 92, 93 })).IsTrue();
		await Assert.That(storage.Directory.GetFiles(outputDirectory, "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task StreamingAssetsPostExporterDoesNotCopyItsOutputSubtreeFromWebGlRoot()
	{
		FullConfiguration settings = CreateSettings();
		settings.ExportRootPath = "/webgl";
		settings.ImportSettings.StreamingAssetsMode = StreamingAssetsMode.Extract;
		const string sourceDirectory = "/webgl";
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create(sourceDirectory);
		fileSystem.File.WriteAllBytes(fileSystem.Path.Join(sourceDirectory, "index.html"), [1, 2, 3]);
		fileSystem.Directory.Create(fileSystem.Path.Join(sourceDirectory, "Build"));
		fileSystem.File.WriteAllBytes(fileSystem.Path.Join(sourceDirectory, "Build", "game.data"), [4, 5, 6]);

		TestPlatformGameStructure platform = new(fileSystem, sourceDirectory);
		GameData gameData = CreateGameData(platform);

		new StreamingAssetsPostExporter().DoPostExport(gameData, settings, fileSystem);

		string outputDirectory = fileSystem.Path.Join(settings.AssetsPath, "StreamingAssets");
		string[] outputFiles = fileSystem.Directory.GetFiles(outputDirectory, "*", SearchOption.AllDirectories);
		await Assert.That(fileSystem.File.ReadAllBytes(fileSystem.Path.Join(outputDirectory, "index.html")).AsSpan().SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes(fileSystem.Path.Join(outputDirectory, "Build", "game.data")).AsSpan().SequenceEqual(new byte[] { 4, 5, 6 })).IsTrue();
		await Assert.That(outputFiles.Length).IsEqualTo(2);
	}

	[Test]
	public async Task DllPostExporterSkipsReparsePointOutputDirectory()
	{
		FullConfiguration settings = CreateSettings();
		BaseManager assemblyManager = new(_ => { });
		assemblyManager.Add(AssemblyDefinition.FromFile(typeof(PostExporterPathTests).Assembly.Location, new ModuleReaderParameters(), createRuntimeContext: false));
		GameData gameData = CreateGameData(null, assemblyManager);
		ReparsePointTestFileSystem fileSystem = new((_, targetPath) => targetPath.Contains("GameAssemblies", StringComparison.Ordinal));

		new DllPostExporter().DoPostExport(gameData, settings, fileSystem);

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.Directory.Exists(fileSystem.Path.Join(settings.AuxiliaryFilesPath, "GameAssemblies"))).IsFalse();
	}

	[Test]
	public async Task DllFileNamesAreSanitizedAndUnique()
	{
		VirtualFileSystem fileSystem = new();
		const string outputDirectory = "/output/AuxiliaryFiles/GameAssemblies";
		fileSystem.Directory.Create(outputDirectory);
		const string maliciousName = "../../outside\\escape.dll";

		string firstName = ScriptExportCollectionBase.GetUniqueAssemblyFileName(fileSystem, outputDirectory, maliciousName);
		fileSystem.File.Create(fileSystem.Path.Join(outputDirectory, firstName)).Dispose();
		string secondName = ScriptExportCollectionBase.GetUniqueAssemblyFileName(fileSystem, outputDirectory, maliciousName);

		await Assert.That(firstName.Contains('/') || firstName.Contains('\\')).IsFalse();
		await Assert.That(secondName).IsNotEqualTo(firstName);
		await Assert.That(secondName.Contains('/') || secondName.Contains('\\')).IsFalse();
		await Assert.That(fileSystem.File.Exists("/output/outside\\escape.dll")).IsFalse();
	}

	private sealed class ThrowingTemporaryFileSystem(VirtualFileSystem storage, bool failTemporaryDelete = false) : FileSystem
	{
		public override FileImplementation File { get; } = new ThrowingTemporaryFileImplementation(storage, failTemporaryDelete);
		public override DirectoryImplementation Directory => storage.Directory;
		public override PathImplementation Path => storage.Path;
		public override string TemporaryDirectory { get => storage.TemporaryDirectory; set => storage.TemporaryDirectory = value; }

		private sealed class ThrowingTemporaryFileImplementation(VirtualFileSystem storage, bool failTemporaryDelete) : FileImplementation(null!)
		{
			public override Stream Create(string path) => path.EndsWith(".tmp", StringComparison.Ordinal)
				? new ThrowingWriteStream(storage.File.Create(path))
				: storage.File.Create(path);
			public override void Move(string sourcePath, string destinationPath, bool overwrite) => storage.File.Move(sourcePath, destinationPath, overwrite);
			public override void Delete(string path)
			{
				if (failTemporaryDelete && path.EndsWith(".tmp", StringComparison.Ordinal))
				{
					throw new IOException("Simulated temporary cleanup failure.");
				}
				storage.File.Delete(path);
			}
			public override bool Exists(string path) => storage.File.Exists(path);
		}

		private sealed class ThrowingWriteStream(Stream inner) : Stream
		{
			public override bool CanRead => false;
			public override bool CanSeek => false;
			public override bool CanWrite => true;
			public override long Length => inner.Length;
			public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
			public override void Flush() => inner.Flush();
			public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
			public override void SetLength(long value) => throw new NotSupportedException();
			public override void Write(byte[] buffer, int offset, int count)
			{
				if (count > 0)
				{
					inner.Write(buffer, offset, 1);
				}
				throw new IOException("Simulated streaming asset write failure.");
			}
			protected override void Dispose(bool disposing)
			{
				if (disposing)
				{
					inner.Dispose();
				}
				base.Dispose(disposing);
			}
		}
	}

	private static FullConfiguration CreateSettings()
	{
		FullConfiguration settings = new()
		{
			ExportRootPath = "/output",
		};
		settings.SetProjectSettings(UnityVersion.V_2022);
		return settings;
	}

	private static GameData CreateGameData(PlatformGameStructure? platform, IAssemblyManager? assemblyManager = null)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		return new((GameBundle)collection.Bundle, collection.Version, assemblyManager ?? new BaseManager(_ => { }), platform);
	}

	private sealed class TestPlatformGameStructure : PlatformGameStructure
	{
		public TestPlatformGameStructure(FileSystem fileSystem, string streamingAssetsPath) : base(fileSystem)
		{
			StreamingAssetsPath = streamingAssetsPath;
		}
	}

	private sealed class ShortReadFileSystem : FileSystem
	{
		private readonly VirtualFileSystem storage = new();
		private readonly int availableByteCount;
		public string SourceDirectory { get; }
		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => storage.Directory;
		public override PathImplementation Path => storage.Path;
		public override string TemporaryDirectory { get => storage.TemporaryDirectory; set => storage.TemporaryDirectory = value; }

		public ShortReadFileSystem(string sourceDirectory, string fileName, byte[] data, int availableByteCount)
		{
			SourceDirectory = sourceDirectory;
			this.availableByteCount = availableByteCount;
			storage.Directory.Create(sourceDirectory);
			storage.File.WriteAllBytes(storage.Path.Join(sourceDirectory, fileName), data);
			File = new ShortReadFileImplementation(this);
		}

		private sealed class ShortReadFileImplementation(ShortReadFileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new ShortReadStream(fileSystem.storage.File.ReadAllBytes(path), fileSystem.availableByteCount);
		}
	}

	private sealed class ShortReadStream(byte[] data, int availableByteCount) : Stream
	{
		private long position;
		public override bool CanRead => true;
		public override bool CanSeek => true;
		public override bool CanWrite => false;
		public override long Length => data.Length;
		public override long Position
		{
			get => position;
			set => position = value >= 0 && value <= Length ? value : throw new ArgumentOutOfRangeException(nameof(value));
		}

		public override int Read(byte[] buffer, int offset, int count)
		{
			ArgumentNullException.ThrowIfNull(buffer);
			if (position >= availableByteCount || position >= data.Length)
			{
				return 0;
			}

			int bytesRead = Math.Min(count, Math.Min(availableByteCount - (int)position, data.Length - (int)position));
			Array.Copy(data, (int)position, buffer, offset, bytesRead);
			position += bytesRead;
			return bytesRead;
		}

		public override long Seek(long offset, SeekOrigin origin)
		{
			long newPosition = origin switch
			{
				SeekOrigin.Begin => offset,
				SeekOrigin.Current => position + offset,
				SeekOrigin.End => Length + offset,
				_ => throw new ArgumentOutOfRangeException(nameof(origin)),
			};
			Position = newPosition;
			return newPosition;
		}

		public override void Flush() { }
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
