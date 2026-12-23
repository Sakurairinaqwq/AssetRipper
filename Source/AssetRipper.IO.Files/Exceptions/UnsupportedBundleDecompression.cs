using AssetRipper.IO.Files.BundleFiles;

namespace AssetRipper.IO.Files.Exceptions;

public sealed class UnsupportedBundleDecompression : NotSupportedException
{
	private UnsupportedBundleDecompression(string message, Exception? innerException = null) : base(message, innerException) { }

	[DoesNotReturn]
	internal static void ThrowLzham(string fileName, Exception innerException)
	{
		throw new UnsupportedBundleDecompression(
			$"Compression type 4 is not a valid Arknights custom LZ4 block. Standard LZHAM decoding is not available. File: {fileName}",
			innerException);
	}

	[DoesNotReturn]
	public static void Throw(string fileName, CompressionType compression)
	{
		throw new UnsupportedBundleDecompression($"Bundle compression '{compression}' is not supported. '{fileName}' is likely encrypted or using a custom compression algorithm.");
	}
}
