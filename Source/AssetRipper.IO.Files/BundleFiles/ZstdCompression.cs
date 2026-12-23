using AssetRipper.IO.Files.Streams;
using ZstdSharp;

namespace AssetRipper.IO.Files.BundleFiles;

public static class ZstdCompression
{
	private static readonly byte[] Signature = [0x28, 0xB5, 0x2F, 0xFD];
	public static bool IsZstd(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);
		if (!stream.CanRead || !stream.CanSeek)
		{
			throw new ArgumentException("The stream must support reading and seeking.", nameof(stream));
		}

		Span<byte> buffer = stackalloc byte[4];
		long position = stream.Position;
		try
		{
			if (position < 0 || position > stream.Length || stream.Length - position < Signature.Length)
			{
				return false;
			}

			stream.ReadExactly(buffer);
			return buffer.SequenceEqual(Signature);
		}
		finally
		{
			stream.Position = position;
		}
	}

	public static void DecompressStream(Stream compressedStream, long compressedSize, Stream decompressedStream, long decompressedSize)
	{
		using PartialStream compressedPartialStream = new PartialStream(compressedStream, compressedStream.Position, compressedSize, true);
		ArgumentOutOfRangeException.ThrowIfNegative(decompressedSize);
		long decompressedOffset = decompressedStream.Position;
		long decompressedEnd = checked(decompressedOffset + decompressedSize);
		if (decompressedStream.Length < decompressedEnd)
		{
			decompressedStream.SetLength(decompressedEnd);
			decompressedStream.Position = decompressedOffset;
		}
		using PartialStream decompressedPartialStream = new PartialStream(decompressedStream, decompressedOffset, decompressedSize, true);
		using DecompressionStream zstdStream = new DecompressionStream(compressedPartialStream);
		try
		{
			zstdStream.CopyTo(decompressedPartialStream);
		}
		catch (IOException exception) when (exception.Message == "The write would extend beyond the partial stream.")
		{
			throw new InvalidDataException(
				$"Zstandard stream decompressed beyond its declared {decompressedSize}-byte output size.",
				exception);
		}
		if (decompressedPartialStream.Position != decompressedPartialStream.Length)
		{
			throw new InvalidDataException($"Zstandard stream decompressed to {decompressedPartialStream.Position} bytes, but {decompressedPartialStream.Length} bytes were expected.");
		}
	}
}
