using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;
using AssetRipper.IO.Files.Streams.Smart;
using System.Buffers.Binary;
using System.Text;

namespace AssetRipper.IO.Files.Tests;

internal class TypeTreeValidationTests
{
	[Test]
	[Arguments(FormatVersion.RefactorTypeData)]
	[Arguments(FormatVersion.TypeTreeNodeWithTypeFlags)]
	public async Task RejectsInlineNodeCountBeyondMetadata(FormatVersion generation)
	{
		(byte[] data, int nodeCountOffset) = CreateSerializedFile(generation);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(nodeCountOffset), 64);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsBlobNodeCountBeyondDeclaredBlob()
	{
		(byte[] data, int nodeCountOffset) = CreateSerializedFile(FormatVersion.ExtractedTypeTreeSupport);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(nodeCountOffset), 64);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsBlobThatExtendsFromMetadataIntoObjectData()
	{
		(byte[] data, int nodeCountOffset) = CreateSerializedFile(FormatVersion.ExtractedTypeTreeSupport);
		using SmartStream headerStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(headerStream);
		long metadataEnd = headerStream.Position + header.MetadataSize;
		int blobStartOffset = nodeCountOffset - 8;
		int blobSizeOffset = nodeCountOffset - 12;
		uint blobSize = (uint)(metadataEnd - blobStartOffset + 100);
		await Assert.That((long)blobStartOffset + blobSize).IsLessThan(data.LongLength);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(blobSizeOffset), blobSize);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	[Arguments(0x7FFFFFFFu)]
	[Arguments(0x8000FFFFu)]
	public async Task RejectsTypeTreeStringOffsetsOutsideTheirTables(uint stringOffset)
	{
		(byte[] data, int nodeCountOffset) = CreateSerializedFile(FormatVersion.ExtractedTypeTreeSupport);
		int typeStringOffset = nodeCountOffset + 3 * sizeof(int);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(typeStringOffset), stringOffset);

