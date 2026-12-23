using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.Streams.Smart;
using K4os.Compression.LZ4;

namespace AssetRipper.IO.Files.Tests;

public class Lz4CompressionTests
{
	[Test]
	public async Task DecodesLiteralAndOverlappingMatchSequences()
	{
		byte[] compressed = [0x44, (byte)'A', (byte)'B', (byte)'C', (byte)'D', 0x04, 0x00, 0x10, (byte)'Z'];
		using MemoryStream input = new(compressed);
		using SmartStream output = SmartStream.CreateMemory();

		Lz4Compression.DecompressBlock(input, compressed.Length, output, 13);

		output.Position = 0;
		byte[] actual = new byte[13];
		output.ReadExactly(actual);
		await Assert.That(actual.SequenceEqual("ABCDABCDABCDZ"u8.ToArray())).IsTrue();
	}

	[Test]
	public async Task DecodesArknightsCustomLz4NibbleAndOffsetOrder()
	{
		// Four literal bytes, a 19-byte match at offset four, then five final literals.
		byte[] compressed = [0xF4, (byte)'A', (byte)'B', (byte)'C', (byte)'D', 0x00, 0x04, 0x00,
			0x05, (byte)'h', (byte)'e', (byte)'l', (byte)'l', (byte)'o'];
		using MemoryStream input = new(compressed);
		using SmartStream output = SmartStream.CreateMemory();

		Lz4Compression.DecompressBlock(input, compressed.Length, output, 28, isArknightsCustom: true);

		output.Position = 0;
		byte[] actual = new byte[28];
		output.ReadExactly(actual);
		await Assert.That(System.Text.Encoding.ASCII.GetString(actual)).IsEqualTo("ABCDABCDABCDABCDABCDABChello");
	}

	[Test]
	public async Task DecodesBlocksProducedByK4osEncoder()
	{
		byte[] expected = new byte[256 * 1024];
		for (int i = 0; i < expected.Length; i++)
		{
			expected[i] = (byte)((i % 97) + (i % 13));
		}
		byte[] compressed = new byte[LZ4Codec.MaximumOutputSize(expected.Length)];
		int compressedSize = LZ4Codec.Encode(expected, compressed, LZ4Level.L00_FAST);
		await Assert.That(compressedSize).IsGreaterThan(0);

		using MemoryStream input = new(compressed, 0, compressedSize, writable: false);
		using SmartStream output = SmartStream.CreateMemory();
		Lz4Compression.DecompressBlock(input, compressedSize, output, expected.Length);

		output.Position = 0;
		byte[] actual = new byte[expected.Length];
		output.ReadExactly(actual);
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();
	}

	[Test]
	public async Task InMemoryDecoderUsesExactDestinationAndLeavesFollowingInputUnread()
	{
		byte[] compressed = [0x40, 1, 2, 3, 4, 0xEE];
		byte[] output = [0xAA, 0xAA, 0xAA, 0xAA, 0xAA, 0xAA];
		using MemoryStream input = new(compressed);

		Lz4Compression.DecompressBlock(input, compressed.Length - 1, output.AsSpan(1, 4));

		await Assert.That(output.SequenceEqual(new byte[] { 0xAA, 1, 2, 3, 4, 0xAA })).IsTrue();
		await Assert.That(input.ReadByte()).IsEqualTo(0xEE);
	}

