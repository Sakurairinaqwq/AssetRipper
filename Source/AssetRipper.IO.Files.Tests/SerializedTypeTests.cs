using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.IO;
using AssetRipper.IO.Files.SerializedFiles.Parser;

namespace AssetRipper.IO.Files.Tests;

internal class SerializedTypeTests
{
	[Test]
	[Arguments(EndianType.LittleEndian)]
	[Arguments(EndianType.BigEndian)]
	public async Task GenerationSixteenWithoutUnityVersionReadsRecordWithoutScriptIndex(EndianType endianType)
	{
		SerializedTypeBase.Hash128 expectedHash = new(0x01234567, 0x89ABCDEF, 0x10203040, 0x50607080);
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, endianType))
		{
			writer.Write(1);
			writer.Write(true);
			for (int i = 0; i < 4; i++)
			{
				writer.Write(expectedHash[i]);
			}
			writer.Write(0xAABBCCDDu);
		}
		stream.Position = 0;
		using SerializedReader reader = new(stream, endianType, FormatVersion.RefactoredClassId);
		SerializedType type = new() { ScriptTypeIndex = 7 };

		type.Read(reader, hasTypeTree: false);

		await Assert.That(type.RawTypeID).IsEqualTo(1);
		await Assert.That(type.IsStrippedType).IsTrue();
		await Assert.That(type.ScriptTypeIndex).IsEqualTo((short)-1);
		await Assert.That(type.OldTypeHash).IsEqualTo(expectedHash);
		await Assert.That(reader.ReadUInt32()).IsEqualTo(0xAABBCCDDu);
	}

	[Test]
	[Arguments(EndianType.LittleEndian)]
	[Arguments(EndianType.BigEndian)]
	public async Task GenerationSixteenWithoutUnityVersionWritesRecordWithoutScriptIndex(EndianType endianType)
	{
		SerializedType type = new()
		{
			RawTypeID = 1,
			IsStrippedType = true,
			ScriptTypeIndex = 7,
			ScriptID = new(0xFFEEDDCC, 0xBBAA9988, 0x77665544, 0x33221100),
			OldTypeHash = new(0x01234567, 0x89ABCDEF, 0x10203040, 0x50607080),
		};
		using MemoryStream expectedStream = new();
		using (EndianWriter expectedWriter = new(expectedStream, endianType))
		{
			expectedWriter.Write(1);
			expectedWriter.Write(true);
			SerializedTypeBase.Hash128 expectedHash = type.OldTypeHash;
			for (int i = 0; i < 4; i++)
			{
				expectedWriter.Write(expectedHash[i]);
			}
		}
		using MemoryStream stream = new();
		using SerializedWriter writer = new(stream, endianType, FormatVersion.RefactoredClassId, default);

		type.Write(writer, hasTypeTree: false);

		await Assert.That(stream.ToArray().SequenceEqual(expectedStream.ToArray())).IsTrue();
	}
}