		using SmartStream stream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(stream, "", "")));
	}

	[Test]
	public async Task RejectsLegacyTreeChildCountBeyondMetadata()
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.Unknown_8,
			Version = new(2020, 1),
			EndianType = EndianType.LittleEndian,
			HasTypeTree = true,
		};
		SerializedType type = new() { TypeID = 1 };
		type.OldType.Nodes.Add(new("GameObject", "Base", 0, false));
		builder.Types.Add(type);
		using SmartStream writeStream = SmartStream.CreateMemory();
		builder.Build().Write(writeStream);
		byte[] data = writeStream.ToArray();
		using SmartStream readStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(readStream);
		readStream.Position = header.FileSize - header.MetadataSize;
		using EndianReader reader = new(readStream, EndianType.LittleEndian);
		reader.ReadByte(); // Endian flag.
		reader.ReadStringZeroTerm(); // Unity version.
		reader.ReadUInt32(); // Platform.
		reader.ReadInt32(); // Type count.
		reader.ReadInt32(); // Type ID.
		int childCountOffset = (int)reader.BaseStream.Position
			+ Encoding.UTF8.GetByteCount("GameObject") + 1
			+ Encoding.UTF8.GetByteCount("Base") + 1
			+ sizeof(int) * 5;
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(childCountOffset), int.MaxValue);

		using SmartStream corruptedStream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(corruptedStream, "", "")));
	}

	[Test]
	public async Task RejectsLegacyTreeDepthBeyondSupportedLimit()
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.Unknown_8,
			Version = new(2020, 1),
			EndianType = EndianType.LittleEndian,
			HasTypeTree = true,
		};
		SerializedType type = new() { TypeID = 1 };
		type.OldType.Nodes.Add(new("GameObject", "Base", 0, false));
		builder.Types.Add(type);
		using SmartStream writeStream = SmartStream.CreateMemory();
		builder.Build().Write(writeStream);
		byte[] originalData = writeStream.ToArray();

		using SmartStream readStream = SmartStream.CreateMemory(originalData);
		SerializedFileHeader header = new();
		header.Read(readStream);
		readStream.Position = header.FileSize - header.MetadataSize;
		using EndianReader reader = new(readStream, EndianType.LittleEndian);
		reader.ReadByte(); // Endian flag.
		reader.ReadStringZeroTerm(); // Unity version.
		reader.ReadUInt32(); // Platform.
		reader.ReadInt32(); // Type count.
		reader.ReadInt32(); // Type ID.
		reader.ReadStringZeroTerm(); // Root type.
		reader.ReadStringZeroTerm(); // Root name.
		reader.BaseStream.Position += sizeof(int) * 5; // Root node fields.
		int childCountOffset = (int)reader.BaseStream.Position;

		const int ChildCount = byte.MaxValue + 1;
		const int ChildRecordSize = 26;
		byte[] childRecords = new byte[ChildCount * ChildRecordSize];
		for (int i = 0; i < ChildCount; i++)
		{
			int childCount = i + 1 < ChildCount ? 1 : 0;
			BinaryPrimitives.WriteInt32LittleEndian(childRecords.AsSpan(i * ChildRecordSize + 22), childCount);
		}

		int insertOffset = childCountOffset + sizeof(int);
		byte[] data = new byte[originalData.Length + childRecords.Length];
		originalData.AsSpan(0, insertOffset).CopyTo(data);
		childRecords.CopyTo(data, insertOffset);
		originalData.AsSpan(insertOffset).CopyTo(data.AsSpan(insertOffset + childRecords.Length));
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(childCountOffset), 1);
		header.MetadataSize += childRecords.Length;
		header.FileSize += childRecords.Length;
		using (MemoryStream headerStream = new(data, writable: true))
		{
			header.Write(headerStream);
		}

		using SmartStream corruptedStream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => SerializedFileScheme.Default.Read(corruptedStream, "", "")));
	}

	[Test]
	[Arguments(FormatVersion.RefactorTypeData)]
	[Arguments(FormatVersion.TypeTreeNodeWithTypeFlags)]
	[Arguments(FormatVersion.ExtractedTypeTreeSupport)]
	public async Task ReadsValidSingleNodeTreeAtDeclaredBoundary(FormatVersion generation)
	{
		byte[] data = CreateSerializedFile(generation).Data;
		using SmartStream stream = SmartStream.CreateMemory(data);
		SerializedFile file = SerializedFileScheme.Default.Read(stream, "", "");

		await Assert.That(file.Types[0].OldType.Nodes.Count).IsEqualTo(1);
		await Assert.That(file.Types[0].OldType.Nodes[0].Name).IsEqualTo("Base");
	}

	private static (byte[] Data, int NodeCountOffset) CreateSerializedFile(FormatVersion generation)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = generation,
			Version = new(2022, 1),
			EndianType = EndianType.LittleEndian,
			HasTypeTree = true,
		};
		SerializedType type = new() { TypeID = 1, ScriptTypeIndex = -1 };
		type.OldType.Nodes.Add(new("int", "Base", 0, false)
		{
			TypeStrOffset = 0x800000DE,
			NameStrOffset = 0x80000037,
		});
		if (generation == FormatVersion.ExtractedTypeTreeSupport)
		{
			type.OldType.BlobVersion = 23;
		}
		builder.Types.Add(type);
		builder.Objects.Add(new(type) { ObjectData = new byte[4096] });

		using SmartStream writeStream = SmartStream.CreateMemory();
		builder.Build().Write(writeStream);
		byte[] data = writeStream.ToArray();
		using SmartStream readStream = SmartStream.CreateMemory(data);
		SerializedFileHeader header = new();
		header.Read(readStream);
		using EndianReader reader = new(readStream, EndianType.LittleEndian);
		reader.ReadStringZeroTerm(); // Unity version.
		reader.ReadUInt32(); // Platform.
		reader.ReadBoolean(); // Type tree enabled.
		reader.ReadInt32(); // Type count.
		reader.ReadInt32(); // Type ID.
		reader.ReadBoolean(); // Stripped type.
		reader.ReadInt16(); // Script type index.
		reader.BaseStream.Position += 16; // Old type hash.
		if (generation == FormatVersion.ExtractedTypeTreeSupport)
		{
			reader.BaseStream.Position += 16; // Type tree content hash.
			reader.ReadUInt32(); // Blob size.
			reader.ReadUInt32(); // Blob magic.
			reader.ReadUInt32(); // Blob version.
		}
		return (data, (int)readStream.Position);
	}
}
