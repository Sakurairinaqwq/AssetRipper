using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.BundleFiles.FileStream;
using AssetRipper.IO.Files.Streams.Smart;
using K4os.Compression.LZ4;

namespace AssetRipper.IO.Files.Tests;

public class Lz4MetadataTests
{
	[Test]
	[Arguments(CompressionType.Lz4, LZ4Level.L00_FAST)]
	[Arguments(CompressionType.Lz4HC, LZ4Level.L09_HC)]
	public async Task Lz4MetadataMatchesUncompressedBundle(CompressionType compressionType, LZ4Level level)
	{
		byte[] payload = [1, 2, 3, 4, 5, 6, 7];
		byte[] metadata = CreateMetadata(payload.Length);
		byte[] compressedMetadata = Compress(metadata, level);
		using SmartStream uncompressedStream = CreateBundle(metadata, metadata.Length, payload, CompressionType.None);
		using SmartStream compressedStream = CreateBundle(compressedMetadata, metadata.Length, payload, compressionType);
		using FileStreamBundleFile uncompressedBundle = new();
		using FileStreamBundleFile compressedBundle = new();

		uncompressedBundle.Read(uncompressedStream);
		compressedBundle.Read(compressedStream);

		await Assert.That(compressedBundle.FailedFiles.Count).IsEqualTo(0);
		await Assert.That(compressedBundle.BlocksInfo.StorageBlocks.Length).IsEqualTo(1);
		await Assert.That(compressedBundle.DirectoryInfo.Nodes.SequenceEqual(uncompressedBundle.DirectoryInfo.Nodes)).IsTrue();
		await Assert.That(compressedBundle.ResourceFiles.Count).IsEqualTo(uncompressedBundle.ResourceFiles.Count);
		for (int i = 0; i < uncompressedBundle.ResourceFiles.Count; i++)
		{
			await Assert.That(compressedBundle.ResourceFiles[i].Name).IsEqualTo(uncompressedBundle.ResourceFiles[i].Name);
			await Assert.That(compressedBundle.ResourceFiles[i].ToByteArray().SequenceEqual(uncompressedBundle.ResourceFiles[i].ToByteArray())).IsTrue();
		}
	}

	[Test]
	[Arguments(CompressionType.Lz4, -1)]
	[Arguments(CompressionType.Lz4, 1)]
	[Arguments(CompressionType.Lz4HC, -1)]
	[Arguments(CompressionType.Lz4HC, 1)]
	public async Task RejectsLz4MetadataOutputSizeMismatch(CompressionType compressionType, int declaredSizeAdjustment)
	{
		byte[] payload = [1, 2, 3, 4, 5, 6, 7];
		byte[] metadata = CreateMetadata(payload.Length);
		byte[] compressedMetadata = Compress(metadata, LZ4Level.L00_FAST);
		using SmartStream stream = CreateBundle(compressedMetadata, metadata.Length + declaredSizeAdjustment, payload, compressionType);
		using FileStreamBundleFile bundle = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => bundle.Read(stream)));
	}

	[Test]
	[Arguments(CompressionType.Lz4)]
	[Arguments(CompressionType.Lz4HC)]
	public async Task RejectsMalformedLz4Metadata(CompressionType compressionType)
	{
		using SmartStream stream = CreateBundle([0, 0, 0], 24, [], compressionType);
		using FileStreamBundleFile bundle = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => bundle.Read(stream)));
	}

	private static byte[] CreateMetadata(int payloadLength)
	{
		using MemoryStream stream = new();
		using EndianWriter writer = new(stream, EndianType.BigEndian);
		new Hash128().Write(writer);
		writer.Write(1);
		writer.Write((uint)payloadLength);
		writer.Write((uint)payloadLength);
		writer.Write((ushort)CompressionType.None);
		writer.Write(2);
		new FileStreamNode { Offset = 0, Size = 3, Path = "assets/first.asset" }.Write(writer);
		new FileStreamNode { Offset = 3, Size = payloadLength - 3, Path = "assets/second.asset" }.Write(writer);
		return stream.ToArray();
	}

	private static byte[] Compress(byte[] metadata, LZ4Level level)
	{
		byte[] compressed = new byte[LZ4Codec.MaximumOutputSize(metadata.Length)];
		int compressedSize = LZ4Codec.Encode(metadata, compressed, level);
		if (compressedSize <= 0)
		{
			throw new InvalidOperationException("Failed to compress test metadata.");
		}
		return compressed.AsSpan(0, compressedSize).ToArray();
	}

	private static SmartStream CreateBundle(byte[] metadata, int uncompressedMetadataSize, byte[] payload, CompressionType compressionType)
	{
		FileStreamBundleHeader header = new()
		{
			Version = BundleVersion.BF_2022_2,
			UnityWebBundleVersion = "5.x.x",
			UnityWebMinimumRevision = "2022.3.0f1",
			CompressedBlocksInfoSize = metadata.Length,
			UncompressedBlocksInfoSize = uncompressedMetadataSize,
			Flags = BundleFlags.BlocksAndDirectoryInfoCombined,
			CompressionType = compressionType,
		};
		using MemoryStream stream = new();
		header.Write(stream);
		long metadataPosition = (stream.Position + 15) & ~15L;
		header.Size = metadataPosition + metadata.Length + payload.Length;
		stream.Position = 0;
		header.Write(stream);
		stream.Position = metadataPosition;
		stream.Write(metadata);
		stream.Write(payload);
		return SmartStream.CreateMemory(stream.ToArray());
	}
}
