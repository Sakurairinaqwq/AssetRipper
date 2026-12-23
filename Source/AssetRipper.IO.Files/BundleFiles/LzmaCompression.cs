using AssetRipper.IO.Files.Exceptions;
using SharpCompress.Compressors.LZMA;
using SharpCompress.Common;
using AssetRipper.IO.Files.Streams;
using System.Buffers;
using System.Buffers.Binary;

namespace AssetRipper.IO.Files.BundleFiles;

public static class LzmaCompression
{
	/// <summary>
	/// Read LZMA properties and decompress LZMA data
	/// </summary>
	/// <param name="compressedStream">LZMA compressed stream</param>
	/// <param name="compressedSize">Compressed data length</param>
	/// <param name="decompressedStream">Stream for decompressed output</param>
	/// <param name="decompressedSize">Decompressed data length</param>
	public static void DecompressLzmaStream(Stream compressedStream, long compressedSize, Stream decompressedStream, long decompressedSize)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(compressedSize);
		ArgumentOutOfRangeException.ThrowIfNegative(decompressedSize);
		if (compressedSize < PropertiesSize)
		{
			throw new InvalidDataException("The LZMA compressed size is too small to contain its properties.");
		}

		byte[] properties = new byte[PropertiesSize];
		long basePosition = compressedStream.Position;
		using PartialStream compressedPartialStream = new(compressedStream, basePosition, compressedSize, true);
		compressedPartialStream.ReadExactly(properties);
		DecompressLzmaStream(properties, compressedPartialStream, compressedSize - PropertiesSize, decompressedStream, decompressedSize);
		compressedStream.Position = basePosition + compressedSize;
	}

	/// <summary>
	/// Read LZMA properties and decompressed size and decompress LZMA data
	/// </summary>
	/// <param name="compressedStream">LZMA compressed stream</param>
	/// <param name="compressedSize">Compressed data length</param>
	/// <param name="decompressedStream">Stream for decompressed output</param>
	public static void DecompressLzmaSizeStream(Stream compressedStream, long compressedSize, Stream decompressedStream)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(compressedSize);
		if (compressedSize < PropertiesSize + UncompressedSize)
		{
			throw new InvalidDataException("The LZMA compressed size is too small to contain its properties and decompressed size.");
		}

		byte[] properties = new byte[PropertiesSize]; //GetBuffer();
		byte[] sizeBytes = new byte[UncompressedSize]; //GetBuffer();
		long basePosition = compressedStream.Position;
		using PartialStream compressedPartialStream = new(compressedStream, basePosition, compressedSize, true);
		compressedPartialStream.ReadExactly(properties);
		compressedPartialStream.ReadExactly(sizeBytes);
		long decompressedSize = BinaryPrimitives.ReadInt64LittleEndian(sizeBytes);
		ArgumentOutOfRangeException.ThrowIfNegative(decompressedSize);
		DecompressLzmaStream(properties, compressedPartialStream, compressedSize - PropertiesSize - UncompressedSize, decompressedStream, decompressedSize);
		compressedStream.Position = basePosition + compressedSize;
	}

	private static void DecompressLzmaStream(byte[] properties, Stream compressedStream, long headlessSize, Stream decompressedStream, long decompressedSize)
	{
		try
		{
			using LzmaStream lzmaStream = LzmaStream.Create(properties, compressedStream, headlessSize, decompressedSize, presetDictionary: null, isLzma2: false);

			byte[] buffer = ArrayPool<byte>.Shared.Rent(1024);
			try
			{
				long totalRead = 0;
				while (totalRead < decompressedSize)
				{
					int toRead = (int)Math.Min(buffer.Length, decompressedSize - totalRead);
					int read = lzmaStream.Read(buffer, 0, toRead);
					if (read == 0)
					{
						throw new InvalidDataException($"LZMA stream decompressed to {totalRead} bytes, but {decompressedSize} bytes were expected.");
					}
					decompressedStream.Write(buffer, 0, read);
					totalRead += read;
				}
			}
			finally
			{
				ArrayPool<byte>.Shared.Return(buffer);
			}
		}
		catch (SharpCompressException exception)
		{
			throw new InvalidDataException("The LZMA stream is invalid or does not match its declared decompressed size.", exception);
		}
	}

	/// <summary>
	/// Compress some data with LZMA.
	/// </summary>
	/// <param name="uncompressedStream">The source stream with uncompressed data.</param>
	/// <param name="uncompressedSize">The number of bytes to read from <paramref name="uncompressedSize"/>.</param>
	/// <param name="compressedStream">The stream in which to write the compressed data.</param>
	/// <returns>The number of compressed bytes written to <paramref name="compressedStream"/> including the 5 property bytes.</returns>
	public static long CompressLzmaStream(Stream uncompressedStream, long uncompressedSize, Stream compressedStream)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(uncompressedSize);
		long basePosition = compressedStream.Position;
		using (LzmaStream lzmaStream = LzmaStream.Create(new LzmaEncoderProperties(), isLzma2: false, compressedStream))
		{
			compressedStream.Write(lzmaStream.Properties);
			CopyToLzma(uncompressedStream, lzmaStream, uncompressedSize);
		}
		return compressedStream.Position - basePosition;
	}

	/// <summary>
	/// Compress some data with LZMA.
	/// </summary>
	/// <param name="uncompressedStream">The source stream with uncompressed data.</param>
	/// <param name="uncompressedSize">The number of bytes to read from <paramref name="uncompressedSize"/>.</param>
	/// <param name="compressedStream">The stream in which to write the compressed data.</param>
	/// <returns>
	/// The number of compressed bytes written to <paramref name="compressedStream"/> including the 5 property bytes
	/// and <see langword="long"/> uncompressed size value.
	/// </returns>
	public static long CompressLzmaSizeStream(Stream uncompressedStream, long uncompressedSize, Stream compressedStream)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(uncompressedSize);
		long basePosition = compressedStream.Position;
		using (LzmaStream lzmaStream = LzmaStream.Create(new LzmaEncoderProperties(), isLzma2: false, compressedStream))
		{
			compressedStream.Write(lzmaStream.Properties);
			new BinaryWriter(compressedStream).Write(uncompressedSize);
			CopyToLzma(uncompressedStream, lzmaStream, uncompressedSize);
		}
		return compressedStream.Position - basePosition;
	}

	private static void CopyToLzma(Stream inputStream, LzmaStream lzmaStream, long uncompressedSize)
	{
		byte[] buffer = ArrayPool<byte>.Shared.Rent(1024);
		try
		{
			long totalCopied = 0;
			while (totalCopied < uncompressedSize)
			{
				int read = inputStream.Read(buffer, 0, (int)Math.Min(buffer.Length, uncompressedSize - totalCopied));
				if (read == 0)
				{
					throw new EndOfStreamException();
				}
				lzmaStream.Write(buffer, 0, read);
				totalCopied += read;
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	private const int PropertiesSize = 5;
	private const int UncompressedSize = sizeof(long);
}
