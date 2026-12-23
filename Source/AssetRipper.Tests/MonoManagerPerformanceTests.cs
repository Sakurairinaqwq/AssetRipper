using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Import.Structure.Platforms;
using AssetRipper.IO.Files;

namespace AssetRipper.Tests;

public sealed class MonoManagerPerformanceTests
{
	[Test]
	public async Task ManagedAssemblyIsOpenedOnceDuringInitialization()
	{
		byte[] assemblyImage = File.ReadAllBytes(typeof(MonoManager).Assembly.Location);
		TrackingFileSystem fileSystem = new(assemblyImage);
		TestPlatformGameStructure gameStructure = new(fileSystem, "managed.dll");

		using MonoManager manager = new(_ => { });
		manager.Initialize(gameStructure);

		await Assert.That(fileSystem.OpenReadCount).IsEqualTo(1);
		await Assert.That(manager.GetAssemblies().Any(assembly => assembly.Name?.ToString() == "AssetRipper.Import")).IsTrue();
	}

	private sealed class TestPlatformGameStructure : PlatformGameStructure
	{
		public TestPlatformGameStructure(FileSystem fileSystem, string assemblyPath) : base(fileSystem)
		{
			Assemblies.Add("managed.dll", assemblyPath);
		}
	}

	private sealed class TrackingFileSystem : FileSystem
	{
		private readonly byte[] assemblyImage;
		private readonly VirtualFileSystem storage = new();

		public int OpenReadCount { get; private set; }

		public TrackingFileSystem(byte[] assemblyImage)
		{
			this.assemblyImage = assemblyImage;
			File = new TrackingFileImplementation(this);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => storage.Directory;
		public override PathImplementation Path => storage.Path;

		public override string TemporaryDirectory
		{
			get => storage.TemporaryDirectory;
			set => storage.TemporaryDirectory = value;
		}

		private sealed class TrackingFileImplementation : FileImplementation
		{
			private readonly TrackingFileSystem fileSystem;

			public TrackingFileImplementation(TrackingFileSystem fileSystem) : base(fileSystem)
			{
				this.fileSystem = fileSystem;
			}

			public override Stream OpenRead(string path)
			{
				fileSystem.OpenReadCount++;
				return new MemoryStream(fileSystem.assemblyImage, writable: false);
			}
		}
	}
}
