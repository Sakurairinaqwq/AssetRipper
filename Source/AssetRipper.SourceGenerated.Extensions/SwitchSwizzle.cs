using AssetRipper.IO.Endian;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Enums;
using System.Diagnostics;
using System.Drawing;

namespace AssetRipper.SourceGenerated.Extensions;

public static class SwitchSwizzle
{
	private const int GobXTexelCount = 4;
	private const int GobYTexelCount = 8;
	private const int TexelByteSize = 16;

	/// <summary>
	/// In this case, "block" refers to a compressed texture block, not a gob one.
	/// </summary>
	private const int BlocksInGob = GobXTexelCount * GobYTexelCount;

	private static readonly int[] GobXPoses =
	[
		0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 1, 1, 2, 2, 3, 3, 2, 2, 3, 3, 2, 2, 3, 3, 2, 2, 3, 3
	];

	private static readonly int[] GobYPoses =
	[
		0, 1, 0, 1, 2, 3, 2, 3, 4, 5, 4, 5, 6, 7, 6, 7, 0, 1, 0, 1, 2, 3, 2, 3, 4, 5, 4, 5, 6, 7, 6, 7
	];

	/// <summary>
	/// Calculates the smallest integer greater than or equal to the result of dividing two integers.
	/// </summary>
	/// <param name="a">The dividend to be divided.</param>
	/// <param name="b">The divisor by which to divide. Must not be zero.</param>
	/// <returns>The smallest integer greater than or equal to <paramref name="a"/> divided by <paramref name="b"/>.</returns>
	private static int CeilDivide(int a, int b)
	{
		if (a < 0 || b <= 0)
		{
			throw new InvalidDataException("Invalid Switch texture dimensions.");
		}
		return checked((int)(((long)a + b - 1) / b));
	}

