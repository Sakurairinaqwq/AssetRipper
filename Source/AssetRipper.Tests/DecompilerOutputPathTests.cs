using AssetRipper.Export.Scripts;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using ICSharpCode.Decompiler;

namespace AssetRipper.Tests;

internal sealed class DecompilerOutputPathTests
{
	private const string ProjectRoot = "/project";
	private const string OutputRoot = "/project/Assets/Scripts/Game";

	[Test]
	public async Task ReparseDirectoryIsRejectedBeforeCreationOrCollisionDeletion()
	{
		string target = OutputRoot + "/Linked";
		TrackingFileSystem fileSystem = new((_, path) => path == target, failFirstDirectoryCreate: true);
		fileSystem.Storage.Directory.Create(OutputRoot);
		fileSystem.Storage.File.WriteAllText(target, "existing content");
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		await Assert.That(() => decompiler.CreateOutputDirectory(target)).Throws<IOException>();

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.FileDeleteCount).IsEqualTo(0);
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.Storage.File.ReadAllText(target)).IsEqualTo("existing content");
		await Assert.That(fileSystem.CheckedPaths.Single()).IsEqualTo((ProjectRoot, target));
	}

	[Test]
	[Arguments("/project/Assets/Scripts/Game/Linked")]
	[Arguments("/project/Assets/Scripts/Game/Linked/Widget.cs")]
	public async Task ReparseFileOrParentIsRejectedBeforeWriting(string reparsePath)
	{
		string target = OutputRoot + "/Linked/Widget.cs";
		TrackingFileSystem fileSystem = new((_, path) => path == reparsePath || path.StartsWith(reparsePath + "/", StringComparison.Ordinal));
		fileSystem.Storage.Directory.Create(OutputRoot + "/Linked");
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		await Assert.That(() => decompiler.WriteOutputFile(target)).Throws<IOException>();

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.Storage.File.Exists(target)).IsFalse();
		await Assert.That(fileSystem.CheckedPaths.Single()).IsEqualTo((ProjectRoot, target));
	}

	[Test]
	[Arguments("/outside/Widget.cs")]
	[Arguments("/project/Assets/Scripts/GameSibling/Widget.cs")]
	[Arguments("/project/Assets/Scripts/Game/../../outside/Widget.cs")]
	public async Task OutsidePathsAreRejectedBeforeAnyIo(string target)
	{
		TrackingFileSystem fileSystem = new();
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		await Assert.That(() => decompiler.CreateOutputDirectory(target)).Throws<IOException>();
		await Assert.That(() => decompiler.WriteOutputFile(target)).Throws<IOException>();

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.FileDeleteCount).IsEqualTo(0);
		await Assert.That(fileSystem.Storage.Count).IsEqualTo(1);
	}

	[Test]
	public async Task OutputRootOutsideProjectIsRejected()
	{
		TrackingFileSystem fileSystem = new();
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem, "/outside");

		await Assert.That(() => decompiler.CreateOutputDirectory("/outside/Namespace")).Throws<IOException>();
		await Assert.That(() => decompiler.WriteOutputFile("/outside/Widget.cs")).Throws<IOException>();

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
	}

	[Test]
	public async Task SafeNestedOutputChecksProjectRootAndPreservesContent()
	{
		TrackingFileSystem fileSystem = new();
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		decompiler.CreateOutputDirectory(OutputRoot);
		decompiler.CreateOutputDirectory(OutputRoot + "/Namespace");
		decompiler.WriteOutputFile(OutputRoot + "/Namespace/Widget.cs");

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(2);
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(1);
		await Assert.That(fileSystem.Storage.File.ReadAllText(OutputRoot + "/Namespace/Widget.cs")).IsEqualTo("recovered source");
		await Assert.That(fileSystem.CheckedPaths.Count).IsEqualTo(3);
		await Assert.That(fileSystem.CheckedPaths.All(path => path.Root == ProjectRoot)).IsTrue();
	}

	[Test]
	public async Task SafeDirectoryCollisionKeepsExistingRetryBehaviour()
	{
		string target = OutputRoot + "/Namespace";
		TrackingFileSystem fileSystem = new(failFirstDirectoryCreate: true);
		fileSystem.Storage.Directory.Create(OutputRoot);
		fileSystem.Storage.File.WriteAllText(target, "collision");
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		decompiler.CreateOutputDirectory(target);

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(2);
		await Assert.That(fileSystem.FileDeleteCount).IsEqualTo(1);
		await Assert.That(fileSystem.Storage.File.Exists(target)).IsFalse();
		await Assert.That(fileSystem.Storage.Directory.Exists(target)).IsTrue();
	}

	[Test]
	public async Task ExistingReparsePointInNestedTreeIsRejectedBeforeDirectLibraryWrites()
	{
		string target = OutputRoot + "/Resources";
		TrackingFileSystem fileSystem = new((_, path) => path == target);
		fileSystem.Storage.Directory.Create(OutputRoot);
		fileSystem.Storage.Directory.Create(target);
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		await Assert.That(() => decompiler.ValidateOutputTree()).Throws<IOException>();
		await Assert.That(fileSystem.CheckedPaths.Any(path => path.Target == target)).IsTrue();
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
	}

	[Test]
	public async Task StrongNameKeyDestinationIsCheckedBeforeDecompilation()
	{
		TrackingFileSystem fileSystem = new((_, path) => path.EndsWith("/Game.snk", StringComparison.Ordinal));
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);
		decompiler.SetStrongNameKeyFile("/keys/Game.snk");

		await Assert.That(() => decompiler.ValidateStrongNameDestination()).Throws<IOException>();
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
	}

	[Test]
	[Arguments("../outside.resources")]
	[Arguments("Linked/resource.resources")]
	public async Task DirectResourceOutputPathIsCheckedBeforeLibraryWrite(string resourceFileName)
	{
		TrackingFileSystem fileSystem = new((_, path) => path.Contains("/Linked", StringComparison.Ordinal));
		using BaseManager manager = new(_ => { });
		TestDecompiler decompiler = new(manager, fileSystem);

		await Assert.That(() => decompiler.ValidateResourcePath(resourceFileName)).Throws<IOException>();
		await Assert.That(fileSystem.FileCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
	}

	private sealed class TestDecompiler(BaseManager manager, FileSystem fileSystem, string outputDirectory = OutputRoot)
		: ILSpyWholeProjectDecompiler(new DecompilerSettings(), new ILSpyAssemblyResolver(manager), NullProjectFileWriter.Instance, fileSystem, outputDirectory, ProjectRoot)
	{
		public void CreateOutputDirectory(string path) => CreateDirectory(path);
		public void ValidateOutputTree() => ValidateExistingOutputTree();
		public void SetStrongNameKeyFile(string path) => StrongNameKeyFile = path;
		public void ValidateStrongNameDestination() => ValidateStrongNameKeyOutput(OutputDirectory);
		public void ValidateResourcePath(string fileName) => WriteResourceToFile(fileName, "resource", new MemoryStream());

		public void WriteOutputFile(string path)
		{
			using TextWriter writer = CreateFile(path);
			writer.Write("recovered source");
		}
	}

	private sealed class TrackingFileSystem : FileSystem
	{
		public TrackingFileSystem(Func<string, string, bool>? isReparsePoint = null, bool failFirstDirectoryCreate = false)
		{
			File = new TrackingFileImplementation(this);
			Directory = new TrackingDirectoryImplementation(this, isReparsePoint, failFirstDirectoryCreate);
		}

		public VirtualFileSystem Storage { get; } = new();
		public List<(string Root, string Target)> CheckedPaths { get; } = [];
		public int DirectoryCreateCount { get; private set; }
		public int FileCreateCount { get; private set; }
		public int FileDeleteCount { get; private set; }
		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory { get; }
		public override PathImplementation Path => Storage.Path;
		public override string TemporaryDirectory
		{
			get => Storage.TemporaryDirectory;
			set => Storage.TemporaryDirectory = value;
		}

		private sealed class TrackingFileImplementation(TrackingFileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream Create(string path)
			{
				fileSystem.FileCreateCount++;
				return fileSystem.Storage.File.Create(path);
			}

			public override void Delete(string path)
			{
				fileSystem.FileDeleteCount++;
				fileSystem.Storage.File.Delete(path);
			}
		}

		private sealed class TrackingDirectoryImplementation(
			TrackingFileSystem fileSystem,
			Func<string, string, bool>? isReparsePoint,
			bool failFirstCreate) : DirectoryImplementation(fileSystem)
		{
			public override void Create(string path)
			{
				fileSystem.DirectoryCreateCount++;
				if (failFirstCreate && fileSystem.DirectoryCreateCount == 1)
				{
					throw new IOException("Expected collision.");
				}
				fileSystem.Storage.Directory.Create(path);
			}

			public override IEnumerable<string> EnumerateDirectories(string path, string searchPattern, SearchOption searchOption) =>
				fileSystem.Storage.Directory.EnumerateDirectories(path, searchPattern, searchOption);

			public override IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption) =>
				fileSystem.Storage.Directory.EnumerateFiles(path, searchPattern, searchOption);

			public override bool HasReparsePointInPath(string rootPath, string targetPath)
			{
				fileSystem.CheckedPaths.Add((rootPath, targetPath));
				return isReparsePoint?.Invoke(rootPath, targetPath) ?? false;
			}
		}
	}
}
