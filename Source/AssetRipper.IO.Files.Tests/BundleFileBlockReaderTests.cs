using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.BundleFiles.FileStream;
using AssetRipper.IO.Files.Exceptions;
using AssetRipper.IO.Files.Streams.Smart;
using K4os.Compression.LZ4;

namespace AssetRipper.IO.Files.Tests;

public class BundleFileBlockReaderTests
{
	[Test]
	public async Task RejectsEntriesWhenBundleHasNoStorageBlocks()
	{
		using SmartStream stream = SmartStream.CreateMemory([1, 2, 3]);
		using BundleFileBlockReader reader = new(stream, new BlocksInfo());

		await Assert.ThrowsAsync<InvalidFormatException>(() => Task.Run(() => reader.ReadEntry(new FileStreamNode { Path = "bad", Size = 1 })));
	}

	[Test]
	[Arguments(-1L, 1L)]
	[Arguments(0L, -1L)]
	[Arguments(3L, 2L)]
	[Arguments(long.MaxValue, 1L)]
	public async Task RejectsEntryRangesOutsideUncompressedData(long offset, long size)
	{
		using SmartStream stream = SmartStream.CreateMemory([1, 2, 3, 4]);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block(4, 4, CompressionType.None)));

		await Assert.ThrowsAsync<InvalidFormatException>(() => Task.Run(() => reader.ReadEntry(new FileStreamNode { Path = "bad", Offset = offset, Size = size })));
	}

	[Test]
	public async Task RejectsStorageBlockDataOutsideBundleStream()
	{
		using SmartStream stream = SmartStream.CreateMemory([1, 2, 3]);
		BlocksInfo blocksInfo = CreateBlocksInfo(new Block(4, 4, CompressionType.None));

		await Assert.ThrowsAsync<InvalidFormatException>(() => Task.Run(() => new BundleFileBlockReader(stream, blocksInfo)));
	}

	[Test]
	public async Task RejectsUncompressedStorageBlockWithMismatchedSizes()
	{
		using SmartStream stream = SmartStream.CreateMemory([1, 2, 3, 4]);
		BlocksInfo blocksInfo = CreateBlocksInfo(new Block(4, 3, CompressionType.None));

		await Assert.ThrowsAsync<InvalidFormatException>(() => Task.Run(() => new BundleFileBlockReader(stream, blocksInfo)));
	}

	[Test]
	public async Task RejectsEntryWhenBackingStreamEndsDuringBlockCopy()
	{
		ShortReadFileSystem fileSystem = new();
		using SmartStream stream = SmartStream.OpenRead("short.bundle", fileSystem);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(
			new Block(3, 3, CompressionType.None),
			new Block(3, 3, CompressionType.None)));

		FileStreamNode entryNode = new() { Path = "short-entry", Offset = 0, Size = 6 };
		await Assert.That(() => reader.ReadEntry(entryNode)).Throws<InvalidFormatException>();
	}

	[Test]
	public async Task ReturnsEmptyStreamForEmptyEntry()
	{
		using SmartStream stream = SmartStream.CreateMemory();
		using BundleFileBlockReader reader = new(stream, new BlocksInfo());
		using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "empty", Offset = 0, Size = 0 });

		await Assert.That(entry.Length).IsEqualTo(0);
	}

	[Test]
	public async Task ReadsEntryAtTheEndOfManyUncompressedBlocks()
	{
		const int blockCount = 512;
		byte[] payload = Enumerable.Range(0, blockCount).Select(index => (byte)(index & byte.MaxValue)).ToArray();
		using SmartStream stream = SmartStream.CreateMemory(payload);
		using BundleFileBlockReader reader = new(stream,
			CreateBlocksInfo(Enumerable.Range(0, blockCount).Select(index => new Block(1, 1, CompressionType.None)).ToArray()));

		using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "last", Offset = blockCount - 1, Size = 1 });
		await Assert.That(entry.ReadByte()).IsEqualTo(payload[^1]);
	}

	[Test]
	public async Task FailedBlockDecompressionCanBeRetried()
	{
		byte[] compressedBytes = [0, 0, 0, 0, 0];
		using SmartStream stream = SmartStream.CreateMemory(compressedBytes);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block(4, 5, CompressionType.Lz4)));
		FileStreamNode entryNode = new() { Path = "retry", Offset = 0, Size = 4 };

		await Assert.ThrowsAsync<DecompressionFailedException>(() => Task.Run(() => reader.ReadEntry(entryNode)));

		// A literal-only LZ4 sequence for the four bytes [1, 2, 3, 4].
		new byte[] { 0x40, 1, 2, 3, 4 }.CopyTo(compressedBytes, 0);
		using SmartStream entry = reader.ReadEntry(entryNode);
		byte[] actualBytes = new byte[4];
		entry.ReadExactly(actualBytes);

		await Assert.That(actualBytes.SequenceEqual(new byte[] { 1, 2, 3, 4 })).IsTrue();
	}

	[Test]
	public async Task RejectsLz4OutputLargerThanDeclaredAndAllowsRetry()
	{
		// The first raw LZ4 sequence contains five literals while the block declares four output bytes.
		byte[] compressedBytes = [0x10, 1, 1, 0, 0];
		using SmartStream stream = SmartStream.CreateMemory(compressedBytes);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block(4, 5, CompressionType.Lz4)));
		FileStreamNode entryNode = new() { Path = "oversized-output", Offset = 0, Size = 4 };

		await Assert.ThrowsAsync<DecompressionFailedException>(() => Task.Run(() => reader.ReadEntry(entryNode)));

		// Replace the payload with a valid four-literal sequence. A failed partial decode must not publish the cache.
		new byte[] { 0x40, 1, 2, 3, 4 }.CopyTo(compressedBytes, 0);
		using SmartStream entry = reader.ReadEntry(entryNode);
		byte[] actualBytes = new byte[4];
		entry.ReadExactly(actualBytes);

		await Assert.That(actualBytes.SequenceEqual(new byte[] { 1, 2, 3, 4 })).IsTrue();
	}

	[Test]
	[Arguments(CompressionType.Lz4)]
	[Arguments(CompressionType.Lz4HC)]
	public async Task SmallLz4BlocksMatchStreamingDecoderAndCachedEntries(CompressionType compressionType)
	{
		byte[] expected = new byte[256 * 1024];
		for (int i = 0; i < expected.Length; i++)
		{
			expected[i] = (byte)((i % 97) + (i % 13));
		}
		byte[] compressed = new byte[LZ4Codec.MaximumOutputSize(expected.Length)];
		int compressedSize = LZ4Codec.Encode(expected, compressed,
			compressionType == CompressionType.Lz4 ? LZ4Level.L00_FAST : LZ4Level.L12_MAX);
		await Assert.That(compressedSize).IsGreaterThan(0);

		using MemoryStream referenceInput = new(compressed, 0, compressedSize, writable: false);
		using MemoryStream referenceOutput = new();
		Lz4Compression.DecompressBlock(referenceInput, compressedSize, referenceOutput, expected.Length);
		using SmartStream stream = SmartStream.CreateMemory(compressed, 0, compressedSize);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block((uint)expected.Length, (uint)compressedSize, compressionType)));
		using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "small-block", Size = expected.Length });
		byte[] actual = new byte[expected.Length];
		entry.ReadExactly(actual);
		await Assert.That(actual.SequenceEqual(referenceOutput.ToArray())).IsTrue();
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();

		using SmartStream cachedEntry = reader.ReadEntry(new FileStreamNode { Path = "cached-block", Offset = 65533, Size = 17 });
		byte[] cachedActual = new byte[17];
		cachedEntry.ReadExactly(cachedActual);
		await Assert.That(cachedActual.SequenceEqual(expected.AsSpan(65533, 17).ToArray())).IsTrue();
	}

	[Test]
	public async Task StreamingLz4RoundTripsAcrossWorkingBufferBoundaryWhenBuffersAreReused()
	{
		byte[] expected = new byte[2 * 65536 + 37];
		for (int i = 0; i < expected.Length; i++)
		{
			expected[i] = (byte)(i % 251);
		}
		byte[] compressed = new byte[LZ4Codec.MaximumOutputSize(expected.Length)];
		int compressedSize = LZ4Codec.Encode(expected, compressed, LZ4Level.L00_FAST);
		await Assert.That(compressedSize).IsGreaterThan(0);

		for (int iteration = 0; iteration < 2; iteration++)
		{
			using MemoryStream input = new(compressed, 0, compressedSize, writable: false);
			using MemoryStream output = new();
			Lz4Compression.DecompressBlock(input, compressedSize, output, expected.Length);
			await Assert.That(output.ToArray().SequenceEqual(expected)).IsTrue();
		}
	}

	[Test]
	[Arguments(CompressionType.Lzham)]
	[Arguments(CompressionType.ArknightsCustom)]
	public async Task ArknightsCustomBlocksDecodeWithCompressionTypesFourAndFive(CompressionType compressionType)
	{
		byte[] expected = "ABCDABCDABCDABCDABCDABChello"u8.ToArray();
		byte[] compressed = [0xF4, (byte)'A', (byte)'B', (byte)'C', (byte)'D', 0x00, 0x04, 0x00,
			0x05, (byte)'h', (byte)'e', (byte)'l', (byte)'l', (byte)'o'];
		using SmartStream stream = SmartStream.CreateMemory(compressed);
		using BundleFileBlockReader reader = new(stream,
			CreateBlocksInfo(new Block((uint)expected.Length, (uint)compressed.Length, compressionType)));
		using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "arknights-custom", Size = expected.Length });

		byte[] actual = new byte[expected.Length];
		entry.ReadExactly(actual);
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();
	}

	[Test]
	public async Task MalformedArknightsCustomBlockKeepsCustomCompressionDiagnostic()
	{
		byte[] compressed = [0x00];
		using SmartStream stream = SmartStream.CreateMemory(compressed);
		using BundleFileBlockReader reader = new(stream,
			CreateBlocksInfo(new Block(1, 1, CompressionType.ArknightsCustom)));

		InvalidDataException? exception = null;
		try
		{
			using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "bad-custom-block", Size = 1 });
		}
		catch (InvalidDataException actual)
		{
			exception = actual;
		}

		await Assert.That(exception?.Message).Contains("Arknights custom LZ4 block is invalid");
		await Assert.That(exception?.Message).DoesNotContain("LZHAM");
	}

	[Test]
	public async Task InvalidTypeFourDataReportsStandardLzhamUnsupported()
	{
		byte[] compressed = [0x00];
		using SmartStream stream = SmartStream.CreateMemory(compressed);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block(1, 1, CompressionType.Lzham)));

		await Assert.ThrowsAsync<UnsupportedBundleDecompression>(() => Task.Run(() =>
		{
			using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "standard-lzham", Size = 1 });
		}));
	}

	[Test]
	public async Task RejectsLz4OutputShorterThanDeclaredPooledBuffer()
	{
		byte[] compressedBytes = [0x40, 1, 2, 3, 4];
		using SmartStream stream = SmartStream.CreateMemory(compressedBytes);
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block(5, 5, CompressionType.Lz4)));

		await Assert.ThrowsAsync<DecompressionFailedException>(() => Task.Run(() => reader.ReadEntry(new FileStreamNode { Path = "short-output", Size = 5 })));
	}

	[Test]
	public async Task LargeLz4BlockStillUsesStreamingFallback()
	{
		const uint outputSize = 52 * 1024 * 1024 + 9;
		using MemoryStream compressed = new();
		compressed.WriteByte(0x4F);
		compressed.Write("ABCD"u8);
		compressed.WriteByte(4);
		compressed.WriteByte(0);
		long extensionLength = outputSize - 9 - 19;
		while (extensionLength >= byte.MaxValue)
		{
			compressed.WriteByte(byte.MaxValue);
			extensionLength -= byte.MaxValue;
		}
		compressed.WriteByte((byte)extensionLength);
		compressed.WriteByte(0x50);
		compressed.Write("VWXYZ"u8);
		using SmartStream stream = SmartStream.CreateMemory(compressed.ToArray());
		using BundleFileBlockReader reader = new(stream, CreateBlocksInfo(new Block(outputSize, (uint)compressed.Length, CompressionType.Lz4)));
		using SmartStream entry = reader.ReadEntry(new FileStreamNode { Path = "large-block", Offset = outputSize - 17, Size = 17 });
		byte[] actual = new byte[17];
		entry.ReadExactly(actual);

		await Assert.That(actual.SequenceEqual("ABCDABCDABCDVWXYZ"u8.ToArray())).IsTrue();
	}

	private static BlocksInfo CreateBlocksInfo(params Block[] blocks)
	{
		using MemoryStream memoryStream = new();
		using (EndianWriter writer = new(memoryStream, EndianType.BigEndian))
		{
			new Hash128().Write(writer);
			writer.Write(blocks.Length);
			foreach (Block block in blocks)
			{
				writer.Write(block.UncompressedSize);
				writer.Write(block.CompressedSize);
				writer.Write((ushort)block.CompressionType);
			}
		}

		memoryStream.Position = 0;
		using EndianReader reader = new(memoryStream, EndianType.BigEndian);
		return BlocksInfo.Read(reader, BundleVersion.BF_2022_2);
	}

	private readonly record struct Block(uint UncompressedSize, uint CompressedSize, CompressionType CompressionType);

	private sealed class ShortReadFileSystem : FileSystem
	{
		public ShortReadFileSystem()
		{
			File = new ShortReadFileImplementation(this);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = "/temp";

		private sealed class ShortReadFileImplementation(FileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new ShortReadStream([1, 2, 3, 4, 5, 6], 4);
		}
	}

	private sealed class ShortReadStream(byte[] bytes, long endPosition) : MemoryStream(bytes)
	{
		public override int Read(byte[] buffer, int offset, int count)
		{
			return base.Read(buffer, offset, LimitReadCount(count));
		}

		public override int Read(Span<byte> buffer)
		{
			return base.Read(buffer[..LimitReadCount(buffer.Length)]);
		}

		private int LimitReadCount(int requestedCount)
		{
			return (int)Math.Min(requestedCount, Math.Max(0, endPosition - Position));
		}
	}
}
