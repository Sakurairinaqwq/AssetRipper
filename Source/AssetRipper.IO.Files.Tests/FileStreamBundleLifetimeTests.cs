using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.BundleFiles.FileStream;

namespace AssetRipper.IO.Files.Tests;

public sealed class FileStreamBundleLifetimeTests
{
	[Test]
	public async Task PathConstructorClosesSourceAfterReadingEmptyBundle()
	{
		using FileStreamBundleFile sourceBundle = new();
		using MemoryStream data = new();
		sourceBundle.Write(data);
		TrackingFileSystem fileSystem = new(data.ToArray());

		using FileStreamBundleFile bundle = new("empty.bundle", fileSystem);

		await Assert.That(fileSystem.Input.IsDisposed).IsTrue();
		await Assert.That(bundle.ResourceFiles.Count).IsEqualTo(0);
	}

	[Test]
	public async Task PathConstructorClosesSourceWhenReadingFails()
	{
		TrackingFileSystem fileSystem = new([]);

		await Assert.That(() => new FileStreamBundleFile("invalid.bundle", fileSystem)).Throws<EndOfStreamException>();

		await Assert.That(fileSystem.Input.IsDisposed).IsTrue();
	}

	private sealed class TrackingFileSystem : FileSystem
	{
		private readonly VirtualFileSystem storage = new();

		public TrackingFileSystem(byte[] bytes)
		{
			Input = new(bytes);
			File = new TrackingFileImplementation(this);
		}

		public TrackingStream Input { get; }
		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => storage.Directory;
		public override PathImplementation Path => storage.Path;
		public override string TemporaryDirectory { get; set; } = "/temp";

		private sealed class TrackingFileImplementation(TrackingFileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => fileSystem.Input;
		}
	}

	private sealed class TrackingStream(byte[] bytes) : MemoryStream(bytes)
	{
		public bool IsDisposed { get; private set; }

		protected override void Dispose(bool disposing)
		{
			IsDisposed = true;
			base.Dispose(disposing);
		}
	}
}