	public static byte[] Unswizzle(ITexture2D texture, byte[] data)
	{
		if (texture.ImageCount_C28 <= 0)
		{
			throw new InvalidDataException($"Invalid Switch texture image count {texture.ImageCount_C28}.");
		}

		TextureFormat realFormat = GetCorrectedSwitchTextureFormat(texture.Format_C28E);

		// Format is unsupported, we back out
		if (GetBlockDimensions(realFormat) is not { } blockDimensions)
		{
			return data;
		}

		int blockByteSize = GetBlockSize(realFormat);

		Debug.Assert(TexelByteSize % blockByteSize == 0, "Texel size should be a multiple of block size.");
		int blocksPerTexel = TexelByteSize / blockByteSize;

		Debug.Assert(blocksPerTexel > 0);
		Size texelDimensions = new(blockDimensions.Width * blocksPerTexel, blockDimensions.Height);

		byte[]? platformBlob = texture.PlatformBlob_C28;
		if (platformBlob is null || platformBlob.Length < 12)
		{
			throw new InvalidDataException("Switch texture platform data is missing or truncated.");
		}
		int texelHeight = GetTexelHeightByPlatformBlob(platformBlob, texture.Collection.EndianType);
		bool hasMipChain = texture.Mips;
		if (texture.ImageCount_C28 > 1 || hasMipChain)
		{
			return UnswizzleMipChain(texture, data, realFormat, blockDimensions, blockByteSize, texelHeight);
		}

		Size paddedDimensions = GetPaddedTextureDimensions(texture.Width_C28, texture.Height_C28, texelDimensions.Width, texelDimensions.Height, texelHeight);

		int texelCountX = CeilDivide(paddedDimensions.Width, texelDimensions.Width);
		int texelCountY = CeilDivide(paddedDimensions.Height, texelDimensions.Height);

		int gobCountX = texelCountX / GobXTexelCount;
		int gobCountY = texelCountY / GobYTexelCount;
		long requiredDataLength;
		try
		{
			requiredDataLength = checked((long)gobCountX * gobCountY * BlocksInGob * TexelByteSize);
		}
		catch (OverflowException exception)
		{
			throw new InvalidDataException("Switch texture dimensions exceed the supported data range.", exception);
		}
		if (requiredDataLength > data.Length)
		{
			throw new InvalidDataException($"Switch texture data is truncated. The swizzle layout requires {requiredDataLength} bytes, but only {data.Length} are available.");
		}

		byte[] newData = new byte[data.Length];

		int srcPos = 0;
		for (int i = 0; i < gobCountY / texelHeight; i++)
		{
			for (int j = 0; j < gobCountX; j++)
			{
				for (int k = 0; k < texelHeight; k++)
				{
					for (int l = 0; l < BlocksInGob; l++)
					{
						int gobX = GobXPoses[l];
						int gobY = GobYPoses[l];
						int gobDstX = j * GobXTexelCount + gobX;
						int gobDstY = (i * texelHeight + k) * GobYTexelCount + gobY;
						int gobDstLinPos = gobDstY * texelCountX * TexelByteSize + gobDstX * TexelByteSize;

						data.AsSpan(srcPos, TexelByteSize).CopyTo(newData.AsSpan(gobDstLinPos, TexelByteSize));

						srcPos += TexelByteSize;
					}
				}
			}
		}

		// We need to remove padding from the data now, so that it matches the expected layout for later decoding.
		// The resulting arrays will have extra unused data at the end, but we need to leave it there
		// because TextureConverter expects the data to be at least texture.CompleteImageSize bytes long.

		byte[] result = newData;

		int srcBlockCountX = texelCountX * blocksPerTexel;
		int dstBlockCountX = CeilDivide(texture.Width_C28, blockDimensions.Width);
		if (dstBlockCountX != srcBlockCountX)
		{
			byte[] croppedData = new byte[newData.Length];
			int dstBlockCountY = CeilDivide(texture.Height_C28, blockDimensions.Height);
			for (int y = 0; y < dstBlockCountY; y++)
			{
				newData.AsSpan(y * srcBlockCountX * blockByteSize, dstBlockCountX * blockByteSize).CopyTo(croppedData.AsSpan(y * dstBlockCountX * blockByteSize));
			}

			result = croppedData;
		}

		if (realFormat != texture.Format_C28E)
		{
			// Convert RGBA to RGB
			Debug.Assert(blockByteSize % 4 == 0);
			Debug.Assert(blockDimensions.Height == 1);
			int actualBlockByteSize = blockByteSize / 4 * 3;
			for (int y = 0; y < texture.Height_C28; y++)
			{
				int srcOffset = y * texture.Width_C28 * blockByteSize;
				int dstOffset = y * texture.Width_C28 * actualBlockByteSize;
				for (int x = 0; x < texture.Width_C28; x++)
				{
					int srcIndex = srcOffset + x * blockByteSize;
					int dstIndex = dstOffset + x * actualBlockByteSize;

					// Because we're removing data, srcIndex should always be greater than or equal to dstIndex.
					// This allows us to safely copy in-place.
					Debug.Assert(srcIndex >= dstIndex);
					result.AsSpan(srcIndex, actualBlockByteSize).CopyTo(result.AsSpan(dstIndex, actualBlockByteSize));
				}
			}

			// Clear out the unused data at the end
			int newSize = texture.Width_C28 * texture.Height_C28 * actualBlockByteSize;
			result.AsSpan(newSize).Clear();
		}

		return result;
	}

