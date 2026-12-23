using AssetRipper.IO.Files.BundleFiles;
using AssetRipper.IO.Files.Exceptions;
using AssetRipper.IO.Files.Streams;
using AssetRipper.IO.Files.Streams.Smart;
using System.Buffers;

namespace AssetRipper.IO.Files.BundleFiles.FileStream;

internal sealed class BundleFileBlockReader : IDisposable
{
	public BundleFileBlockReader(SmartStream stream, BlocksInfo blocksInfo)
	{
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentNullException.ThrowIfNull(blocksInfo);
		if (!stream.CanRead || !stream.CanSeek)
		{
			throw new ArgumentException("The bundle stream must support reading and seeking.", nameof(stream));
		}
		if (blocksInfo.StorageBlocks is null)
		{
			throw new InvalidFormatException("The bundle has no valid storage block table.");
		}

		m_stream = stream;
		m_blocksInfo = blocksInfo;
		m_dataOffset = stream.Position;
		if (m_dataOffset < 0 || m_dataOffset > stream.Length)
		{
			throw new InvalidFormatException("The bundle data offset is outside the stream.");
		}

		long availableDataSize = stream.Length - m_dataOffset;
		long totalUncompressedSize = 0;
		m_blockUncompressedOffsets = new long[blocksInfo.StorageBlocks.Length + 1];
		for (int i = 0; i < blocksInfo.StorageBlocks.Length; i++)
		{
			StorageBlock block = blocksInfo.StorageBlocks[i];
			if (block.CompressionType is CompressionType.None && block.CompressedSize != block.UncompressedSize)
			{
				throw new InvalidFormatException($"Uncompressed storage block {i} has mismatched compressed and uncompressed sizes.");
			}
			if (block.Offset < 0 || block.Offset > availableDataSize || block.CompressedSize > availableDataSize - block.Offset)
			{
				throw new InvalidFormatException("A storage block extends beyond the end of the bundle stream.");
			}
			if (block.UncompressedSize > long.MaxValue - totalUncompressedSize)
			{
				throw new InvalidFormatException("The uncompressed storage block ranges are too large.");
			}
			totalUncompressedSize += block.UncompressedSize;
			m_blockUncompressedOffsets[i] = totalUncompressedSize - block.UncompressedSize;
		}
		m_blockUncompressedOffsets[^1] = totalUncompressedSize;
		m_totalUncompressedSize = totalUncompressedSize;
	}

