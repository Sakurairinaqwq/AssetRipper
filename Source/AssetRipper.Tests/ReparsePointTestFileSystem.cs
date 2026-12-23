using AssetRipper.IO.Files;

namespace AssetRipper.Tests;

internal sealed class ReparsePointTestFileSystem : FileSystem
{
	public ReparsePointTestFileSystem(Func<string, string, bool> hasReparsePointInPath)
	{
		Directory = new TestDirectoryImplementation(this, hasReparsePointInPath);
	}

	public VirtualFileSystem Storage { get; } = new();
	public List<(string Root, string Target)> CheckedPaths { get; } = [];
	public int DirectoryCreateCount { get; private set; }
	public override FileImplementation File => Storage.File;
	public override PathImplementation Path => Storage.Path;
	public override DirectoryImplementation Directory { get; }
	public override string TemporaryDirectory
	{
		get => Storage.TemporaryDirectory;
		set => Storage.TemporaryDirectory = value;
	}

	private sealed class TestDirectoryImplementation(ReparsePointTestFileSystem fileSystem, Func<string, string, bool> hasReparsePointInPath) : DirectoryImplementation(fileSystem)
	{
		public override void Create(string path)
		{
			fileSystem.DirectoryCreateCount++;
			fileSystem.Storage.Directory.Create(path);
		}

		public override bool Exists(string path) => fileSystem.Storage.Directory.Exists(path);

		public override IEnumerable<string> EnumerateDirectories(string path, string searchPattern, SearchOption searchOption) =>
			fileSystem.Storage.Directory.EnumerateDirectories(path, searchPattern, searchOption);

		public override IEnumerable<string> EnumerateFiles(string path, string searchPattern, SearchOption searchOption) =>
			fileSystem.Storage.Directory.EnumerateFiles(path, searchPattern, searchOption);

		public override bool HasReparsePointInPath(string rootPath, string targetPath)
		{
			fileSystem.CheckedPaths.Add((rootPath, targetPath));
			return hasReparsePointInPath(rootPath, targetPath);
		}
	}
}
