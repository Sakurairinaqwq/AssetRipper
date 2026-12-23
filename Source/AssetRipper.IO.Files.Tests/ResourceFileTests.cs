using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;

namespace AssetRipper.IO.Files.Tests;

public class ResourceFileTests
{
	[Test]
	[Arguments(0)]
	[Arguments(2)]
	[Arguments(5)]
	public async Task WriteCopiesCompleteResourceAndPreservesSourcePosition(int sourcePosition)
	{
		byte[] payload = [1, 2, 3, 4, 5];
		using ResourceFile resource = new(payload, "media.resource", "media.resource");
		resource.Stream.Position = sourcePosition;
		using MemoryStream output = new();

		resource.Write(output);

		await Assert.That(output.ToArray().SequenceEqual(payload)).IsTrue();
		await Assert.That(resource.Stream.Position).IsEqualTo(sourcePosition);
		await Assert.That(resource.Stream.CanRead).IsTrue();
		await Assert.That(output.CanWrite).IsTrue();
	}

	[Test]
	public async Task WriteCopiesOnlyThePartialResourceRange()
	{
		using SmartStream backing = SmartStream.CreateTemp();
		backing.Write([10, 11, 12, 13, 14, 15]);
		using SmartStream partial = backing.CreatePartial(2, 3);
		using ResourceFile resource = new(partial, "media.resource", "media.resource");
		resource.Stream.Position = 1;
		using MemoryStream output = new();

		resource.Write(output);

		await Assert.That(output.ToArray().SequenceEqual(new byte[] { 12, 13, 14 })).IsTrue();
		await Assert.That(resource.Stream.Position).IsEqualTo(1);
	}

	[Test]
	public async Task FailedWriteRestoresSourcePositionAndLeavesSourceOpen()
	{
		using ResourceFile resource = new([1, 2, 3, 4, 5], "media.resource", "media.resource");
		resource.Stream.Position = 2;
		using ThrowingWriteStream output = new();

		await Assert.That(() => resource.Write(output)).Throws<IOException>();

		await Assert.That(resource.Stream.Position).IsEqualTo(2);
		await Assert.That(resource.Stream.ReadByte()).IsEqualTo(3);
	}

	private sealed class ThrowingWriteStream : MemoryStream
	{
		public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Expected output failure.");
		public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("Expected output failure.");
	}
}