	~BundleFileBlockReader()
	{
		Dispose(false);
	}

	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	public SmartStream ReadEntry(FileStreamNode entry)
	{
		ObjectDisposedException.ThrowIf(m_isDisposed, typeof(BundleFileBlockReader));
		ArgumentNullException.ThrowIfNull(entry);
		if (entry.Offset < 0 || entry.Size < 0 || entry.Offset > m_totalUncompressedSize || entry.Size > m_totalUncompressedSize - entry.Offset)
		{
			throw new InvalidFormatException("Entry extends beyond the uncompressed bundle data.");
		}
		if (entry.Size == 0)
		{
			return SmartStream.CreateMemory();
		}

		// Avoid storing entire non-compresed entries in memory by mapping a stream to the block location.
		if (m_blocksInfo.StorageBlocks.Length == 1 && m_blocksInfo.StorageBlocks[0].CompressionType == CompressionType.None)
		{
			StorageBlock block = m_blocksInfo.StorageBlocks[0];
			if (entry.Offset > block.CompressedSize || entry.Size > block.CompressedSize - entry.Offset)
			{
				throw new InvalidFormatException("Entry extends beyond the end of the stream.");
			}
			long position = m_dataOffset + block.Offset + entry.Offset;
			return m_stream.CreatePartial(position, entry.Size);
		}

		// find block offsets
		int low = 0;
		int high = m_blocksInfo.StorageBlocks.Length;
		while (low < high)
		{
			int middle = low + ((high - low) >> 1);
			if (m_blockUncompressedOffsets[middle] <= entry.Offset)
			{
				low = middle + 1;
			}
			else
			{
				high = middle;
			}
		}
		int blockIndex = low - 1;
		if (blockIndex < 0 || blockIndex >= m_blocksInfo.StorageBlocks.Length)
		{
			throw new InvalidFormatException("Entry does not overlap any storage block.");
		}
		long entryOffsetInsideBlock = entry.Offset - m_blockUncompressedOffsets[blockIndex];

		using SmartStream entryStream = CreateStream(entry.Size);
		long left = entry.Size;

		// copy data of all blocks used by current entry to new stream
		while (left > 0)
		{
			if ((uint)blockIndex >= (uint)m_blocksInfo.StorageBlocks.Length)
			{
				throw new InvalidFormatException("Entry extends beyond the available storage blocks.");
			}
			long blockStreamOffset;
			Stream blockStream;
			StorageBlock block = m_blocksInfo.StorageBlocks[blockIndex];
			if (m_cachedBlockIndex == blockIndex)
			{
				// data of the previous entry is in the same block as this one
				// so we don't need to unpack it once again. Instead we can use cached stream
				blockStreamOffset = 0;
				blockStream = m_cachedBlockStream;
			}
			else
			{
				CompressionType compressType = block.CompressionType;
				if (compressType is CompressionType.None)
				{
					blockStreamOffset = m_dataOffset + block.Offset;
					blockStream = m_stream;
				}
				else
				{
					blockStreamOffset = 0;
					m_cachedBlockIndex = -1;
					if (m_cachedBlockArray != null)
					{
						ArrayPool<byte>.Shared.Return(m_cachedBlockArray);
						m_cachedBlockArray = null;
					}
					m_cachedBlockStream.Move(CreateTemporaryStream(block.UncompressedSize, out m_cachedBlockArray));
					m_stream.Position = m_dataOffset + block.Offset;
					switch (compressType)
					{
						case CompressionType.Lzma:
							LzmaCompression.DecompressLzmaStream(m_stream, block.CompressedSize, m_cachedBlockStream, block.UncompressedSize);
							break;

						case CompressionType.Lz4:
						case CompressionType.Lz4HC:
							try
							{
								if (m_cachedBlockArray is not null && block.CompressedSize <= MaxMemoryStreamLength)
								{
									Lz4Compression.DecompressBlock(m_stream, (int)block.CompressedSize, m_cachedBlockArray.AsSpan(0, (int)block.UncompressedSize));
								}
								else
								{
									Lz4Compression.DecompressBlock(m_stream, block.CompressedSize, m_cachedBlockStream, block.UncompressedSize);
								}
							}
							catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
							{
								DecompressionFailedException.ThrowNoBytesWritten(entry.PathFixed, compressType);
							}
							break;

						case CompressionType.Lzham:
							try
							{
								Lz4Compression.DecompressBlock(m_stream, block.CompressedSize, m_cachedBlockStream, block.UncompressedSize, isArknightsCustom: true);
							}
							catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
							{
								UnsupportedBundleDecompression.ThrowLzham(entry.PathFixed, exception);
							}
							break;

						case CompressionType.ArknightsCustom:
							try
							{
								Lz4Compression.DecompressBlock(m_stream, block.CompressedSize, m_cachedBlockStream, block.UncompressedSize, isArknightsCustom: true);
							}
							catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException)
							{
								throw new InvalidDataException($"The Arknights custom LZ4 block is invalid. File: {entry.PathFixed}", exception);
							}
							break;

						default:
							if (ZstdCompression.IsZstd(m_stream))
							{
								ZstdCompression.DecompressStream(m_stream, block.CompressedSize, m_cachedBlockStream, block.UncompressedSize);
							}
							else
							{
								UnsupportedBundleDecompression.Throw(entry.PathFixed, compressType);
							}
							break;
					}
					blockStream = m_cachedBlockStream;
					m_cachedBlockIndex = blockIndex;
				}
			}

			// consider next offsets:
			// 1) block - if it is new stream then offset is 0, otherwise offset of this block in the bundle file
			// 2) entry - if this is first block for current entry then it is offset of this entry related to this block
			//			  otherwise 0
			long blockSize = block.UncompressedSize - entryOffsetInsideBlock;
			if (blockSize <= 0)
			{
				throw new InvalidFormatException("Entry does not overlap the current storage block.");
			}
			blockStream.Position = blockStreamOffset + entryOffsetInsideBlock;
			entryOffsetInsideBlock = 0;

			long size = Math.Min(blockSize, left);
			if (blockStream.Position > blockStream.Length || size > blockStream.Length - blockStream.Position)
			{
				throw new InvalidFormatException("Block extends beyond the end of the stream.");
			}
			using PartialStream partialStream = new(blockStream, blockStream.Position, size);
			long entryStreamPosition = entryStream.Position;
			partialStream.CopyTo(entryStream);
			long bytesCopied = entryStream.Position - entryStreamPosition;
			if (bytesCopied != size)
			{
				throw new InvalidFormatException($"A storage block ended after {bytesCopied} of {size} expected entry bytes were copied.");
			}
			blockIndex++;

			left -= size;

		}
		if (left < 0)
		{
			DecompressionFailedException.ThrowReadMoreThanExpected(entry.PathFixed, entry.Size, entry.Size - left);
		}
		entryStream.Position = 0;
		return entryStream.CreateReference();
	}

	private void Dispose(bool disposing)
	{
		m_isDisposed = true;
		m_cachedBlockStream.FreeReference();
		if (m_cachedBlockArray != null)
		{
			ArrayPool<byte>.Shared.Return(m_cachedBlockArray);
			m_cachedBlockArray = null;
		}
	}

	private static SmartStream CreateStream(long decompressedSize)
	{
		return decompressedSize switch
		{
			> MaxMemoryStreamLength => SmartStream.CreateTemp(),
			> MaxPreAllocatedMemoryStreamLength => SmartStream.CreateMemory(),
			_ => SmartStream.CreateMemory(new byte[decompressedSize]),
		};
	}

	private static SmartStream CreateTemporaryStream(long decompressedSize, out byte[]? rentedArray)
	{
		if (decompressedSize > MaxMemoryStreamLength)
		{
			rentedArray = null;
			return SmartStream.CreateTemp();
		}
		else
		{
			rentedArray = ArrayPool<byte>.Shared.Rent((int)decompressedSize);
			return SmartStream.CreateMemory(rentedArray, 0, (int)decompressedSize);
		}
	}

	/// <summary>
	/// The arbitrary maximum size of a decompressed stream to be stored in RAM. 50 MB
	/// </summary>
	/// <remarks>
	/// This number can be set to any integer value, including <see cref="int.MaxValue"/>.
	/// Previously, this was actually set to <see cref="int.MaxValue"/>, but that can cause
	/// <see href="https://github.com/AssetRipper/AssetRipper/issues/1953">highly compressed games to use too much RAM</see>.
	/// </remarks>
	private const int MaxMemoryStreamLength = 50 * 1024 * 1024;
	/// <summary>
	/// The arbitrary maximum size of a decompressed stream to be pre-allocated. 30 MB
	/// </summary>
	/// <remarks>
	/// This number can be set to any integer value less than <see cref="MaxMemoryStreamLength"/>.
	/// </remarks>
	private const int MaxPreAllocatedMemoryStreamLength = 30 * 1024 * 1024;
	private readonly SmartStream m_stream;
	private readonly BlocksInfo m_blocksInfo = new();
	private readonly long m_dataOffset;
	private readonly long m_totalUncompressedSize;
	private readonly long[] m_blockUncompressedOffsets;

	private readonly SmartStream m_cachedBlockStream = SmartStream.CreateNull();
	private byte[]? m_cachedBlockArray;
	private int m_cachedBlockIndex = -1;

	private bool m_isDisposed = false;
}
