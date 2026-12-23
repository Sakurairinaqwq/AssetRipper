using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.BundleFiles.RawWeb.Raw;
using AssetRipper.IO.Files.BundleFiles.RawWeb.Web;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;

namespace AssetRipper.IO.Files.BundleFiles.RawWeb;

public abstract class RawWebBundleFile<THeader> : FileContainer where THeader : RawWebBundleHeader, new()
{
	internal const int MaxInMemoryWebChunkSize = 50 * 1024 * 1024;

	public THeader Header { get; } = new();
	public DirectoryInfo<RawWebNode> DirectoryInfo { get; set; } = new();

	public override void Read(SmartStream stream)
	{
		long basePosition = stream.Position;
		Header.Read(stream);
		long headerSize = stream.Position - basePosition;
		if (headerSize != Header.HeaderSize)
		{
			throw new Exception($"Read {headerSize} but expected {Header.HeaderSize} bytes while reading the raw/web bundle header.");
		}
		ReadRawWebMetadata(stream, out Stream dataStream, out long metadataOffset);//ReadBlocksAndDirectory
		try
		{
			ReadRawWebData(dataStream, metadataOffset);//also ReadBlocksAndDirectory
		}
		finally
		{
			if (!ReferenceEquals(dataStream, stream))
			{
				dataStream.Dispose();
			}
		}
	}

	public override void Write(Stream stream)
	{
		Header.Write(stream);
		throw new NotImplementedException();
	}

	private void ReadRawWebMetadata(Stream stream, out Stream dataStream, out long metadataOffset)
	{
		int metadataSize = RawWebBundleHeader.HasUncompressedBlocksInfoSize(Header.Version) ? Header.UncompressedBlocksInfoSize : 0;

		//These branches are collapsed by JIT
		if (typeof(THeader) == typeof(RawBundleHeader))
		{
			dataStream = stream;
			metadataOffset = stream.Position;
			ReadMetadata(dataStream, metadataSize);
		}
		else if (typeof(THeader) == typeof(WebBundleHeader))
		{
			// read only last chunk
			if (Header.Scenes.Length == 0)
			{
				throw new InvalidDataException("Web bundle does not contain a data chunk.");
			}
			BundleScene chunkInfo = Header.Scenes[^1];
			long compressedBytesRemaining = stream.Length - stream.Position;
			if (chunkInfo.CompressedSize > compressedBytesRemaining)
			{
				throw new InvalidDataException("Web bundle data chunk exceeds the available compressed stream.");
			}
			SmartStream decompressedStream = CreateWebChunkStream(chunkInfo.DecompressedSize);
			dataStream = decompressedStream;
			try
			{
				LzmaCompression.DecompressLzmaSizeStream(stream, chunkInfo.CompressedSize, dataStream);
				if (decompressedStream.Length != chunkInfo.DecompressedSize)
				{
					throw new InvalidDataException($"Web bundle data chunk decompressed to {decompressedStream.Length} bytes, but {chunkInfo.DecompressedSize} bytes were declared.");
				}

				metadataOffset = 0;
				dataStream.Position = 0;
				ReadMetadata(dataStream, metadataSize);
			}
			catch
			{
				decompressedStream.Dispose();
				throw;
			}
		}
		else
		{
			throw new Exception($"Unsupported bundle type '{typeof(THeader)}'");
		}
	}

	internal static SmartStream CreateWebChunkStream(uint decompressedSize)
	{
		return decompressedSize > MaxInMemoryWebChunkSize
			? SmartStream.CreateTemp()
			: SmartStream.CreateMemory();
	}

	private void ReadMetadata(Stream stream, int metadataSize)
	{
		if (metadataSize < 0)
		{
			throw new InvalidDataException("Bundle metadata size cannot be negative.");
		}
		long metadataPosition = stream.Position;
		if (metadataPosition < 0 || metadataPosition > stream.Length || metadataSize > stream.Length - metadataPosition)
		{
			throw new InvalidDataException("Bundle metadata range exceeds the available stream.");
		}
		long metadataEnd = metadataSize == 0 ? stream.Length : metadataPosition + metadataSize;
		using (EndianReader reader = new EndianReader(stream, EndianType.BigEndian))
		{
			int count = reader.ReadInt32();
			long remainingBytes = metadataEnd - reader.BaseStream.Position;
			if (count < 0 || remainingBytes < 0 || count > remainingBytes / RawWebNode.MinimumSerializedSize)
			{
				throw new InvalidDataException($"Invalid raw/web bundle node count: {count}.");
			}

			RawWebNode[] nodes = new RawWebNode[count];
			for (int i = 0; i < count; i++)
			{
				nodes[i] = RawWebNode.Read(reader, metadataEnd);
			}
			DirectoryInfo = new DirectoryInfo<RawWebNode> { Nodes = nodes };
			reader.AlignStream();
		}
		if (metadataSize > 0)
		{
			if (stream.Position - metadataPosition != metadataSize)
			{
				throw new Exception($"Read {stream.Position - metadataPosition} but expected {metadataSize} while reading bundle metadata");
			}
		}
	}

	private void ReadRawWebData(Stream stream, long metadataOffset)
	{
		foreach (RawWebNode entry in DirectoryInfo.Nodes)
		{
			if (metadataOffset < 0 || metadataOffset > stream.Length
				|| entry.Offset < 0 || entry.Size < 0
				|| entry.Offset > stream.Length - metadataOffset
				|| entry.Size > stream.Length - metadataOffset - entry.Offset
				|| entry.Size > Array.MaxLength)
			{
				throw new InvalidDataException($"Raw/web resource '{entry.Path}' exceeds the available data stream.");
			}

			long entryPosition = metadataOffset + entry.Offset;
			if (stream is SmartStream smartStream)
			{
				using SmartStream partialStream = smartStream.CreatePartial(entryPosition, entry.Size);
				AddResourceFile(new ResourceFile(partialStream, FilePath, entry.Path));
				continue;
			}

			byte[] buffer = new byte[(int)entry.Size];
			stream.Position = entryPosition;
			stream.ReadExactly(buffer);
			ResourceFile file = new ResourceFile(buffer, FilePath, entry.Path);
			AddResourceFile(file);
		}
	}
}
