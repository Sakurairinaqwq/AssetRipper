using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.IO;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.IO.Files.Streams.Smart;
using System.Buffers.Binary;
using System.Text;

namespace AssetRipper.IO.Files.Tests;

internal class ObjectInfoTests
{
	[Test]
	[Arguments(-1L)]
	[Arguments(long.MaxValue)]
	public async Task RejectsInvalidObjectDataOffset(long byteStart)
	{
		var serializedFile = CreateSerializedFile(FormatVersion.LargeFilesSupport, [1, 2, 3]);
		byte[] data = serializedFile.Data;
		int objectInfoOffset = serializedFile.ObjectInfoOffset;
		BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(objectInfoOffset + sizeof(long)), byteStart);
		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	[Arguments(FormatVersion.Unknown_8, -1)]
	[Arguments(FormatVersion.Unknown_8, int.MaxValue)]
	[Arguments(FormatVersion.StoresTypeDependencies, -1)]
	[Arguments(FormatVersion.StoresTypeDependencies, int.MaxValue)]
	[Arguments(FormatVersion.LargeFilesSupport, -1)]
	[Arguments(FormatVersion.LargeFilesSupport, int.MaxValue)]
	public async Task RejectsInvalidObjectDataSize(FormatVersion generation, int byteSize)
	{
		var serializedFile = CreateSerializedFile(generation, [1, 2, 3]);
		byte[] data = serializedFile.Data;
		int objectInfoOffset = serializedFile.ObjectInfoOffset;
		int sizeOffset = objectInfoOffset + GetFileIdSize(generation) + GetByteStartSize(generation);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeOffset), byteSize);
		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	[Arguments(FormatVersion.Unknown_8)]
	[Arguments(FormatVersion.StoresTypeDependencies)]
	[Arguments(FormatVersion.LargeFilesSupport)]
	public async Task RejectsObjectDataOffsetBeyondEndOfStream(FormatVersion generation)
	{
		var serializedFile = CreateSerializedFile(generation, [1, 2, 3]);
		byte[] data = serializedFile.Data;
		int objectInfoOffset = serializedFile.ObjectInfoOffset;
		Span<byte> byteStartData = data.AsSpan(objectInfoOffset + GetFileIdSize(generation));
		if (ObjectInfo.HasLargeFilesSupport(generation))
		{
			BinaryPrimitives.WriteInt64LittleEndian(byteStartData, data.LongLength + 1);
		}
		else
		{
			BinaryPrimitives.WriteUInt32LittleEndian(byteStartData, (uint)data.Length + 1);
		}
		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	[Arguments(FormatVersion.Unknown_8)]
	[Arguments(FormatVersion.StoresTypeDependencies)]
	[Arguments(FormatVersion.LargeFilesSupport)]
	public async Task AllowsEmptyObjectData(FormatVersion generation)
	{
		byte[] data = CreateSerializedFile(generation, []).Data;
		using SmartStream stream = SmartStream.CreateMemory(data);
		SerializedFile file = SerializedFileScheme.Default.Read(stream, "", "");
		await Assert.That(file.Objects[0].ObjectData.Length).IsEqualTo(0);
	}

	[Test]
	public async Task RejectsObjectDataRangeInsideTrailingMetadata()
	{
		const FormatVersion generation = FormatVersion.Unknown_8;
		(byte[] data, int objectInfoOffset, long dataOffset, long dataEnd) = CreateSerializedFile(generation, [1, 2, 3]);
		long byteStart = dataEnd - dataOffset;
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(objectInfoOffset + GetFileIdSize(generation)), (uint)byteStart);
		int sizeOffset = objectInfoOffset + GetFileIdSize(generation) + GetByteStartSize(generation);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeOffset), 1);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsMetadataArrayCountThatOnlyFitsObjectDataBytes()
	{
		const FormatVersion generation = FormatVersion.StoresTypeDependencies;
		byte[] data = CreateSerializedFile(generation, new byte[4096]).Data;
		int typeCountOffset = GetMetadataCountOffset(data, generation, 0);
		const int invalidCount = 64;
		using SmartStream headerStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(headerStream);
		long metadataEnd = headerStream.Position + header.MetadataSize;
		await Assert.That(data.Length - typeCountOffset - sizeof(int) >= invalidCount * sizeof(int)).IsTrue();
		await Assert.That(metadataEnd - typeCountOffset - sizeof(int) < invalidCount * sizeof(int)).IsTrue();
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(typeCountOffset), invalidCount);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsSharedSubtreeCountThatOnlyFitsObjectDataBytes()
	{
		const FormatVersion generation = FormatVersion.SharedSubtreeSupport;
		byte[] data = CreateSerializedFile(generation, new byte[4096]).Data;
		int sharedSubtreeCountOffset = GetMetadataCountOffset(data, generation, 5);
		const int invalidCount = 64;
		using SmartStream headerStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(headerStream);
		long metadataEnd = headerStream.Position + header.MetadataSize;
		await Assert.That(data.Length - sharedSubtreeCountOffset - sizeof(int) >= invalidCount * 20).IsTrue();
		await Assert.That(metadataEnd - sharedSubtreeCountOffset - sizeof(int) < invalidCount * 20).IsTrue();
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sharedSubtreeCountOffset), invalidCount);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task BoundsMetadataArraysAtDeclaredEndOfOldMetadata()
	{
		const FormatVersion generation = FormatVersion.Unknown_8;
		byte[] data = CreateSerializedFile(generation, [1, 2, 3]).Data;
		using SmartStream headerStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(headerStream);
		int typeCountOffset = GetMetadataCountOffset(data, generation, 0);
		Array.Resize(ref data, data.Length + 4096);
		const int invalidCount = 64;
		await Assert.That(data.Length - typeCountOffset - sizeof(int) >= invalidCount * sizeof(int)).IsTrue();
		await Assert.That(header.FileSize - typeCountOffset - sizeof(int) < invalidCount * sizeof(int)).IsTrue();
		await Assert.That(header.FileSize < data.Length).IsTrue();
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(typeCountOffset), invalidCount);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsObjectInfoCountThatOnlyFitsUsingOlderRecordSize()
	{
		const FormatVersion generation = FormatVersion.LargeFilesSupport;
		byte[] data = CreateSerializedFile(generation, []).Data;
		int objectInfoCountOffset = GetMetadataCountOffset(data, generation, 1);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(objectInfoCountOffset), 2);

		using SmartStream stream = SmartStream.CreateMemory(data);
		string? errorMessage = null;
		try
		{
			SerializedFileScheme.Default.Read(stream, "", "");
		}
		catch (InvalidDataException exception)
		{
			errorMessage = exception.Message;
		}
		await Assert.That(errorMessage).IsEqualTo("Invalid object info count: 2.");
	}

	[Test]
	public async Task MinimumObjectInfoSizeMatchesEverySupportedGeneration()
	{
		(FormatVersion Generation, int Size)[] expectedSizes =
		[
			(FormatVersion.Unsupported, 20),
			(FormatVersion.Unknown_2, 20),
			(FormatVersion.Unknown_3, 20),
			(FormatVersion.Unknown_5, 20),
			(FormatVersion.Unknown_6, 20),
			(FormatVersion.Unknown_7, 20),
			(FormatVersion.Unknown_8, 20),
			(FormatVersion.Unknown_9, 20),
			(FormatVersion.Unknown_10, 20),
			(FormatVersion.HasScriptTypeIndex, 20),
			(FormatVersion.Unknown_12, 20),
			(FormatVersion.HasTypeTreeHashes, 20),
			(FormatVersion.Unknown_14, 24),
			(FormatVersion.SupportsStrippedObject, 25),
			(FormatVersion.RefactoredClassId, 23),
			(FormatVersion.RefactorTypeData, 20),
			(FormatVersion.RefactorShareableTypeTreeData, 20),
			(FormatVersion.TypeTreeNodeWithTypeFlags, 20),
			(FormatVersion.SupportsRefObject, 20),
			(FormatVersion.StoresTypeDependencies, 20),
			(FormatVersion.LargeFilesSupport, 24),
			(FormatVersion.ExtractedTypeTreeSupport, 24),
			(FormatVersion.IndependentTypeTreeVersion, 24),
			(FormatVersion.ManagedReferenceRegistryFrame, 24),
			(FormatVersion.SharedSubtreeSupport, 24),
		];

		foreach ((FormatVersion generation, int expectedSize) in expectedSizes)
		{
			await Assert.That(ObjectInfo.GetMinimumSerializedSize(generation, longFileID: false)).IsEqualTo(expectedSize);
		}
	}

	[Test]
	public async Task MinimumLocalIdentifierSizeMatchesEverySupportedGeneration()
	{
		foreach (FormatVersion generation in Enum.GetValues<FormatVersion>())
		{
			int expectedSize = sizeof(int) + (generation >= FormatVersion.Unknown_14 ? sizeof(long) : sizeof(int));
			await Assert.That(LocalSerializedObjectIdentifier.GetMinimumSerializedSize(generation)).IsEqualTo(expectedSize);
		}
	}

	[Test]
	public async Task MinimumFileIdentifierSizeMatchesFormatGenerations()
	{
		(FormatVersion Generation, int Size)[] expectedSizes =
		[
			(FormatVersion.Unsupported, 1),
			(FormatVersion.Unknown_3, 1),
			(FormatVersion.Unknown_5, 21),
			(FormatVersion.Unknown_6, 22),
			(FormatVersion.SharedSubtreeSupport, 22),
		];

		foreach ((FormatVersion generation, int expectedSize) in expectedSizes)
		{
			await Assert.That(FileIdentifier.GetMinimumSerializedSize(generation)).IsEqualTo(expectedSize);
		}
	}

	[Test]
	public async Task FileIdentifierCountBoundMatchesFormatGenerationLayouts()
	{
		foreach ((FormatVersion Generation, int MinimumSize) testCase in new[]
		{
			(FormatVersion.Unknown_3, 1),
			(FormatVersion.Unknown_5, 21),
			(FormatVersion.Unknown_6, 22),
		})
		{
			long exactMetadataEnd = sizeof(int) + 2L * testCase.MinimumSize;
			await Assert.That(ReadFileIdentifierArray(testCase.Generation, 2, exactMetadataEnd).Length).IsEqualTo(2);
			await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => ReadFileIdentifierArray(testCase.Generation, 2, exactMetadataEnd - 1)));
		}
	}

	[Test]
	public async Task LocalIdentifierCountBoundUsesGenerationSpecificWidth()
	{
		foreach ((FormatVersion Generation, int MinimumSize) testCase in new[]
		{
			(FormatVersion.HasTypeTreeHashes, 8),
			(FormatVersion.Unknown_14, 12),
		})
		{
			long exactMetadataEnd = sizeof(int) + 2L * testCase.MinimumSize;
			await Assert.That(ReadLocalIdentifierCount(testCase.Generation, 2, exactMetadataEnd)).IsEqualTo(2);
			await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => ReadLocalIdentifierCount(testCase.Generation, 2, exactMetadataEnd - 1)));
		}
	}

	[Test]
	public async Task LocalIdentifierCountBoundIncludesLongIdentifierAlignment()
	{
		const FormatVersion generation = FormatVersion.Unknown_14;
		byte[] data = new byte[20];
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), 1);
		using SmartStream stream = SmartStream.CreateMemory(data);
		stream.Position = 2;
		using SerializedReader reader = new(stream, EndianType.LittleEndian, generation, metadataEnd: 18);

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => reader.ReadLocalSerializedObjectIdentifierArray()));
		await Assert.That(stream.Position).IsEqualTo(6);
	}

	[Test]
	public async Task RejectsTypeDependencyCountBeyondDeclaredMetadataEnd()
	{
		byte[] data = new byte[sizeof(int) * 3];
		BinaryPrimitives.WriteInt32LittleEndian(data, 2);
		using SmartStream stream = SmartStream.CreateMemory(data);
		using SerializedReader reader = new(stream, EndianType.LittleEndian, FormatVersion.StoresTypeDependencies, metadataEnd: sizeof(int) * 3 - 1);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => reader.ReadTypeDependencyArray()));
	}

	[Test]
	public async Task LongFileIDFlagAddsFourBytesOnlyForGenerationsSevenThroughThirteen()
	{
		foreach (FormatVersion generation in Enum.GetValues<FormatVersion>())
		{
			int expectedSize = ObjectInfo.GetMinimumSerializedSize(generation, longFileID: false);
			if (generation >= FormatVersion.Unknown_7 && generation < FormatVersion.Unknown_14)
			{
				expectedSize += sizeof(int);
			}
			await Assert.That(ObjectInfo.GetMinimumSerializedSize(generation, longFileID: true)).IsEqualTo(expectedSize);
		}
	}

	[Test]
	public async Task ObjectInfoCountBoundIncludesInitialAndInterRecordAlignment()
	{
		const FormatVersion generation = FormatVersion.SupportsStrippedObject;
		await Assert.That(ReadObjectInfoCount(generation, count: 2, countOffset: 0, metadataEnd: 57)).IsEqualTo(2);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => ReadObjectInfoCount(generation, count: 2, countOffset: 0, metadataEnd: 56)));
		await Assert.That(ReadObjectInfoCount(generation, count: 1, countOffset: 1, metadataEnd: 33)).IsEqualTo(1);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => ReadObjectInfoCount(generation, count: 1, countOffset: 1, metadataEnd: 32)));
	}

	[Test]
	public async Task ObjectInfoCountBoundMatchesRepresentativeGenerationLayouts()
	{
		(FormatVersion Generation, bool LongFileID, int RecordSize)[] cases =
		[
			(FormatVersion.Unknown_8, false, 20),
			(FormatVersion.Unknown_8, true, 24),
			(FormatVersion.RefactorTypeData, false, 20),
			(FormatVersion.LargeFilesSupport, false, 24),
		];

		foreach ((FormatVersion generation, bool longFileID, int recordSize) in cases)
		{
			long exactMetadataEnd = sizeof(int) + 2L * recordSize;
			await Assert.That(ReadObjectInfoCount(generation, count: 2, countOffset: 0, metadataEnd: exactMetadataEnd, longFileID: longFileID)).IsEqualTo(2);
			await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => ReadObjectInfoCount(generation, count: 2, countOffset: 0, metadataEnd: exactMetadataEnd - 1, longFileID: longFileID)));
		}
	}

	[Test]
	public async Task LongFileIDFlagRoundTripsObjectIdentifiers()
	{
		const long objectId = 0x123456789;
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.Unknown_8,
			Version = new(3, 4),
			EndianType = EndianType.LittleEndian,
			LongFileID = 1,
		};
		builder.Objects.Add(new() { FileID = objectId, SerializedTypeIndex = -1 });

		using SmartStream stream = SmartStream.CreateMemory();
		builder.Build().Write(stream);
		stream.Position = 0;
		SerializedFile file = SerializedFileScheme.Default.Read(stream, "", "");
		await Assert.That(file.LongFileID).IsEqualTo(1u);
		await Assert.That(file.Objects[0].FileID).IsEqualTo(objectId);

		using SmartStream roundTripStream = SmartStream.CreateMemory();
		file.Write(roundTripStream);
		roundTripStream.Position = 0;
		SerializedFile roundTripFile = SerializedFileScheme.Default.Read(roundTripStream, "", "");
		await Assert.That(roundTripFile.LongFileID).IsEqualTo(1u);
		await Assert.That(roundTripFile.Objects[0].FileID).IsEqualTo(objectId);
	}

	[Test]
	[Arguments(FormatVersion.RefactorTypeData)]
	[Arguments(FormatVersion.LargeFilesSupport)]
	public async Task RejectsObjectInfoWithOutOfRangeSerializedTypeIndex(FormatVersion generation)
	{
		var serializedFile = CreateSerializedFile(generation, []);
		byte[] data = serializedFile.Data;
		int objectInfoOffset = serializedFile.ObjectInfoOffset;
		int typeIndexOffset = objectInfoOffset + GetFileIdSize(generation) + GetByteStartSize(generation) + sizeof(int);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(typeIndexOffset), 0);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsNegativeModernSerializedTypeIndexInsteadOfUsingLegacyTypeId()
	{
		const FormatVersion generation = FormatVersion.RefactorTypeData;
		byte[] data = new byte[sizeof(long) + sizeof(uint) + sizeof(int) * 2];
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeof(long) + sizeof(uint) + sizeof(int)), -2);
		using SmartStream stream = SmartStream.CreateMemory(data);
		using SerializedReader reader = new(stream, EndianType.LittleEndian, generation, data.LongLength);
		ObjectInfo objectInfo = new();
		SerializedType[] types = [new() { TypeID = 0 }];

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(
			() => objectInfo.Read(reader, longFileID: false, types, dataOffset: 0, dataSize: 0)));
	}

	private static (byte[] Data, int ObjectInfoOffset, long DataOffset, long DataEnd) CreateSerializedFile(FormatVersion generation, byte[] objectData)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = generation,
			Version = new(2020, 1),
			EndianType = EndianType.LittleEndian,
			HasTypeTree = false,
		};
		builder.Objects.Add(new() { SerializedTypeIndex = -1, ObjectData = objectData });
		using SmartStream stream = SmartStream.CreateMemory();
		builder.Build().Write(stream);
		byte[] data = stream.ToArray();
		using SmartStream headerStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(headerStream);
		using SmartStream metadataStream = SmartStream.CreateMemory(data);
		if (SerializedFileMetadata.IsMetadataAtTheEnd(generation))
		{
			metadataStream.Position = header.FileSize - header.MetadataSize;
		}
		else
		{
			metadataStream.Position = headerStream.Position;
		}
		using EndianReader reader = new(metadataStream, EndianType.LittleEndian);
		if (SerializedFileMetadata.HasEndian(generation))
		{
			reader.ReadByte();
		}
		if (SerializedFileMetadata.HasSignature(generation))
		{
			reader.ReadStringZeroTerm();
		}
		if (SerializedFileMetadata.HasPlatform(generation))
		{
			reader.ReadUInt32();
		}
		if (SerializedFileMetadata.HasEnableTypeTree(generation))
		{
			reader.ReadBoolean();
		}
		reader.ReadInt32(); // Empty type array.
		if (SerializedFileMetadata.HasLongFileID(generation))
		{
			reader.ReadUInt32();
		}
		reader.ReadInt32(); // Object count.
		if (ObjectInfo.IsLongID(generation))
		{
			reader.AlignStream();
		}
		long dataEnd = SerializedFileMetadata.IsMetadataAtTheEnd(generation) ? header.FileSize - header.MetadataSize : header.FileSize;
		return (data, (int)metadataStream.Position, header.DataOffset, dataEnd);
	}

	private static int GetFileIdSize(FormatVersion generation) => ObjectInfo.IsLongID(generation) ? sizeof(long) : sizeof(int);
	private static int GetByteStartSize(FormatVersion generation) => ObjectInfo.HasLargeFilesSupport(generation) ? sizeof(long) : sizeof(uint);

	private static int ReadObjectInfoCount(FormatVersion generation, int count, int countOffset, long metadataEnd, bool longFileID = false)
	{
		byte[] data = new byte[(int)metadataEnd];
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(countOffset), count);
		using SmartStream stream = SmartStream.CreateMemory(data);
		stream.Position = countOffset;
		using SerializedReader reader = new(stream, EndianType.LittleEndian, generation, metadataEnd);
		int alignment = ObjectInfo.IsLongID(generation) ? sizeof(int) : 1;
		return reader.ReadCount(ObjectInfo.GetMinimumSerializedSize(generation, longFileID), "object info", alignment);
	}

	private static int ReadLocalIdentifierCount(FormatVersion generation, int count, long metadataEnd)
	{
		byte[] data = new byte[(int)metadataEnd];
		BinaryPrimitives.WriteInt32LittleEndian(data, count);
		using SmartStream stream = SmartStream.CreateMemory(data);
		using SerializedReader reader = new(stream, EndianType.LittleEndian, generation, metadataEnd);
		int alignment = ObjectInfo.IsLongID(generation) ? sizeof(int) : 1;
		return reader.ReadCount(LocalSerializedObjectIdentifier.GetMinimumSerializedSize(generation), "local serialized object identifier", alignment);
	}

	private static FileIdentifier[] ReadFileIdentifierArray(FormatVersion generation, int count, long metadataEnd)
	{
		byte[] data = new byte[(int)metadataEnd];
		BinaryPrimitives.WriteInt32LittleEndian(data, count);
		using SmartStream stream = SmartStream.CreateMemory(data);
		using SerializedReader reader = new(stream, EndianType.LittleEndian, generation, metadataEnd);
		return reader.ReadFileIdentifierArray();
	}

	private static int GetMetadataCountOffset(byte[] data, FormatVersion generation, int arrayIndex)
	{
		using SmartStream stream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(stream);
		if (SerializedFileMetadata.IsMetadataAtTheEnd(generation))
		{
			stream.Position = header.FileSize - header.MetadataSize;
		}
		using EndianReader reader = new(stream, EndianType.LittleEndian);
		if (SerializedFileMetadata.HasEndian(generation))
		{
			reader.ReadByte();
		}
		if (SerializedFileMetadata.HasSignature(generation))
		{
			reader.ReadStringZeroTerm();
		}
		if (SerializedFileMetadata.HasPlatform(generation))
		{
			reader.ReadUInt32();
		}
		if (SerializedFileMetadata.HasEnableTypeTree(generation))
		{
			reader.ReadBoolean();
		}
		if (arrayIndex == 0)
		{
			return (int)reader.BaseStream.Position;
		}

		int typeCount = reader.ReadInt32();
		if (typeCount != 0)
		{
			throw new InvalidOperationException("The count-offset fixture expects an empty type array.");
		}
		if (SerializedFileMetadata.HasLongFileID(generation))
		{
			reader.ReadUInt32();
		}
		if (arrayIndex == 1)
		{
			return (int)reader.BaseStream.Position;
		}

		int objectCount = reader.ReadInt32();
		for (int i = 0; i < objectCount; i++)
		{
			if (ObjectInfo.IsLongID(generation))
			{
				reader.AlignStream();
			}
			reader.BaseStream.Position += ObjectInfo.GetMinimumSerializedSize(generation, longFileID: false);
		}
		if (SerializedFileMetadata.HasScriptTypes(generation) && reader.ReadInt32() != 0)
		{
			throw new InvalidOperationException("The count-offset fixture expects an empty script type array.");
		}
		if (reader.ReadInt32() != 0)
		{
			throw new InvalidOperationException("The count-offset fixture expects an empty external array.");
		}
		if (SerializedFileMetadata.HasRefTypes(generation) && reader.ReadInt32() != 0)
		{
			throw new InvalidOperationException("The count-offset fixture expects an empty reference type array.");
		}
		if (arrayIndex == 5 && generation >= FormatVersion.SharedSubtreeSupport)
		{
			return (int)reader.BaseStream.Position;
		}
		throw new ArgumentOutOfRangeException(nameof(arrayIndex));
	}
}
