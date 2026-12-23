namespace AssetRipper.IO.Files.Tests;

public class FileSystemTests
{
	[Test]
	[Arguments("Assets/Aux", "Assets/Aux_")]
	[Arguments("Assets/Aux/CON.txt/file", "Assets/Aux_/CON_.txt/file")]
	[Arguments("Assets/CON.txt/file", "Assets/CON_.txt/file")]
	[Arguments("Assets/ Aux .txt/file", "Assets/Aux_.txt/file")]
	[Arguments(@"Assets\NUL\file", @"Assets\NUL_\file")]
	[Arguments("Assets/normal", "Assets/normal")]
	public async Task FixInvalidPathCharactersRenamesReservedPathSegments(string path, string expected)
	{
		await Assert.That(FileSystem.FixInvalidPathCharacters(path)).IsEqualTo(expected);
	}

	[Test]
	[Arguments("Aux", "Aux_")]
	[Arguments("COM1.cs", "COM1_.cs")]
	[Arguments("CON.g.txt", "CON_.g.txt")]
	[Arguments(" Aux .txt", "Aux_.txt")]
	[Arguments("normal", "normal")]
	public async Task FixInvalidFileNameCharactersRenamesReservedNames(string name, string expected)
	{
		await Assert.That(FileSystem.FixInvalidFileNameCharacters(name)).IsEqualTo(expected);
	}

	[Test]
	public async Task CreateTemporaryUsesOneStableTemporaryDirectory()
	{
		ChangingTemporaryFileSystem fileSystem = new();

		fileSystem.File.CreateTemporary();

		await Assert.That(fileSystem.TemporaryDirectoryReadCount).IsEqualTo(1);
		await Assert.That(fileSystem.Directory.CreatedPath).IsEqualTo(fileSystem.Path.JoinedBasePath);
	}

	[Test]
	public async Task LocalFileMoveReplacesDestinationWithoutLeavingSource()
	{
		LocalFileSystem fileSystem = new();
		string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"AssetRipperMoveTest-{Guid.NewGuid():N}");
		fileSystem.Directory.Create(directory);
		try
		{
			string sourcePath = fileSystem.Path.Join(directory, "source.tmp");
			string destinationPath = fileSystem.Path.Join(directory, "destination.bin");
			fileSystem.File.WriteAllBytes(sourcePath, [1, 2, 3]);
			fileSystem.File.WriteAllBytes(destinationPath, [4, 5, 6]);

			fileSystem.File.Move(sourcePath, destinationPath, overwrite: true);

			await Assert.That(fileSystem.File.Exists(sourcePath)).IsFalse();
			await Assert.That(fileSystem.File.ReadAllBytes(destinationPath).SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();
		}
		finally
		{
			if (fileSystem.Directory.Exists(directory))
			{
				fileSystem.Directory.Delete(directory);
			}
		}
	}

	[Test]
	public async Task ConcurrentTemporaryFileCreationUsesInitializedDirectory()
	{
		LocalFileSystem fileSystem = new();
		string[] paths = new string[64];
		Parallel.For(0, paths.Length, i => paths[i] = fileSystem.File.CreateTemporary());

		await Assert.That(paths.All(path => System.IO.Path.GetDirectoryName(path) == fileSystem.TemporaryDirectory)).IsTrue();
		await Assert.That(paths.All(System.IO.File.Exists)).IsTrue();
		foreach (string path in paths)
		{
			fileSystem.File.Delete(path);
		}
	}

	private sealed class ChangingTemporaryFileSystem : FileSystem
	{
		private int m_temporaryDirectoryReadCount;

		public override string TemporaryDirectory
		{
			get
			{
				m_temporaryDirectoryReadCount++;
				return m_temporaryDirectoryReadCount == 1 ? "/temporary/first" : "/temporary/changed";
			}
			set { }
		}

		public override TestFileImplementation File { get; }
		public override TestDirectoryImplementation Directory { get; }
		public override TestPathImplementation Path { get; }

		public int TemporaryDirectoryReadCount => m_temporaryDirectoryReadCount;

		public ChangingTemporaryFileSystem()
		{
			File = new(this);
			Directory = new(this);
			Path = new(this);
		}
	}

	private sealed class TestFileImplementation(FileSystem fileSystem) : FileSystem.FileImplementation(fileSystem)
	{
		public override Stream Create(string path)
		{
			return new MemoryStream();
		}
	}

	private sealed class TestDirectoryImplementation(FileSystem fileSystem) : FileSystem.DirectoryImplementation(fileSystem)
	{
		public string? CreatedPath { get; private set; }

		public override void Create(string path)
		{
			CreatedPath = path;
		}
	}

	private sealed class TestPathImplementation(FileSystem fileSystem) : FileSystem.PathImplementation(fileSystem)
	{
		public string? JoinedBasePath { get; private set; }

		public override string Join(string path1, string path2)
		{
			JoinedBasePath = path1;
			return base.Join(path1, path2);
		}
	}
}
