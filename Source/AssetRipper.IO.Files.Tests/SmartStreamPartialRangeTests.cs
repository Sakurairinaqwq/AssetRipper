using AssetRipper.IO.Files.Streams.Smart;

namespace AssetRipper.IO.Files.Tests;

public sealed class SmartStreamPartialRangeTests
{
	[Test]
	[Arguments(-1L, 1L)]
	[Arguments(0L, -1L)]
	[Arguments(4L, 1L)]
	[Arguments(0L, (long)int.MaxValue + 1)]
	public async Task RejectsPartialRangesOutsideSource(long offset, long size)
	{
		using SmartStream source = SmartStream.CreateMemory([1, 2, 3, 4]);

		await Assert.That(() => source.CreatePartial(offset, size)).Throws<ArgumentOutOfRangeException>();
	}

	[Test]
	public async Task RestoresSourcePositionWhenPartialCopyFails()
	{
		ThrowingFileSystem fileSystem = new();
		using SmartStream source = SmartStream.OpenRead("payload", fileSystem);
		source.Position = 1;

		await Assert.That(() => source.CreatePartial(0, 4)).Throws<IOException>();
		await Assert.That(source.Position).IsEqualTo(1);
	}

	private sealed class ThrowingFileSystem : FileSystem
	{
		public ThrowingFileSystem()
		{
			File = new ThrowingFileImplementation(this);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = "/temp";

		private sealed class ThrowingFileImplementation(FileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new ThrowingStream([1, 2, 3, 4]);
		}
	}

	private sealed class ThrowingStream(byte[] data) : MemoryStream(data)
	{
		public override int Read(Span<byte> buffer)
		{
			throw new IOException("Expected read failure.");
		}
	}

}