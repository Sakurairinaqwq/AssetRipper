using AssetRipper.IO.Files.BundleFiles;
using ZstdSharp;

namespace AssetRipper.IO.Files.Tests;

public class ZstdCompressionTests
{
	[Test]
	public async Task IsZstdReturnsFalseForShortInputAndRestoresPosition()
	{
		using MemoryStream stream = new([0x28, 0xB5, 0x2F]);
		stream.Position = 1;

		bool result = ZstdCompression.IsZstd(stream);

		await Assert.That(result).IsFalse();
		await Assert.That(stream.Position).IsEqualTo(1L);
	}

	[Test]
	public async Task IsZstdRecognizesSignatureAndRestoresPosition()
	{
		using MemoryStream stream = new([0x00, 0x28, 0xB5, 0x2F, 0xFD]);
		stream.Position = 1;

		bool result = ZstdCompression.IsZstd(stream);

		await Assert.That(result).IsTrue();
		await Assert.That(stream.Position).IsEqualTo(1L);
	}

	[Test]
	[Arguments(0)]
	[Arguments(3)]
	public async Task DecompressStreamGrowsOutputFromItsCurrentPosition(int offset)
	{
		byte[] input = [1, 2, 3, 4, 5];
		using MemoryStream compressedStream = new();
		using (CompressionStream compressionStream = new(compressedStream))
		{
			compressionStream.Write(input);
		}

		compressedStream.Position = 0;
		using MemoryStream decompressedStream = new();
		byte[] prefix = Enumerable.Repeat((byte)9, offset).ToArray();
		decompressedStream.Write(prefix);

		ZstdCompression.DecompressStream(compressedStream, compressedStream.Length, decompressedStream, input.Length);

		await Assert.That(decompressedStream.ToArray().SequenceEqual(prefix.Concat(input))).IsTrue();
		await Assert.That(decompressedStream.Position).IsEqualTo((long)offset + input.Length);
		await Assert.That(decompressedStream.CanWrite).IsTrue();
		await Assert.That(compressedStream.CanRead).IsTrue();
	}

	[Test]
	public async Task DecompressStreamRejectsOutputShorterThanDeclaredSize()
	{
		byte[] input = [1, 2, 3, 4, 5];
		using MemoryStream compressedStream = new();
		using (CompressionStream compressionStream = new(compressedStream))
		{
			compressionStream.Write(input);
		}

		compressedStream.Position = 0;
		using MemoryStream decompressedStream = new(new byte[input.Length + 1], writable: true);

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			ZstdCompression.DecompressStream(compressedStream, compressedStream.Length, decompressedStream, input.Length + 1)));
	}

	[Test]
	public async Task DecompressStreamRejectsOutputLongerThanDeclaredSize()
	{
		byte[] input = [1, 2, 3, 4, 5];
		using MemoryStream compressedStream = new();
		using (CompressionStream compressionStream = new(compressedStream))
		{
			compressionStream.Write(input);
		}

		compressedStream.Position = 0;
		using MemoryStream decompressedStream = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			ZstdCompression.DecompressStream(compressedStream, compressedStream.Length, decompressedStream, input.Length - 1)));
	}
}
