using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.Exceptions;
using AssetRipper.IO.Files.Extensions;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using K4os.Compression.LZ4;
using System.Buffers;

namespace AssetRipper.IO.Files.BundleFiles.FileStream;

public sealed class FileStreamBundleFile : FileContainer
{
	private const int MaximumInMemoryMetadataSize = 50 * 1024 * 1024;
	public FileStreamBundleHeader Header { get; } = new();
	public BlocksInfo BlocksInfo { get; private set; } = new();
	public DirectoryInfo<FileStreamNode> DirectoryInfo { get; set; } = new();

	public FileStreamBundleFile()
	{
	}

	public FileStreamBundleFile(string filePath, FileSystem fileSystem)
	{
		using SmartStream stream = SmartStream.OpenRead(filePath, fileSystem);
		Read(stream);
	}

	public override void Read(SmartStream stream)
	{
		long basePosition = stream.Position;
		Header.Read(stream);
		long headerSize = stream.Position - basePosition;
		ReadFileStreamMetadata(stream, basePosition);//ReadBlocksInfoAndDirectory
		ReadFileStreamData(stream, basePosition, headerSize);//ReadBlocks and ReadFiles
	}

	public override void Write(Stream stream)
	{
		long basePosition = stream.Position;
		Header.Write(stream);
		long headerSize = stream.Position - basePosition;
		WriteFileStreamMetadata(stream, basePosition);
		WriteFileStreamData(stream, basePosition, headerSize);
	}

	private void ReadFileStreamMetadata(Stream stream, long basePosition)
	{
		if (Header.CompressedBlocksInfoSize < 0 || Header.UncompressedBlocksInfoSize < 0)
		{
			throw new InvalidDataException("Bundle metadata sizes cannot be negative.");
		}

		if (Header.Version >= BundleVersion.BF_LargeFilesSupport)
		{
			stream.Align(16);
		}
		if (Header.Flags.GetBlocksInfoAtTheEnd())
		{
			stream.Position = GetBlocksInfoPosition(basePosition, Header.Size, Header.CompressedBlocksInfoSize, stream.Length);
		}
		if (stream.Position < 0 || stream.Position > stream.Length
			|| Header.CompressedBlocksInfoSize > stream.Length - stream.Position)
		{
			throw new InvalidDataException("Compressed bundle metadata exceeds the available stream.");
		}

		CompressionType metaCompression = Header.Flags.GetCompression();
		if (metaCompression == CompressionType.None
			&& Header.CompressedBlocksInfoSize != Header.UncompressedBlocksInfoSize)
		{
			throw new InvalidDataException("Uncompressed bundle metadata has mismatched compressed and uncompressed sizes.");
		}
		switch (metaCompression)
		{
			case CompressionType.None:
				{
					ReadMetadata(stream, Header.UncompressedBlocksInfoSize);
				}
				break;

			case CompressionType.Lzma:
				{
					using SmartStream uncompressedStream = Header.UncompressedBlocksInfoSize <= MaximumInMemoryMetadataSize
						? SmartStream.CreateMemory()
						: SmartStream.CreateTemp();
					LzmaCompression.DecompressLzmaStream(stream, Header.CompressedBlocksInfoSize, uncompressedStream, Header.UncompressedBlocksInfoSize);

					uncompressedStream.Position = 0;
					ReadMetadata(uncompressedStream, Header.UncompressedBlocksInfoSize);
				}
				break;

			case CompressionType.Lz4:
			case CompressionType.Lz4HC:
				{
					if (Header.UncompressedBlocksInfoSize <= MaximumInMemoryMetadataSize
						&& Header.CompressedBlocksInfoSize <= MaximumInMemoryMetadataSize)
					{
						byte[] uncompressedBytes = ArrayPool<byte>.Shared.Rent(Header.UncompressedBlocksInfoSize);
						try
						{
							Lz4Compression.DecompressBlock(stream, Header.CompressedBlocksInfoSize, uncompressedBytes.AsSpan(0, Header.UncompressedBlocksInfoSize));
							using MemoryStream metadataStream = new(uncompressedBytes, 0, Header.UncompressedBlocksInfoSize, writable: false);
							ReadMetadata(metadataStream, Header.UncompressedBlocksInfoSize);
						}
						catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
						{
							throw new InvalidDataException("The LZ4 bundle metadata is invalid.", exception);
						}
						finally
						{
							ArrayPool<byte>.Shared.Return(uncompressedBytes);
						}
						break;
					}

					using SmartStream fallbackStream = Header.UncompressedBlocksInfoSize <= MaximumInMemoryMetadataSize
						? SmartStream.CreateMemory()
						: SmartStream.CreateTemp();
					try
					{
						Lz4Compression.DecompressBlock(stream, Header.CompressedBlocksInfoSize, fallbackStream, Header.UncompressedBlocksInfoSize);
					}
					catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
					{
						throw new InvalidDataException("The LZ4 bundle metadata is invalid.", exception);
					}
					fallbackStream.Position = 0;
					ReadMetadata(fallbackStream, Header.UncompressedBlocksInfoSize);
				}
				break;

			case CompressionType.Lzham:
				using (SmartStream uncompressedStream = Header.UncompressedBlocksInfoSize <= MaximumInMemoryMetadataSize
					? SmartStream.CreateMemory()
					: SmartStream.CreateTemp())
				{
					try
					{
						Lz4Compression.DecompressBlock(stream, Header.CompressedBlocksInfoSize, uncompressedStream,
							Header.UncompressedBlocksInfoSize, isArknightsCustom: true);
					}
					catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
					{
						UnsupportedBundleDecompression.ThrowLzham(NameFixed, exception);
					}
					uncompressedStream.Position = 0;
					ReadMetadata(uncompressedStream, Header.UncompressedBlocksInfoSize);
				}
				break;

			case CompressionType.ArknightsCustom:
				using (SmartStream uncompressedStream = Header.UncompressedBlocksInfoSize <= MaximumInMemoryMetadataSize
					? SmartStream.CreateMemory()
					: SmartStream.CreateTemp())
				{
					try
					{
						Lz4Compression.DecompressBlock(stream, Header.CompressedBlocksInfoSize, uncompressedStream,
							Header.UncompressedBlocksInfoSize, isArknightsCustom: true);
					}
					catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
					{
						throw new InvalidDataException($"The Arknights custom LZ4 metadata block is invalid. File: {NameFixed}", exception);
					}
					uncompressedStream.Position = 0;
					ReadMetadata(uncompressedStream, Header.UncompressedBlocksInfoSize);
				}
				break;

			default:
				UnsupportedBundleDecompression.Throw(NameFixed, metaCompression);
				break;
		}
	}