	private static byte[] UnswizzleMipChain(ITexture2D texture, byte[] data, TextureFormat realFormat, Size blockDimensions,
		int swizzledBlockByteSize, int blockHeightMip0)
	{
		int layerCount = texture.ImageCount_C28;
		if (texture.Has_MipCount_C28() && texture.MipCount_C28 < 0)
		{
			throw new InvalidDataException($"Invalid Switch texture mip count {texture.MipCount_C28}.");
		}
		int mipCount;
		if (texture.Has_MipCount_C28() && texture.MipCount_C28 > 1)
		{
			mipCount = texture.MipCount_C28;
		}
		else if (texture.MipMap_C28)
		{
			int maximumDimension = Math.Max(texture.Width_C28, texture.Height_C28);
			mipCount = 1;
			while (maximumDimension > 1)
			{
				maximumDimension >>= 1;
				mipCount++;
			}
		}
		else
		{
			mipCount = 1;
		}
		if (mipCount > 32)
		{
			throw new InvalidDataException($"Invalid Switch texture mip count {mipCount}.");
		}
		if (swizzledBlockByteSize <= 0 || TexelByteSize % swizzledBlockByteSize != 0)
		{
			throw new InvalidDataException($"Unsupported Switch texture block size {swizzledBlockByteSize}.");
		}

		int blocksPerTexel = TexelByteSize / swizzledBlockByteSize;
		List<MipLayout> mips = new(mipCount);
		long swizzledMipChainSize = 0;
		long linearMipChainSize = 0;
		for (int mip = 0; mip < mipCount; mip++)
		{
			int mipWidthPixels = Math.Max(texture.Width_C28 >> mip, 1);
			int mipHeightPixels = Math.Max(texture.Height_C28 >> mip, 1);
			int mipWidthBlocks = CeilDivide(mipWidthPixels, blockDimensions.Width);
			int mipHeightBlocks = CeilDivide(mipHeightPixels, blockDimensions.Height);
			int mipBlockHeight = GetMipBlockHeight(mipHeightBlocks, blockHeightMip0);
			long widthInGobs;
			long heightInGobs;
			long swizzledSize;
			long correctedLinearSize;
			long outputLinearSize;
			try
			{
				widthInGobs = checked(((long)mipWidthBlocks * swizzledBlockByteSize + TexelByteSize * GobXTexelCount - 1)
					/ (TexelByteSize * GobXTexelCount));
				heightInGobs = checked(((long)mipHeightBlocks + GobYTexelCount * mipBlockHeight - 1)
					/ (GobYTexelCount * mipBlockHeight) * mipBlockHeight);
				swizzledSize = checked(widthInGobs * heightInGobs * BlocksInGob * TexelByteSize);
				correctedLinearSize = checked((long)mipWidthBlocks * mipHeightBlocks * swizzledBlockByteSize);
				int outputBlockByteSize = realFormat == texture.Format_C28E
					? swizzledBlockByteSize
					: swizzledBlockByteSize / 4 * 3;
				outputLinearSize = checked((long)mipWidthBlocks * mipHeightBlocks * outputBlockByteSize);
			}
			catch (OverflowException exception)
			{
				throw new InvalidDataException("Switch texture mip layout exceeds the supported data range.", exception);
			}

			mips.Add(new MipLayout(mipWidthBlocks, mipHeightBlocks, mipBlockHeight,
				checked((int)swizzledSize), checked((int)correctedLinearSize), checked((int)outputLinearSize)));
			swizzledMipChainSize = checked(swizzledMipChainSize + swizzledSize);
			linearMipChainSize = checked(linearMipChainSize + outputLinearSize);
		}

		int alignedLayerBlockHeight = GetMipBlockHeight(CeilDivide(texture.Height_C28, blockDimensions.Height), blockHeightMip0);
		long sourceLayerStride;
		long outputLayerStride;
		long outputLength;
		try
		{
			long layerAlignment = checked((long)alignedLayerBlockHeight * BlocksInGob * TexelByteSize);
			sourceLayerStride = checked(((swizzledMipChainSize + layerAlignment - 1) / layerAlignment) * layerAlignment);
			int serializedImageSize = texture.ActualImageSize;
			outputLayerStride = serializedImageSize > 0 ? serializedImageSize : linearMipChainSize;
			if (outputLayerStride < linearMipChainSize)
			{
				throw new InvalidDataException(
					$"Switch texture image size {outputLayerStride} is smaller than its {linearMipChainSize}-byte mip chain.");
			}
			long requiredSwizzledSize = checked(sourceLayerStride * layerCount);
			if (requiredSwizzledSize > data.Length)
			{
				throw new InvalidDataException(
					$"Switch texture data is truncated. The layered mip layout requires {requiredSwizzledSize} bytes, but only {data.Length} are available.");
			}
			outputLength = Math.Max(data.Length, checked(outputLayerStride * layerCount));
		}
		catch (OverflowException exception)
		{
			throw new InvalidDataException("Switch texture layer layout exceeds the supported data range.", exception);
		}

		if (outputLength > System.Array.MaxLength)
		{
			throw new InvalidDataException($"Switch texture output requires {outputLength} bytes, which exceeds the supported array size.");
		}

		byte[] result = new byte[(int)outputLength];
		for (int layer = 0; layer < layerCount; layer++)
		{
			long sourceMipOffset = checked((long)layer * sourceLayerStride);
			long outputMipOffset = checked((long)layer * outputLayerStride);
			foreach (MipLayout mip in mips)
			{
				ReadOnlySpan<byte> sourceMip = data.AsSpan(checked((int)sourceMipOffset), mip.SwizzledSize);
				if (realFormat == texture.Format_C28E)
				{
					// The destination is zero-initialized, matching the old temporary mip buffer
					// for padding bytes while avoiding one allocation and copy per mip.
					UnswizzleMip(sourceMip, result.AsSpan(checked((int)outputMipOffset), mip.CorrectedLinearSize),
						mip.WidthInBlocks, mip.HeightInBlocks, swizzledBlockByteSize, blocksPerTexel, mip.BlockHeight);
				}
				else
				{
					byte[] linearMip = new byte[mip.CorrectedLinearSize];
					UnswizzleMip(sourceMip, linearMip,
						mip.WidthInBlocks, mip.HeightInBlocks, swizzledBlockByteSize, blocksPerTexel, mip.BlockHeight);

					if (blockDimensions.Height != 1 || swizzledBlockByteSize % 4 != 0)
					{
						throw new InvalidDataException($"Switch RGB format {texture.Format_C28E} cannot be converted from this block layout.");
					}
					int outputBlockByteSize = swizzledBlockByteSize / 4 * 3;
					for (int y = 0; y < mip.HeightInBlocks; y++)
					{
						for (int x = 0; x < mip.WidthInBlocks; x++)
						{
							int sourceOffset = (y * mip.WidthInBlocks + x) * swizzledBlockByteSize;
							int destinationOffset = checked((int)outputMipOffset) + (y * mip.WidthInBlocks + x) * outputBlockByteSize;
							linearMip.AsSpan(sourceOffset, outputBlockByteSize)
								.CopyTo(result.AsSpan(destinationOffset, outputBlockByteSize));
						}
					}
				}
				sourceMipOffset += mip.SwizzledSize;
				outputMipOffset += mip.OutputLinearSize;
			}
		}

		return result;
	}