	[Test]
	public async Task StreamingDecoderRejectsTrailingCompressedBytes()
	{
		byte[] compressed = [0x40, 1, 2, 3, 4, 0xEE];
		using MemoryStream input = new(compressed);
		using SmartStream output = SmartStream.CreateMemory();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			Lz4Compression.DecompressBlock(input, compressed.Length, output, 4)));
	}

	[Test]
	public async Task RepeatedSmallInMemoryDecodesAvoidPerBlockWorkingBufferAllocations()
	{
		byte[] expected = new byte[4096];
		new Random(1234).NextBytes(expected);
		byte[] compressed = new byte[LZ4Codec.MaximumOutputSize(expected.Length)];
		int compressedSize = LZ4Codec.Encode(expected, compressed, LZ4Level.L00_FAST);
		byte[] output = new byte[expected.Length];
		using MemoryStream input = new(compressed, 0, compressedSize, writable: false);
		Lz4Compression.DecompressBlock(input, compressedSize, output.AsSpan());
		long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

		for (int i = 0; i < 128; i++)
		{
			input.Position = 0;
			Lz4Compression.DecompressBlock(input, compressedSize, output.AsSpan());
		}

		long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
		await Assert.That(allocatedBytes).IsLessThan(16L * 1024);
		await Assert.That(output.SequenceEqual(expected)).IsTrue();
	}

	[Test]
	public async Task RejectsMatchOffsetBeforeBeginningOfOutput()
	{
		byte[] compressed = [0x10, (byte)'A', 0x02, 0x00];
		using MemoryStream input = new(compressed);
		using SmartStream output = SmartStream.CreateMemory();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(
			() => Lz4Compression.DecompressBlock(input, compressed.Length, output, 8)));
	}

	[Test]
	public async Task LargeMatchExpansionUsesBoundedManagedMemory()
	{
		const long outputSize = 52L * 1024 * 1024 + 5;
		byte[] compressed = CreateRepeatedPatternBlock(outputSize);
		using MemoryStream input = new(compressed);
		using SmartStream output = SmartStream.CreateTemp();
		long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();

		Lz4Compression.DecompressBlock(input, compressed.Length, output, outputSize);

		long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
		await Assert.That(output.Length).IsEqualTo(outputSize);
		await Assert.That(allocatedBytes).IsLessThan(8L * 1024 * 1024);

		output.Position = 0;
		byte[] prefix = new byte[4];
		output.ReadExactly(prefix);
		await Assert.That(prefix.SequenceEqual("ABCD"u8.ToArray())).IsTrue();
		output.Position = outputSize - 1;
		await Assert.That(output.ReadByte()).IsEqualTo((int)'Z');
	}

	[Test]
	public async Task LongMatchWithMaximumOffsetRemainsCorrectAcrossHistoryWrap()
	{
		const int seedLength = (1 << 16) - 1;
		const int matchLength = 2 * (1 << 16) + 37;
		byte[] expected = new byte[seedLength + matchLength + 1];
		for (int i = 0; i < seedLength; i++)
		{
			expected[i] = (byte)((i * 37 + 11) & 0xFF);
		}
		for (int i = seedLength; i < seedLength + matchLength; i++)
		{
			expected[i] = expected[i - seedLength];
		}
		expected[^1] = 0xEE;

		using MemoryStream input = CreateLongOffsetBlock(expected.AsSpan(0, seedLength), matchLength);
		using SmartStream output = SmartStream.CreateMemory();
		Lz4Compression.DecompressBlock(input, input.Length, output, expected.Length);

		output.Position = 0;
		byte[] actual = new byte[expected.Length];
		output.ReadExactly(actual);
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();
	}

	private static byte[] CreateRepeatedPatternBlock(long outputSize)
	{
		long matchLength = outputSize - 5;
		long extensionLength = matchLength - 19;
		using MemoryStream stream = new();
		stream.WriteByte(0x4F); // Four literals followed by a match with an extended length.
		stream.Write("ABCD"u8);
		stream.WriteByte(4);
		stream.WriteByte(0);
		while (extensionLength >= byte.MaxValue)
		{
			stream.WriteByte(byte.MaxValue);
			extensionLength -= byte.MaxValue;
		}
		stream.WriteByte((byte)extensionLength);
		stream.WriteByte(0x10); // Final sequence with one literal.
		stream.WriteByte((byte)'Z');
		return stream.ToArray();
	}

	private static MemoryStream CreateLongOffsetBlock(ReadOnlySpan<byte> literals, int matchLength)
	{
		MemoryStream stream = new();
		stream.WriteByte(0xFF); // Extended literal length and an extended match length.
		WriteExtendedLength(stream, literals.Length - 15);
		stream.Write(literals);
		stream.WriteByte(0xFF);
		stream.WriteByte(0xFF);
		WriteExtendedLength(stream, matchLength - 19);
		stream.WriteByte(0x10); // Final sequence with one literal.
		stream.WriteByte(0xEE);
		stream.Position = 0;
		return stream;
	}

	private static void WriteExtendedLength(Stream stream, int length)
	{
		while (length >= byte.MaxValue)
		{
			stream.WriteByte(byte.MaxValue);
			length -= byte.MaxValue;
		}
		stream.WriteByte((byte)length);
	}
}