	internal static long GetBlocksInfoPosition(long basePosition, long bundleSize, int compressedSize, long streamLength)
	{
		if (basePosition < 0 || basePosition > streamLength || bundleSize < 0 || compressedSize < 0
			|| compressedSize > bundleSize)
		{
			throw new InvalidDataException("Invalid bundle size or compressed metadata size.");
		}

		long metadataPosition;
		try
		{
			metadataPosition = checked(basePosition + bundleSize - compressedSize);
		}
		catch (OverflowException exception)
		{
			throw new InvalidDataException("Bundle metadata offset exceeds the supported range.", exception);
		}

		if (metadataPosition < basePosition || metadataPosition > streamLength)
		{
			throw new InvalidDataException("Bundle metadata offset is outside the bundle stream.");
		}
		return metadataPosition;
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
			BlocksInfo = BlocksInfo.Read(reader, Header.Version, metadataEnd);
			if (Header.Flags.GetBlocksAndDirectoryInfoCombined())
			{
				DirectoryInfo = DirectoryInfo<FileStreamNode>.Read(reader, FileStreamNode.MinimumSerializedSize, metadataEnd, FileStreamNode.Read);
			}
		}
		if (metadataSize > 0)
		{
			long metadataBytesRead = stream.Position - metadataPosition;
			if (metadataBytesRead == metadataSize)
			{
				// Note: metadataSize might not be a multiple of 4
			}
			else if ((metadataPosition % 4 == 0) && (metadataSize % 4 == 0) && (((metadataBytesRead + 3) & ~3) == metadataSize))
			{
				// The stream needed to be aligned to 4 bytes.
				// https://github.com/AssetRipper/AssetRipper/issues/1470
				// In my testing, there didn't seem to be any indicator (eg in Header.Flags) that the stream needed to be aligned to 4 bytes.
				// We just need to check if aligning the stream to 4 bytes would make the bytes read equal to the metadata size.
			}
			else
			{
				throw new Exception($"Read {stream.Position - metadataPosition} but expected {metadataSize} while reading bundle metadata");
			}
		}
	}

	private void ReadFileStreamData(SmartStream stream, long basePosition, long headerSize)
	{
		if (Header.Flags.GetBlocksInfoAtTheEnd())
		{
			stream.Position = basePosition + headerSize;
			if (Header.Version >= BundleVersion.BF_LargeFilesSupport)
			{
				stream.Align(16);
			}
		}
		if (Header.Flags.GetBlockInfoNeedPaddingAtStart())
		{
			stream.Align(16);
		}

		using BundleFileBlockReader blockReader = new BundleFileBlockReader(stream, BlocksInfo);
		foreach (FileStreamNode entry in DirectoryInfo.Nodes)
		{
			try
			{
				using SmartStream entryStream = blockReader.ReadEntry(entry);
				AddResourceFile(new ResourceFile(entryStream, FilePath, entry.Path));
			}
			catch (Exception ex)
			{
				AddFailedFile(new FailedFile()
				{
					Name = entry.Path,
					FilePath = FilePath,
					StackTrace = ex.ToString(),
				});
			}
		}
	}

	private void WriteFileStreamMetadata(Stream stream, long basePosition)
	{
		if (Header.Version >= BundleVersion.BF_LargeFilesSupport)
		{
			stream.Align(16);
		}
		if (Header.Flags.GetBlocksInfoAtTheEnd())
		{
			stream.Position = basePosition + (Header.Size - Header.CompressedBlocksInfoSize);
		}

		CompressionType metaCompression = Header.Flags.GetCompression();
		switch (metaCompression)
		{
			case CompressionType.None:
				{
					WriteMetadata(stream, Header.UncompressedBlocksInfoSize);
				}
				break;

			case CompressionType.Lzma:
				throw new NotImplementedException(nameof(CompressionType.Lzma));

			//These cases will likely need to be separated.
			case CompressionType.Lz4:
			case CompressionType.Lz4HC:
				{
					//These should be set after doing this calculation instead of before
					int uncompressedSize = Header.UncompressedBlocksInfoSize;
					int compressedSize = Header.CompressedBlocksInfoSize;

					byte[] uncompressedBytes = new byte[uncompressedSize];
					WriteMetadata(new MemoryStream(uncompressedBytes), uncompressedSize);
					byte[] compressedBytes = new byte[compressedSize];
					int bytesWritten = LZ4Codec.Encode(uncompressedBytes, compressedBytes, LZ4Level.L00_FAST);
					if (bytesWritten != compressedSize)
					{
						throw new Exception($"Incorrect number of bytes written. {bytesWritten} instead of {compressedSize} for {compressedBytes.Length} compressed bytes");
					}
					new BinaryWriter(stream).Write(compressedBytes);
				}
				break;

			default:
				throw new NotSupportedException($"Bundle compression '{metaCompression}' isn't supported");
		}
	}

	private void WriteMetadata(Stream stream, int metadataSize)
	{
		long metadataPosition = stream.Position;
		using (EndianWriter writer = new EndianWriter(stream, EndianType.BigEndian))
		{
			BlocksInfo.Write(writer, Header.Version);
			if (Header.Flags.GetBlocksAndDirectoryInfoCombined())
			{
				DirectoryInfo.Write(writer);
			}
		}
		if (metadataSize > 0)
		{
			if (stream.Position - metadataPosition != metadataSize)
			{
				throw new Exception($"Wrote {stream.Position - metadataPosition} but expected {metadataSize} while writing bundle metadata");
			}
		}
	}

	private void WriteFileStreamData(Stream stream, long basePosition, long headerSize)
	{
		if (Header.Flags.GetBlocksInfoAtTheEnd())
		{
			stream.Position = basePosition + headerSize;
			if (Header.Version >= BundleVersion.BF_LargeFilesSupport)
			{
				stream.Align(16);
			}
		}
		if (Header.Flags.GetBlockInfoNeedPaddingAtStart())
		{
			stream.Align(16);
		}

		if (DirectoryInfo.Nodes.Length == 0)
		{
			return;
		}

		throw new NotImplementedException();
	}
}
