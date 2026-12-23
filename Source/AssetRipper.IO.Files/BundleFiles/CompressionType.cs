namespace AssetRipper.IO.Files.BundleFiles;

public enum CompressionType
{
	None = 0,
	Lzma = 1,
	Lz4 = 2,
	Lz4HC = 3,
	Lzham = 4,
	/// <summary>
	/// Custom LZ4 block encoding used by some Arknights UnityFS bundles.
	/// </summary>
	ArknightsCustom = 5,
}