	private static void UnswizzleMip(ReadOnlySpan<byte> source, Span<byte> destination, int widthInBlocks, int heightInBlocks,
		int blockByteSize, int blocksPerTexel, int blockHeight)
	{
		int gobCountX = CeilDivide(checked(widthInBlocks * blockByteSize), TexelByteSize * GobXTexelCount);
		int gobCountY = checked(CeilDivide(heightInBlocks, GobYTexelCount * blockHeight) * blockHeight);
		long requiredLength;
		try
		{
			requiredLength = checked((long)gobCountX * gobCountY * BlocksInGob * TexelByteSize);
		}
		catch (OverflowException exception)
		{
			throw new InvalidDataException("Switch texture GOB layout exceeds the supported data range.", exception);
		}
		if (requiredLength != source.Length)
		{
			throw new InvalidDataException($"Switch mip swizzle layout requires {requiredLength} bytes, but the mip declares {source.Length} bytes.");
		}
		int sourcePosition = 0;
		for (int blockRow = 0; blockRow < gobCountY / blockHeight; blockRow++)
		{
			for (int gobColumn = 0; gobColumn < gobCountX; gobColumn++)
			{
				for (int gobLayer = 0; gobLayer < blockHeight; gobLayer++)
				{
					for (int gobIndex = 0; gobIndex < BlocksInGob; gobIndex++)
					{
						int destinationBlockX = (gobColumn * GobXTexelCount + GobXPoses[gobIndex]) * blocksPerTexel;
						int destinationBlockY = (blockRow * blockHeight + gobLayer) * GobYTexelCount + GobYPoses[gobIndex];
						for (int blockInTexel = 0; blockInTexel < blocksPerTexel; blockInTexel++)
						{
							int blockX = destinationBlockX + blockInTexel;
							if (blockX < widthInBlocks && destinationBlockY < heightInBlocks)
							{
								int destinationPosition = (destinationBlockY * widthInBlocks + blockX) * blockByteSize;
								source.Slice(sourcePosition + blockInTexel * blockByteSize, blockByteSize)
									.CopyTo(destination.Slice(destinationPosition, blockByteSize));
							}
						}
						sourcePosition += TexelByteSize;
					}
				}
			}
		}
	}

