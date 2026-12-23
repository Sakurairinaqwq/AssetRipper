using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.BundleFiles.FileStream;
using AssetRipper.IO.Files.Exceptions;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;

namespace AssetRipper.IO.Files.Tests;

public class FileStreamTests
{
	[Test]
	[Arguments(BundleVersion.BF_260_340, "3.4.0")]
	[Arguments(BundleVersion.BF_350_4x, "4.2.0")]
	[Arguments(BundleVersion.BF_520a1, "5.2.0a1")]
	[Arguments(BundleVersion.BF_520aunk, "5.2.0a10")]
	[Arguments(BundleVersion.BF_520_x, "5.3.0f1")]
	[Arguments(BundleVersion.BF_520_x, "2018.4.40f1")]
	[Arguments(BundleVersion.BF_LargeFilesSupport, "2022.1.0f1")]
	[Arguments(BundleVersion.BF_LargeFilesSupport, "2022.1.10f1")]
	[Arguments(BundleVersion.BF_2022_2, "2022.2.0f1")]
	[Arguments(BundleVersion.BF_StorageBlockOffsets, "6000.7.0b2")]
	public async Task ReadIsSymmetricToWriteForEmptyBundle(BundleVersion bundleVersion, string unityVersion)
	{
		FileStreamBundleScheme scheme = new();
		FileStreamBundleFile bundle = MakeEmptyBundle(bundleVersion, unityVersion);
		using SmartStream stream = SmartStream.CreateMemory();

		bundle.Write(stream);
		long positionAfterWrite = stream.Position;
		stream.Position = 0;

		{
			await Assert.That(positionAfterWrite).IsGreaterThan(0);
			await Assert.That(scheme.CanRead(stream)).IsTrue();
		}

		FileStreamBundleFile readBundle = scheme.Read(stream, bundle.FilePath, bundle.Name);
		long positionAfterRead = stream.Position;

		{
			await Assert.That(readBundle.Header).IsEqualTo(bundle.Header);
			await Assert.That(positionAfterRead).IsEqualTo(positionAfterWrite);
		}
	}

	[Test]
	[Arguments(1)]
	[Arguments(2)]
	public async Task UnityFS9ReadsBlocksAtTheirStoredOffsets(int blockCount)
	{
		using SmartStream stream = SmartStream.CreateMemory();
		using EndianWriter writer = new(stream, EndianType.BigEndian);
		int metadataSize = 16 + 4 + 18 * blockCount + 4 + 22;
		new FileStreamBundleHeader
		{
			Version = BundleVersion.BF_StorageBlockOffsets,
			Flags = BundleFlags.BlocksAndDirectoryInfoCombined,
			UncompressedBlocksInfoSize = metadataSize,
			CompressedBlocksInfoSize = metadataSize,
		}.Write(writer);
		stream.Position = (stream.Position + 15) & ~15L;
		writer.Write(new byte[16]);
		writer.Write(blockCount);
		for (int i = 0; i < blockCount; i++)
		{
			writer.Write(2u);
			writer.Write(2u);
			writer.Write((ushort)0);
			writer.Write(2L + i * 4);
		}
		writer.Write(1);
		new FileStreamNode { Path = "x", Offset = 1, Size = 2 * blockCount - 1 }.Write(writer);
		writer.Write(new byte[] { 0, 0, 1, 2, 0, 0, 3, 4 });

		stream.Position = 0;
		using FileStreamBundleFile bundle = new();
		bundle.Read(stream);
		byte[] expected = blockCount == 1 ? [2] : [2, 3, 4];
		await Assert.That(bundle.ResourceFiles.Single().ToByteArray().SequenceEqual(expected)).IsTrue();
	}

