using AssetRipper.IO.Files.Streams;
using K4os.Compression.LZ4;
using System.Buffers;

namespace AssetRipper.IO.Files.BundleFiles;

/// <summary>
/// Decompresses raw LZ4 blocks into an existing buffer or a stream with fixed-size working buffers.
/// </summary>
internal static class Lz4Compression
{
	private const int HistorySize = 1 << 16;
	private const int BufferSize = 1 << 16;

	public static void DecompressBlock(Stream compressedStream, int compressedSize, Span<byte> outputBuffer)
	{
		ArgumentNullException.ThrowIfNull(compressedStream);
		ArgumentOutOfRangeException.ThrowIfNegative(compressedSize);
		byte[] compressedBuffer = ArrayPool<byte>.Shared.Rent(compressedSize);
		try
		{
			Span<byte> compressedBlock = compressedBuffer.AsSpan(0, compressedSize);
			compressedStream.ReadExactly(compressedBlock);
			int bytesWritten = LZ4Codec.Decode(compressedBlock, outputBuffer);
			if (bytesWritten < 0)
			{
				throw new InvalidDataException("The LZ4 block is invalid or exceeds its declared output size.");
			}
			if (bytesWritten != outputBuffer.Length)
			{
				throw new InvalidDataException($"LZ4 block decompressed to {bytesWritten} bytes, but {outputBuffer.Length} bytes were expected.");
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(compressedBuffer);
		}
	}

	public static void DecompressBlock(Stream compressedStream, long compressedSize, Stream outputStream, long expectedOutputSize, bool isArknightsCustom = false)
	{
		ArgumentNullException.ThrowIfNull(compressedStream);
		ArgumentNullException.ThrowIfNull(outputStream);
		ArgumentOutOfRangeException.ThrowIfNegative(compressedSize);
		ArgumentOutOfRangeException.ThrowIfNegative(expectedOutputSize);
		if (!compressedStream.CanRead || !compressedStream.CanSeek || !outputStream.CanWrite)
		{
			throw new ArgumentException("LZ4 decompression requires a readable, seekable input and a writable output stream.");
		}
		if (compressedStream.Position > compressedStream.Length || compressedSize > compressedStream.Length - compressedStream.Position)
		{
			throw new InvalidDataException("Compressed LZ4 block exceeds the available input stream.");
		}

		using PartialStream input = new(compressedStream, compressedStream.Position, compressedSize);
		byte[] history = ArrayPool<byte>.Shared.Rent(HistorySize);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
		byte[] literalBuffer = ArrayPool<byte>.Shared.Rent(BufferSize);
		try
		{
			long outputPosition = 0;

			while (input.Position < input.Length)
			{
				byte token = ReadRequiredByte(input);
				if (isArknightsCustom)
				{
					// Arknights stores the literal and match length nibbles in the opposite order.
					token = (byte)(((token & 0x0F) << 4) | (token >> 4));
				}
				long literalLength = token >> 4;
				if (literalLength == 15)
				{
					literalLength = ReadExtendedLength(input, literalLength, expectedOutputSize - outputPosition);
				}
				EnsureOutputFits(literalLength, outputPosition, expectedOutputSize);

				while (literalLength > 0)
				{
					int count = (int)Math.Min(BufferSize, literalLength);
					input.ReadExactly(literalBuffer.AsSpan(0, count));
					RememberHistory(history, outputPosition, literalBuffer.AsSpan(0, count));
					outputStream.Write(literalBuffer, 0, count);
					outputPosition += count;
					literalLength -= count;
				}

				if (input.Position == input.Length)
				{
					break;
				}
				if (isArknightsCustom && expectedOutputSize - outputPosition < 12)
				{
					// The custom encoder uses the LZ4 MFLIMIT rule to identify the final literal sequence.
					break;
				}

				int firstOffsetByte = ReadRequiredByte(input);
				int secondOffsetByte = ReadRequiredByte(input);
				int offset = isArknightsCustom
					? (firstOffsetByte << 8) | secondOffsetByte
					: firstOffsetByte | (secondOffsetByte << 8);
				if (offset == 0 || offset > Math.Min(outputPosition, HistorySize - 1L))
				{
					throw new InvalidDataException($"Invalid LZ4 match offset {offset} at output position {outputPosition}.");
				}

				long matchLength = (token & 0x0F) + 4L;
				if ((token & 0x0F) == 15)
				{
					matchLength = ReadExtendedLength(input, matchLength, expectedOutputSize - outputPosition);
				}
				EnsureOutputFits(matchLength, outputPosition, expectedOutputSize);

				while (matchLength > 0)
				{
					int count = (int)Math.Min(BufferSize, matchLength);
					int seedLength = Math.Min(offset, count);
					CopyFromHistory(history, outputPosition - offset, buffer, seedLength);
					int copied = seedLength;
					Span<byte> outputChunk = buffer.AsSpan(0, count);
					while (copied < count)
					{
						int copyLength = Math.Min(copied, count - copied);
						outputChunk[..copyLength].CopyTo(outputChunk.Slice(copied, copyLength));
						copied += copyLength;
					}
					RememberHistory(history, outputPosition, outputChunk);
					outputStream.Write(buffer, 0, count);
					outputPosition += count;
					matchLength -= count;
				}
			}

			if (outputPosition != expectedOutputSize)
			{
				throw new InvalidDataException($"LZ4 block decompressed to {outputPosition} bytes, but {expectedOutputSize} bytes were expected.");
			}
			if (input.Position != input.Length)
			{
				throw new InvalidDataException($"LZ4 block contains {input.Length - input.Position} trailing compressed bytes.");
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(literalBuffer);
			ArrayPool<byte>.Shared.Return(buffer);
			ArrayPool<byte>.Shared.Return(history);
		}
	}

	private static byte ReadRequiredByte(Stream stream)
	{
		int value = stream.ReadByte();
		return value >= 0 ? (byte)value : throw new InvalidDataException("LZ4 block ended before the current sequence was complete.");
	}

	private static long ReadExtendedLength(Stream input, long length, long maximumLength)
	{
		while (true)
		{
			int extension = ReadRequiredByte(input);
			if (extension > maximumLength - length)
			{
				throw new InvalidDataException("LZ4 sequence exceeds the declared output size.");
			}
			length += extension;
			if (extension != byte.MaxValue)
			{
				return length;
			}
		}
	}

	private static void EnsureOutputFits(long length, long outputPosition, long expectedOutputSize)
	{
		if (length < 0 || outputPosition > expectedOutputSize || length > expectedOutputSize - outputPosition)
		{
			throw new InvalidDataException("LZ4 block exceeds its declared output size.");
		}
	}

	private static void RememberHistory(byte[] history, long outputPosition, ReadOnlySpan<byte> data)
	{
		int count = Math.Min(data.Length, HistorySize);
		ReadOnlySpan<byte> suffix = data[^count..];
		int historyIndex = (int)((outputPosition + data.Length - count) & (HistorySize - 1));
		int firstCount = Math.Min(count, HistorySize - historyIndex);
		suffix[..firstCount].CopyTo(history.AsSpan(historyIndex, firstCount));
		suffix[firstCount..].CopyTo(history);
	}

	private static void CopyFromHistory(byte[] history, long sourcePosition, byte[] destination, int count)
	{
		int historyIndex = (int)(sourcePosition & (HistorySize - 1));
		int firstCount = Math.Min(count, HistorySize - historyIndex);
		history.AsSpan(historyIndex, firstCount).CopyTo(destination);
		history.AsSpan(0, count - firstCount).CopyTo(destination.AsSpan(firstCount));
	}
}
