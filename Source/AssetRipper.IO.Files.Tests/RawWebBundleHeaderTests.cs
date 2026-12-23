using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.BundleFiles.RawWeb.Raw;
using AssetRipper.IO.Files.BundleFiles.RawWeb;
using AssetRipper.IO.Files.BundleFiles.RawWeb.Web;
using AssetRipper.IO.Files.Streams.Smart;
using System.Buffers.Binary;
using System.Text;

namespace AssetRipper.IO.Files.Tests;

public class RawWebBundleHeaderTests
{
	[Test]
	public async Task RejectsSceneTableThatExceedsDeclaredHeaderEvenWhenPayloadHasRoom()
	{
		using MemoryStream stream = CreateHeader(sceneCount: 2, declaredHeaderSize: 48, appendPayload: true);
		using EndianReader reader = new(stream, EndianType.BigEndian);
		WebBundleHeader header = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => header.Read(reader)));
	}

	[Test]
	public async Task RejectsTruncatedHeaderBeforeAllocatingDeclaredSceneTable()
	{
		using MemoryStream stream = CreateHeader(sceneCount: int.MaxValue / (2 * BundleScene.SerializedSize),
			declaredHeaderSize: int.MaxValue, appendPayload: false, writeScenes: false);
		using EndianReader reader = new(stream, EndianType.BigEndian);
		WebBundleHeader header = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => header.Read(reader)));
		await Assert.That(header.Scenes.Length).IsEqualTo(0);
	}

	[Test]
	public async Task ReadsSceneTableWithinDeclaredHeader()
	{
		using MemoryStream stream = CreateHeader(sceneCount: 1, declaredHeaderSize: null, appendPayload: false);
		using EndianReader reader = new(stream, EndianType.BigEndian);
		WebBundleHeader header = new();

		header.Read(reader);

		await Assert.That(header.Scenes.Length).IsEqualTo(1);
		await Assert.That(header.Scenes[0].CompressedSize).IsEqualTo(100u);
		await Assert.That(header.Scenes[0].DecompressedSize).IsEqualTo(200u);
	}

	[Test]
	public async Task RejectsRawNodePathThatIsNotTerminatedWithinMetadata()
	{
		byte[] bytes = CreateRawBundleWithUnterminatedNodePath();
		using SmartStream stream = SmartStream.CreateMemory(bytes);
		RawBundleFile bundle = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => bundle.Read(stream)));
		long metadataEnd = (long)bundle.Header.HeaderSize + bundle.Header.UncompressedBlocksInfoSize;
		await Assert.That(stream.Position <= metadataEnd).IsTrue();
	}

	[Test]
	public async Task RejectsRawNodeDataRangeOutsideBundle()
	{
		byte[] bytes = CreateRawBundleWithNode("asset", offset: 100, size: 1);
		using SmartStream stream = SmartStream.CreateMemory(bytes);
		RawBundleFile bundle = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => bundle.Read(stream)));
	}

	[Test]
	public async Task ReadsRawResourcePayloadAtDeclaredOffset()
	{
		byte[] payload = [3, 1, 4, 1, 5];
		int metadataSize = AlignToFour(sizeof(int) + Encoding.UTF8.GetByteCount("asset") + 1 + 2 * sizeof(int));
		byte[] bytes = CreateRawBundleWithNode("asset", metadataSize, payload.Length, payload);
		using SmartStream stream = SmartStream.CreateMemory(bytes);
		RawBundleFile bundle = new();

		bundle.Read(stream);

		await Assert.That(bundle.ResourceFiles.Count).IsEqualTo(1);
		await Assert.That(bundle.ResourceFiles[0].ToByteArray().SequenceEqual(payload)).IsTrue();
	}

	[Test]
	public async Task RejectsWebBundleWithoutDataChunks()
	{
		using MemoryStream source = CreateHeader(sceneCount: 0, declaredHeaderSize: null, appendPayload: false);
		using SmartStream stream = SmartStream.CreateMemory(source.ToArray());
		WebBundleFile bundle = new();

		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() => bundle.Read(stream)));
	}

	[Test]
	public async Task LargeWebChunkUsesTemporaryStreamWithoutAllocatingPayload()
	{
		uint largeSize = (uint)RawWebBundleFile<WebBundleHeader>.MaxInMemoryWebChunkSize + 1;
		using SmartStream stream = RawWebBundleFile<WebBundleHeader>.CreateWebChunkStream(largeSize);

		await Assert.That(stream.StreamType).IsEqualTo(SmartStreamType.File);
		await Assert.That(stream.Length).IsEqualTo(0L);
	}

	private static MemoryStream CreateHeader(int sceneCount, int? declaredHeaderSize, bool appendPayload, bool writeScenes = true)
	{
		MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.WriteStringZeroTerm("UnityWeb");
			writer.Write((int)BundleVersion.BF_260_340);
			writer.WriteStringZeroTerm("u");
			writer.WriteStringZeroTerm("u");
			writer.Write(0u); // Minimum streamed bytes
			writer.Write(0); // Header size, patched below
			writer.Write(1); // Scenes to download before streaming
			writer.Write(sceneCount);
			for (int i = 0; writeScenes && i < sceneCount; i++)
			{
				writer.Write(100u);
				writer.Write(200u);
			}
			writer.Write(0u); // Complete file size
			writer.AlignStream();

			if (appendPayload)
			{
				writer.Write(new byte[256]);
			}
		}

		byte[] data = stream.ToArray();
		BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(21), declaredHeaderSize ?? data.Length - (appendPayload ? 256 : 0));
		MemoryStream result = new(data);
		return result;
	}

	private static byte[] CreateRawBundleWithUnterminatedNodePath()
	{
		MemoryStream stream = CreateRawBundleHeader(metadataSize: 16);
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.Write(1);
			writer.Write(Encoding.ASCII.GetBytes("aaaaaaaaaaaa"));
			writer.Write((byte)0);
			writer.Write(0);
			writer.Write(1);
		}

		byte[] data = stream.ToArray();
		return data;
	}

	private static byte[] CreateRawBundleWithNode(string path, int offset, int size, byte[]? payload = null)
	{
		int metadataSize = AlignToFour(sizeof(int) + Encoding.UTF8.GetByteCount(path) + 1 + 2 * sizeof(int));
		MemoryStream stream = CreateRawBundleHeader(metadataSize);
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.Write(1);
			writer.WriteStringZeroTerm(path);
			writer.Write(offset);
			writer.Write(size);
			writer.AlignStream();
			if (payload is not null)
			{
				writer.Write(payload);
			}
		}
		return stream.ToArray();
	}

	private static MemoryStream CreateRawBundleHeader(int metadataSize)
	{
		MemoryStream stream = new();
		int headerSizeOffset;
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			writer.WriteStringZeroTerm("UnityRaw");
			writer.Write((int)BundleVersion.BF_350_4x);
			writer.WriteStringZeroTerm("5.0.0");
			writer.WriteStringZeroTerm("5.0.0");
			writer.Write(0u);
			headerSizeOffset = (int)stream.Position;
			writer.Write(0);
			writer.Write(1);
			writer.Write(0);
			writer.Write(0u);
			writer.Write(metadataSize);
			writer.AlignStream();
		}

		BinaryPrimitives.WriteInt32BigEndian(stream.GetBuffer().AsSpan(headerSizeOffset, sizeof(int)), (int)stream.Length);
		return stream;
	}

	private static int AlignToFour(int value) => (value + 3) & ~3;
}