	private static int GetMipBlockHeight(int mipHeight, int blockHeightMip0)
	{
		int blockHeight = blockHeightMip0;
		while (blockHeight > 1 && mipHeight <= (blockHeight / 2) * GobYTexelCount)
		{
			blockHeight /= 2;
		}
		return blockHeight;
	}

	private readonly record struct MipLayout(int WidthInBlocks, int HeightInBlocks,
		int BlockHeight, int SwizzledSize, int CorrectedLinearSize, int OutputLinearSize);

	private static Size? GetBlockDimensions(TextureFormat textureFormat) => textureFormat switch
	{
		TextureFormat.Alpha8 => new Size(1, 1),
		TextureFormat.ARGB4444 => new Size(1, 1),
		TextureFormat.RGBA4444 => new Size(1, 1),
		TextureFormat.ARGB32 => new Size(1, 1),
		TextureFormat.BGRA32_14 or TextureFormat.BGRA32_37 => new Size(1, 1),
		TextureFormat.RGB565 => new Size(1, 1),
		TextureFormat.DXT1 => new Size(4, 4),
		TextureFormat.DXT5 => new Size(4, 4),
		TextureFormat.BC4 => new Size(4, 4),
		TextureFormat.BC5 => new Size(4, 4),
		TextureFormat.BC6H => new Size(4, 4),
		TextureFormat.BC7 => new Size(4, 4),
		TextureFormat.ASTC_RGB_4x4 or TextureFormat.ASTC_RGBA_4x4 or TextureFormat.ASTC_HDR_4x4 => new Size(4, 4),
		TextureFormat.ASTC_RGB_5x5 or TextureFormat.ASTC_RGBA_5x5 or TextureFormat.ASTC_HDR_5x5 => new Size(5, 5),
		TextureFormat.ASTC_RGB_6x6 or TextureFormat.ASTC_RGBA_6x6 or TextureFormat.ASTC_HDR_6x6 => new Size(6, 6),
		TextureFormat.ASTC_RGB_8x8 or TextureFormat.ASTC_RGBA_8x8 or TextureFormat.ASTC_HDR_8x8 => new Size(8, 8),
		TextureFormat.ASTC_RGB_10x10 or TextureFormat.ASTC_RGBA_10x10 or TextureFormat.ASTC_HDR_10x10 => new Size(10, 10),
		TextureFormat.ASTC_RGB_12x12 or TextureFormat.ASTC_RGBA_12x12 or TextureFormat.ASTC_HDR_12x12 => new Size(12, 12),
		TextureFormat.R8 or TextureFormat.R8_SIGNED => new Size(1, 1),
		TextureFormat.RG16 or TextureFormat.RG16_SIGNED => new Size(1, 1),
		TextureFormat.RGBA32 or TextureFormat.RGBA32_SIGNED => new Size(1, 1),
		TextureFormat.R16 or TextureFormat.R16_SIGNED or TextureFormat.RHalf => new Size(1, 1),
		TextureFormat.RG32 or TextureFormat.RG32_SIGNED or TextureFormat.RGHalf => new Size(1, 1),
		TextureFormat.RGBA64 or TextureFormat.RGBA64_SIGNED or TextureFormat.RGBAHalf => new Size(1, 1),
		TextureFormat.RFloat => new Size(1, 1),
		TextureFormat.RGFloat => new Size(1, 1),
		TextureFormat.RGBAFloat => new Size(1, 1),
		TextureFormat.ARGBFloat => new Size(1, 1),
		_ => null,
	};