	[Test]
	public async Task ReadsPublishedArknightsCustomCompressionBundle()
	{
		const string resourceName = "AssetRipper.IO.Files.Tests.Samples.arknights-2.5.04-custom-compression.unityfs";
		using Stream fixture = typeof(FileStreamTests).Assembly.GetManifestResourceStream(resourceName)
			?? throw new InvalidOperationException($"Missing embedded UnityFS fixture {resourceName}.");
		using MemoryStream fixtureBytes = new();
		fixture.CopyTo(fixtureBytes);
		byte[] input = fixtureBytes.ToArray();
		await Assert.That(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input)))
			.IsEqualTo("5B4581AABFD58FFF63017E178536CEEC2A7CE8CBB93E4ABAF16D3B42E98F6305");

		using SmartStream stream = SmartStream.CreateMemory(input);
		using FileStreamBundleFile bundle = new();
		bundle.Read(stream);

		await Assert.That(bundle.BlocksInfo.StorageBlocks.Length).IsGreaterThan(1);
		await Assert.That(bundle.BlocksInfo.StorageBlocks.All(block => block.CompressionType == CompressionType.Lzham)).IsTrue();
		await Assert.That(bundle.ResourceFiles.Count).IsEqualTo(1);
		byte[] mainData = bundle.ResourceFiles.Single().ToByteArray();
		await Assert.That(mainData.Length).IsGreaterThan(0);

		bundle.ReadContentsRecursively();
		await Assert.That(bundle.FetchSerializedFiles().Count()).IsGreaterThan(0);
		await Assert.That(bundle.FailedFiles).IsEmpty();
	}

	[Test]
	public async Task MalformedTypeFiveMetadataKeepsCustomCompressionDiagnostic()
	{
		FileStreamBundleHeader header = new()
		{
			Version = BundleVersion.BF_350_4x,
			UnityWebBundleVersion = "5.0.0",
			UnityWebMinimumRevision = "5.0.0",
			CompressedBlocksInfoSize = 1,
			UncompressedBlocksInfoSize = 1,
			CompressionType = CompressionType.ArknightsCustom,
		};
		using MemoryStream bundleData = new();
		header.Write(bundleData);
		header.Size = bundleData.Length + 1;
		bundleData.SetLength(0);
		header.Write(bundleData);
		bundleData.WriteByte(0x00);
		bundleData.Position = 0;

		using SmartStream stream = SmartStream.CreateMemory(bundleData.ToArray());
		using FileStreamBundleFile bundle = new();
		InvalidDataException? exception = null;
		try
		{
			bundle.Read(stream);
		}
		catch (InvalidDataException actual)
		{
			exception = actual;
		}

		await Assert.That(exception?.Message).Contains("Arknights custom LZ4 metadata block is invalid");
		await Assert.That(exception?.Message).DoesNotContain("LZHAM");
	}

	[Test]
	public async Task InvalidTypeFourMetadataReportsStandardLzhamUnsupported()
	{
		FileStreamBundleHeader header = new()
		{
			Version = BundleVersion.BF_350_4x,
			UnityWebBundleVersion = "5.0.0",
			UnityWebMinimumRevision = "5.0.0",
			CompressedBlocksInfoSize = 1,
			UncompressedBlocksInfoSize = 1,
			CompressionType = CompressionType.Lzham,
		};
		using MemoryStream bundleData = new();
		header.Write(bundleData);
		header.Size = bundleData.Length + 1;
		bundleData.SetLength(0);
		header.Write(bundleData);
		bundleData.WriteByte(0x00);
		bundleData.Position = 0;

		using SmartStream stream = SmartStream.CreateMemory(bundleData.ToArray());
		using FileStreamBundleFile bundle = new();
		await Assert.That(() => bundle.Read(stream)).Throws<UnsupportedBundleDecompression>();
	}

	[Test]
	public async Task BundleReadReleasesEntryReferenceAfterResourceFileTakesOwnership()
	{
		byte[] payload = [1, 3, 5, 7, 9];
		byte[] metadata;
		using (MemoryStream metadataStream = new())
		{
			using EndianWriter writer = new(metadataStream, EndianType.BigEndian);
			new Hash128().Write(writer);
			writer.Write(1);
			writer.Write((uint)payload.Length);
			writer.Write((uint)payload.Length);
			writer.Write((ushort)CompressionType.None);
			writer.Write(0L);
			writer.Write(1);
			new FileStreamNode { Offset = 0, Size = payload.Length, Path = "resource.bin" }.Write(writer);
			metadata = metadataStream.ToArray();
		}

		FileStreamBundleHeader header = new()
		{
			Version = BundleVersion.BF_StorageBlockOffsets,
			UnityWebBundleVersion = "5.x.x",
			UnityWebMinimumRevision = "6000.7.0b2",
			CompressedBlocksInfoSize = metadata.Length,
			UncompressedBlocksInfoSize = metadata.Length,
			Flags = BundleFlags.BlocksAndDirectoryInfoCombined,
		};
		using MemoryStream headerMeasure = new();
		header.Write(headerMeasure);
		long dataOffset = (headerMeasure.Length + 15) & ~15L;
		header.Size = dataOffset + metadata.Length + payload.Length;

		using SmartStream input = SmartStream.CreateTemp();
		header.Write(input);
		while (input.Position < dataOffset)
		{
			input.WriteByte(0);
		}
		input.Write(metadata);
		input.Write(payload);
		input.Position = 0;

		using FileStreamBundleFile bundle = new();
		bundle.Read(input);
		ResourceFile resource = bundle.ResourceFiles.Single();
		await Assert.That(input.RefCount).IsEqualTo(2);
		await Assert.That(resource.ToByteArray().SequenceEqual(payload)).IsTrue();

		resource.Dispose();
		await Assert.That(input.RefCount).IsEqualTo(1);
	}

	[Test]
	public async Task CompressTypeWorks()
	{
		FileStreamBundleHeader header = new();
		header.Flags = BundleFlags.BlockInfoNeedPaddingAtStart | BundleFlags.BlocksInfoAtTheEnd;
		await Assert.That(header.CompressionType).IsEqualTo(CompressionType.None);
		header.CompressionType = CompressionType.Lzma;

		{
			await Assert.That(header.CompressionType).IsEqualTo(CompressionType.Lzma);
			await Assert.That(header.Flags).IsEqualTo(BundleFlags.BlockInfoNeedPaddingAtStart | BundleFlags.BlocksInfoAtTheEnd | BundleFlags.CompressionBit1);
		}
		header.CompressionType = CompressionType.Lz4;

		{
			await Assert.That(header.CompressionType).IsEqualTo(CompressionType.Lz4);
			await Assert.That(header.Flags).IsEqualTo(BundleFlags.BlockInfoNeedPaddingAtStart | BundleFlags.BlocksInfoAtTheEnd | BundleFlags.CompressionBit2);
		}
	}

	[Test]
	[Arguments(BundleVersion.BF_2022_2, "00000004000000030002", 7L)]
	[Arguments(BundleVersion.BF_StorageBlockOffsets, "000000040000000300020000000100000008", 0x100000008L)]
	public async Task StorageBlockOffsetFollowsRecordVersion(BundleVersion version, string hex, long expectedOffset)
	{
		byte[] record = Convert.FromHexString(hex);
		using MemoryStream input = new(record);
		using EndianReader reader = new(input, EndianType.BigEndian);
		StorageBlock block = StorageBlock.Read(reader, version, implicitOffset: 7);
		await Assert.That(block.Offset).IsEqualTo(expectedOffset);

		using MemoryStream output = new();
		using EndianWriter writer = new(output, EndianType.BigEndian);
		block.Write(writer, version);
		await Assert.That(output.ToArray().SequenceEqual(record)).IsTrue();
	}

	[Test]
	public async Task RejectsStorageBlockRangeThatOverflowsOffset()
	{
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			new Hash128().Write(writer);
			writer.Write(1);
			writer.Write(1u);
			writer.Write(1u);
			writer.Write((ushort)0);
			writer.Write(long.MaxValue);
		}
		stream.Position = 0;
		using EndianReader reader = new(stream, EndianType.BigEndian);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => BlocksInfo.Read(reader, BundleVersion.BF_StorageBlockOffsets)));
	}

	[Test]
	public async Task RejectsStorageBlockCountThatUsesBytesBeyondDeclaredMetadata()
	{
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			new Hash128().Write(writer);
			writer.Write(2);
			for (int i = 0; i < 2; i++)
			{
				writer.Write(1u);
				writer.Write(1u);
				writer.Write((ushort)0);
				writer.Write((long)(i * 2));
			}
		}
		stream.Position = 0;
		using EndianReader reader = new(stream, EndianType.BigEndian);
		long metadataEnd = sizeof(long) * 2 + sizeof(int) + StorageBlock.GetSerializedSize(BundleVersion.BF_StorageBlockOffsets);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => BlocksInfo.Read(reader, BundleVersion.BF_StorageBlockOffsets, metadataEnd)));
	}

	[Test]
	public async Task RejectsDirectoryNodeCountThatUsesBytesBeyondDeclaredMetadata()
	{
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.Write(2);
			for (int i = 0; i < 2; i++)
			{
				writer.WriteStringZeroTerm("");
				writer.Write(0);
				writer.Write(0);
			}
		}
		stream.Position = 0;
		using EndianReader reader = new(stream, EndianType.BigEndian);
		long metadataEnd = sizeof(int) + 9;
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => AssetRipper.IO.Files.BundleFiles.DirectoryInfo<AssetRipper.IO.Files.BundleFiles.RawWeb.RawWebNode>.Read(reader, 9, metadataEnd)));
	}

	[Test]
	public async Task RejectsFileStreamNodePathThatIsNotTerminatedWithinMetadata()
	{
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.Write(1);
			writer.Write(0L);
			writer.Write(1L);
			writer.Write(0);
			writer.Write(new byte[] { (byte)'x', (byte)'y', (byte)'z', 0 });
		}
		stream.Position = 0;
		using EndianReader reader = new(stream, EndianType.BigEndian);
		long metadataEnd = sizeof(int) + 2 * sizeof(long) + sizeof(int) + 3;

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => AssetRipper.IO.Files.BundleFiles.DirectoryInfo<FileStreamNode>.Read(
			reader,
			FileStreamNode.MinimumSerializedSize,
			metadataEnd,
			FileStreamNode.Read)));
		await Assert.That(stream.Position <= metadataEnd).IsTrue();
	}

	[Test]
	public async Task RejectsImpossibleLz4MetadataDeclarationBeforeAllocatingOutput()
	{
		FileStreamBundleHeader header = new()
		{
			Version = BundleVersion.BF_350_4x,
			UnityWebBundleVersion = "5.0.0",
			UnityWebMinimumRevision = "5.0.0",
			CompressedBlocksInfoSize = 1,
			UncompressedBlocksInfoSize = int.MaxValue,
			CompressionType = CompressionType.Lz4,
		};
		using MemoryStream headerStream = new();
		header.Write(headerStream);
		header.Size = headerStream.Length + 1;
		using MemoryStream bundleStream = new();
		header.Write(bundleStream);
		bundleStream.WriteByte(0);
		using SmartStream stream = SmartStream.CreateMemory(bundleStream.ToArray());
		using FileStreamBundleFile bundle = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => bundle.Read(stream)));
	}

	[Test]
	public async Task RejectsBlocksInfoPositionBeforeEmbeddedBundleStart()
	{
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(
			() => FileStreamBundleFile.GetBlocksInfoPosition(basePosition: 100, bundleSize: 50, compressedSize: 60, streamLength: 200)));
	}

	[Test]
	[Arguments(BundleVersion.BF_2022_2, 32L)]
	[Arguments(BundleVersion.BF_StorageBlockOffsets, 40L)]
	public async Task BlockTableHonorsArrayAlignment(BundleVersion version, long expectedLength)
	{
		using MemoryStream stream = new();
		using AlignedWriter writer = new(stream);
		new BlocksInfo(new(), [new()]).Write(writer, version);
		await Assert.That(stream.Position).IsEqualTo(expectedLength);
		writer.Write(42);
		stream.Position = 0;
		using AlignedReader reader = new(stream);
		BlocksInfo.Read(reader, version);
		await Assert.That(reader.ReadInt32()).IsEqualTo(42);
	}

	private sealed class AlignedReader(Stream stream) : EndianReader(stream, EndianType.BigEndian, true);
	private sealed class AlignedWriter(Stream stream) : EndianWriter(stream, EndianType.BigEndian, true);

	private static FileStreamBundleFile MakeEmptyBundle(BundleVersion bundleVersion, string unityVersion)
	{
		FileStreamBundleFile bundle = new();
		FileStreamBundleHeader header = bundle.Header;
		header.Version = bundleVersion;
		header.UnityWebBundleVersion = "5.x.x";
		header.UnityWebMinimumRevision = unityVersion;
		return bundle;
	}
}
