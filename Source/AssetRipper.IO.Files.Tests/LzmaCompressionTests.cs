using AssetRipper.IO.Files.BundleFiles;

namespace AssetRipper.IO.Files.Tests;

public class LzmaCompressionTests
{
	[Test]
	public async Task LzmaStreamSymmetryTest()
	{
		const int UncompressedSize = 4075;
		byte[] randomData = new Random(42).NextBytes(UncompressedSize);

		MemoryStream uncompressedStream = new MemoryStream(randomData);
		MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaStream(uncompressedStream, UncompressedSize, compressedStream);
		await Assert.That(uncompressedStream.Position).IsEqualTo(UncompressedSize);

		compressedStream.Position = 0;
		MemoryStream decompressedStream = new();
		LzmaCompression.DecompressLzmaStream(compressedStream, compressedSize, decompressedStream, UncompressedSize);
		byte[] decompressedData = decompressedStream.ToArray();

		await Assert.That(decompressedData.SequenceEqual(randomData)).IsTrue();
	}

	[Test]
	public async Task LzmaStreamSymmetryTestForPartialInputStream()
	{
		const int UncompressedSize = 4077;
		const int InitialOffset = 34;
		const int TrailingCount = 50;
		byte[] randomData = new Random(42).NextBytes(InitialOffset + UncompressedSize + TrailingCount);

		MemoryStream uncompressedStream = new MemoryStream(randomData);
		uncompressedStream.Position += InitialOffset;

		MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaStream(uncompressedStream, UncompressedSize, compressedStream);
		await Assert.That(uncompressedStream.Position).IsEqualTo(InitialOffset + UncompressedSize);

		compressedStream.Position = 0;
		MemoryStream decompressedStream = new();
		LzmaCompression.DecompressLzmaStream(compressedStream, compressedSize, decompressedStream, UncompressedSize);
		byte[] decompressedData = decompressedStream.ToArray();

		await Assert.That(decompressedData.AsSpan().SequenceEqual(randomData.AsSpan(InitialOffset, UncompressedSize))).IsTrue();
	}

	[Test]
	public async Task LzmaSizeStreamSymmetryTest()
	{
		const int UncompressedSize = 4067;
		byte[] randomData = new Random(42).NextBytes(UncompressedSize);

		MemoryStream uncompressedStream = new MemoryStream(randomData);
		MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaSizeStream(uncompressedStream, UncompressedSize, compressedStream);
		await Assert.That(uncompressedStream.Position).IsEqualTo(UncompressedSize);

		compressedStream.Position = 0;
		MemoryStream decompressedStream = new();
		LzmaCompression.DecompressLzmaSizeStream(compressedStream, compressedSize, decompressedStream);
		byte[] decompressedData = decompressedStream.ToArray();

		await Assert.That(decompressedData.SequenceEqual(randomData)).IsTrue();
	}

	[Test]
	public async Task LzmaSizeStreamSymmetryTestForPartialInputStream()
	{
		const int UncompressedSize = 4087;
		const int InitialOffset = 44;
		const int TrailingCount = 40;
		byte[] randomData = new Random(42).NextBytes(InitialOffset + UncompressedSize + TrailingCount);

		MemoryStream uncompressedStream = new MemoryStream(randomData);
		uncompressedStream.Position += InitialOffset;

		MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaSizeStream(uncompressedStream, UncompressedSize, compressedStream);
		await Assert.That(uncompressedStream.Position).IsEqualTo(InitialOffset + UncompressedSize);

		compressedStream.Position = 0;
		MemoryStream decompressedStream = new();
		LzmaCompression.DecompressLzmaSizeStream(compressedStream, compressedSize, decompressedStream);
		byte[] decompressedData = decompressedStream.ToArray();

		await Assert.That(decompressedData.AsSpan().SequenceEqual(randomData.AsSpan(InitialOffset, UncompressedSize))).IsTrue();
	}

	[Test]
	public async Task DecompressLzmaStreamRejectsOutputShorterThanDeclaredSize()
	{
		byte[] input = [42];
		using MemoryStream uncompressedStream = new(input);
		using MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaStream(uncompressedStream, input.Length, compressedStream);
		compressedStream.Position = 0;

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			LzmaCompression.DecompressLzmaStream(compressedStream, compressedSize, new MemoryStream(), input.Length + 3)));
	}

	[Test]
	public async Task DecompressLzmaStreamDoesNotReadPastDeclaredCompressedSize()
	{
		byte[] input = [2, 4, 6, 8];
		using MemoryStream uncompressedStream = new(input);
		using MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaStream(uncompressedStream, input.Length, compressedStream);
		compressedStream.WriteByte(0xFF);
		compressedStream.Position = 0;

		using MemoryStream decompressedStream = new();
		LzmaCompression.DecompressLzmaStream(compressedStream, compressedSize, decompressedStream, input.Length);

		await Assert.That(decompressedStream.ToArray().SequenceEqual(input)).IsTrue();
		await Assert.That(compressedStream.Position).IsEqualTo(compressedSize);
		await Assert.That(compressedStream.ReadByte()).IsEqualTo(0xFF);
	}

	[Test]
	public async Task DecompressLzmaSizeStreamRejectsOutputShorterThanDeclaredSize()
	{
		byte[] input = [42];
		using MemoryStream uncompressedStream = new(input);
		using MemoryStream compressedStream = new();
		long compressedSize = LzmaCompression.CompressLzmaSizeStream(uncompressedStream, input.Length, compressedStream);
		byte[] compressedData = compressedStream.ToArray();
		System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(compressedData.AsSpan(5, sizeof(long)), input.Length + 3);
		using MemoryStream malformedCompressedStream = new(compressedData);

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			LzmaCompression.DecompressLzmaSizeStream(malformedCompressedStream, compressedSize, new MemoryStream())));
	}

	[Test]
	[Arguments(-1L, 0L)]
	[Arguments(0L, -1L)]
	public async Task DecompressLzmaStreamRejectsNegativeSizes(long compressedSize, long decompressedSize)
	{
		using MemoryStream compressedStream = new();
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() =>
			LzmaCompression.DecompressLzmaStream(compressedStream, compressedSize, new MemoryStream(), decompressedSize)));
	}

	[Test]
	public async Task DecompressLzmaSizeStreamRejectsNegativeCompressedSize()
	{
		using MemoryStream compressedStream = new();
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() =>
			LzmaCompression.DecompressLzmaSizeStream(compressedStream, -1, new MemoryStream())));
	}

	[Test]
	public async Task DecompressLzmaSizeStreamRejectsNegativeDeclaredOutputSize()
	{
		byte[] compressedData = new byte[5 + sizeof(long)];
		System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(compressedData.AsSpan(5), -1);
		using MemoryStream compressedStream = new(compressedData);
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() =>
			LzmaCompression.DecompressLzmaSizeStream(compressedStream, compressedData.Length, new MemoryStream())));
	}

	[Test]
	public async Task CompressLzmaMethodsRejectNegativeUncompressedSize()
	{
		using MemoryStream input = new();
		using MemoryStream output = new();
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() =>
			LzmaCompression.CompressLzmaStream(input, -1, output)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() =>
			LzmaCompression.CompressLzmaSizeStream(input, -1, output)));
	}
}
