using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.IO;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;

namespace AssetRipper.IO.Files.Tests;

internal class LegacyTypeTreeBoundaryTests
{
	[Test]
	public async Task RejectsChildCountOutsideMetadataWithoutReadingPastBoundary()
	{
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.LittleEndian))
		{
			writer.WriteStringZeroTerm("Type");
			writer.WriteStringZeroTerm("Name");
			for (int i = 0; i < 5; i++)
			{
				writer.Write(0);
			}
			long metadataEnd = stream.Position;
			writer.Write(0); // Child count is present in the file but lies outside metadata.
			stream.Position = 0;

			using SerializedReader reader = new(stream, EndianType.LittleEndian, FormatVersion.Unknown_8, metadataEnd);
			TypeTree typeTree = new();
			await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => typeTree.Read(reader)));
			await Assert.That(stream.Position).IsEqualTo(metadataEnd);
		}
	}
}