	private static int GetBlockSize(TextureFormat textureFormat) => textureFormat switch
	{
		TextureFormat.Alpha8 => 1,
		TextureFormat.ARGB4444 => 2,
		TextureFormat.RGBA4444 => 2,
		TextureFormat.ARGB32 => 4,
		TextureFormat.BGRA32_14 or TextureFormat.BGRA32_37 => 4,
		TextureFormat.RGB565 => 2,
		TextureFormat.DXT1 => 8,
		TextureFormat.DXT5 => 16,
		TextureFormat.BC4 => 8,
		TextureFormat.BC5 => 16,
		TextureFormat.BC6H => 16,
		TextureFormat.BC7 => 16,
		TextureFormat.ASTC_RGB_4x4 or TextureFormat.ASTC_RGBA_4x4 or TextureFormat.ASTC_HDR_4x4 => 16,
		TextureFormat.ASTC_RGB_5x5 or TextureFormat.ASTC_RGBA_5x5 or TextureFormat.ASTC_HDR_5x5 => 16,
		TextureFormat.ASTC_RGB_6x6 or TextureFormat.ASTC_RGBA_6x6 or TextureFormat.ASTC_HDR_6x6 => 16,
		TextureFormat.ASTC_RGB_8x8 or TextureFormat.ASTC_RGBA_8x8 or TextureFormat.ASTC_HDR_8x8 => 16,
		TextureFormat.ASTC_RGB_10x10 or TextureFormat.ASTC_RGBA_10x10 or TextureFormat.ASTC_HDR_10x10 => 16,
		TextureFormat.ASTC_RGB_12x12 or TextureFormat.ASTC_RGBA_12x12 or TextureFormat.ASTC_HDR_12x12 => 16,
		TextureFormat.R8 or TextureFormat.R8_SIGNED => 1,
		TextureFormat.RG16 or TextureFormat.RG16_SIGNED => 2,
		TextureFormat.RGBA32 or TextureFormat.RGBA32_SIGNED => 4,
		TextureFormat.R16 or TextureFormat.R16_SIGNED or TextureFormat.RHalf => 2,
		TextureFormat.RG32 or TextureFormat.RG32_SIGNED or TextureFormat.RGHalf => 4,
		TextureFormat.RGBA64 or TextureFormat.RGBA64_SIGNED or TextureFormat.RGBAHalf => 8,
		TextureFormat.RFloat => 4,
		TextureFormat.RGFloat => 8,
		TextureFormat.RGBAFloat => 16,
		TextureFormat.ARGBFloat => 16,
		_ => throw new NotSupportedException(),
	};

	private static Size GetPaddedTextureDimensions(int width, int height, int blockWidth, int blockHeight, int gobsPerBlock)
	{
		if (width <= 0 || height <= 0 || gobsPerBlock <= 0)
		{
			throw new InvalidDataException("Switch texture dimensions and GOB height must be positive.");
		}
		try
		{
			width = checked(CeilDivide(width, blockWidth * GobXTexelCount) * blockWidth * GobXTexelCount);
			int paddedHeightBlock = checked(blockHeight * GobYTexelCount * gobsPerBlock);
			height = checked(CeilDivide(height, paddedHeightBlock) * paddedHeightBlock);
			return new Size(width, height);
		}
		catch (OverflowException exception)
		{
			throw new InvalidDataException("Switch texture dimensions exceed the supported data range.", exception);
		}
	}

	private static int GetTexelHeightByPlatformBlob(byte[] platformBlob, EndianType endianType)
	{
		int exponent = new EndianSpanReader(platformBlob.AsSpan(8), endianType).ReadInt32();
		if (exponent < 0 || exponent >= 31)
		{
			throw new InvalidDataException($"Invalid Switch GOB height exponent {exponent}.");
		}
		return 1 << exponent;
	}

	private static TextureFormat GetCorrectedSwitchTextureFormat(TextureFormat format) => format switch
	{
		TextureFormat.RGB24 => TextureFormat.RGBA32,
		TextureFormat.RGB48 => TextureFormat.RGBA64,
		TextureFormat.RGB24_SIGNED => TextureFormat.RGBA32_SIGNED,
		TextureFormat.RGB48_SIGNED => TextureFormat.RGBA64_SIGNED,
		TextureFormat.BGR24 => TextureFormat.BGRA32_14,
		_ => format
	};
}
