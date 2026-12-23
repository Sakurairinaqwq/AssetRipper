using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;

namespace AssetRipper.IO.Files.Tests;

internal sealed class SerializedFileEmbeddedWriteTests
{
	[Test]
	[Arguments(FormatVersion.Unknown_8, EndianType.LittleEndian)]
	[Arguments(FormatVersion.Unknown_8, EndianType.BigEndian)]
	[Arguments(FormatVersion.Unknown_14, EndianType.LittleEndian)]
	[Arguments(FormatVersion.Unknown_14, EndianType.BigEndian)]
	[Arguments(FormatVersion.LargeFilesSupport, EndianType.LittleEndian)]
	[Arguments(FormatVersion.LargeFilesSupport, EndianType.BigEndian)]
	[Arguments(FormatVersion.SharedSubtreeSupport, EndianType.LittleEndian)]
	[Arguments(FormatVersion.SharedSubtreeSupport, EndianType.BigEndian)]
	public async Task DirectEmbeddedWriteUsesFileRelativeAlignment(FormatVersion generation, EndianType endianType)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = generation,
			Version = new UnityVersion(2022, 3),
			EndianType = endianType,
			HasTypeTree = false,
			UserInformation = "direct-embedded-write",
		};
		builder.Objects.Add(new() { FileID = 7, SerializedTypeIndex = -1, ObjectData = [1, 2, 3] });
		builder.Objects.Add(new() { FileID = 9, SerializedTypeIndex = -1, ObjectData = [4, 5, 6, 7, 8] });
		SerializedFile file = builder.Build();
		using SmartStream standalone = SmartStream.CreateMemory();
		file.Write(standalone);
		byte[] expected = standalone.ToArray();

		foreach (int prefixLength in new[] { 1, 13, 16 })
		{
			using SmartStream embedded = SmartStream.CreateMemory();
			byte[] prefix = Enumerable.Repeat((byte)0xCD, prefixLength).ToArray();
			embedded.Write(prefix);
			file.Write(embedded);
			byte[] written = embedded.ToArray();

			await Assert.That(written.AsSpan(0, prefixLength).SequenceEqual(prefix)).IsTrue();
			await Assert.That(written.AsSpan(prefixLength).SequenceEqual(expected)).IsTrue();
			await Assert.That(embedded.Position).IsEqualTo(prefixLength + (long)expected.Length);

			embedded.Position = prefixLength;
			SerializedFile read = SerializedFileScheme.Default.Read(embedded, "", "");
			await Assert.That(read.Objects[0].ObjectData.SequenceEqual(builder.Objects[0].ObjectData)).IsTrue();
			await Assert.That(read.Objects[1].ObjectData.SequenceEqual(builder.Objects[1].ObjectData)).IsTrue();
			await Assert.That(embedded.CanWrite).IsTrue();
		}
	}
}
