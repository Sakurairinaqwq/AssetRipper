using AssetRipper.IO.Files.CompressedFiles.Brotli;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using System.IO.Compression;

namespace AssetRipper.IO.Files.Tests;

public class BrotliFileTests
{
	[Test]
	public async Task ReadKeepsInputStreamOpen()
	{
		byte[] expected = [1, 2, 3, 4, 5];
		using SmartStream input = SmartStream.CreateMemory();
		using (BrotliStream compressor = new(input, CompressionLevel.Optimal, true))
		{
			compressor.Write(expected);
		}

		input.Position = 0;
		using BrotliFile file = new();
		file.Read(input);

		await Assert.That(input.IsNull).IsFalse();
		await Assert.That(file.UncompressedFile is ResourceFile).IsTrue();
		ResourceFile resourceFile = (ResourceFile)file.UncompressedFile!;
		await Assert.That(resourceFile.Stream.StreamType).IsEqualTo(SmartStreamType.File);
		await Assert.That(resourceFile.ToByteArray().SequenceEqual(expected)).IsTrue();
	}
}
