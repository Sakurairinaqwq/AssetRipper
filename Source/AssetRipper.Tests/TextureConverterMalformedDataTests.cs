using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects.Textures;
using AssetRipper.Export.Modules.Textures;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_117;
using AssetRipper.SourceGenerated.Classes.ClassID_187;
using AssetRipper.SourceGenerated.Classes.ClassID_188;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using System.Reflection;
using BuildTarget = AssetRipper.IO.Files.BuildTarget;

namespace AssetRipper.Tests;

internal class TextureConverterMalformedDataTests
{
	[Test]
	public async Task SupportedDxt1TextureFormatStillDecodes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 4;
		texture.Height_C28 = 4;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.DXT1;
		texture.ImageData_C28 = new byte[8];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.IsEmpty).IsFalse();
		await Assert.That(bitmap.Width).IsEqualTo(4);
		await Assert.That(bitmap.Height).IsEqualTo(4);
	}

	[Test]
	[Arguments(TextureFormat.RGBA32)]
	[Arguments(TextureFormat.RGB24)]
	[Arguments(TextureFormat.RHalf)]
	[Arguments(TextureFormat.RGBAFloat)]
	[Arguments(TextureFormat.DXT1)]
	[Arguments(TextureFormat.DXT5)]
	[Arguments(TextureFormat.BC7)]
	[Arguments(TextureFormat.ETC_RGB4)]
	[Arguments(TextureFormat.EAC_RG)]
	[Arguments(TextureFormat.ASTC_RGB_4x4)]
	[Arguments(TextureFormat.PVRTC_RGB2)]
	[Arguments(TextureFormat.YUY2)]
	public async Task TruncatedTextureDataReturnsFalseInsteadOfThrowing(TextureFormat format)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 4;
		texture.Height_C28 = 4;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = format;
		texture.ImageData_C28 = [1];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task TruncatedSwitchPlatformDataReturnsFalseInsteadOfThrowing()
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.PlatformBlob_C28 = new byte[12];
		texture.PlatformBlob_C28[8] = 31;
		texture.ImageData_C28 = new byte[512];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task TextureArrayWithTruncatedLayerReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 6;
		texture.ImageData = [1, 2, 3, 4, 5, 6];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task TextureArrayWithNonDivisibleDeclaredDataSizeReturnsFalse()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 9;
		texture.ImageData = [1, 2, 3, 4, 5, 6, 7, 8];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task Texture3DWithTruncatedLastSliceReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.CompleteImageSize_UInt32 = 6;
		texture.ImageData = [1, 2, 3, 4, 5, 6];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task UnknownTextureFormatIsRejectedInsteadOfAssumedToBeRgba32()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = (TextureFormat)int.MaxValue;
		texture.ImageData_C28 = [1, 2, 3, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	[Arguments(int.MaxValue)]
	[Arguments((int)GraphicsFormat.None)]
	public async Task UnknownTexture3DGraphicsFormatIsRejectedInsteadOfAssumedToBeRgba32(int graphicsFormat)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = graphicsFormat;
		texture.ImageData = [1, 2, 3, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	[Arguments(int.MaxValue)]
	[Arguments((int)GraphicsFormat.None)]
	public async Task UnknownTexture2DArrayGraphicsFormatIsRejectedInsteadOfAssumedToBeRgba32(int graphicsFormat)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = graphicsFormat;
		texture.DataSize = 4;
		texture.ImageData = [1, 2, 3, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task Texture2DArrayWithUnrepresentableImageSizeReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = (uint)int.MaxValue + 1;
		texture.ImageData = [1, 2, 3, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task Texture3DWithUnrepresentableUInt32ImageSizeReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		await Assert.That(texture.Has_CompleteImageSize_UInt32()).IsTrue();
		texture.CompleteImageSize_UInt32 = (uint)int.MaxValue + 1;
		texture.ImageData = [1, 2, 3, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task CubemapArrayWithUnrepresentableImageSizeReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ICubemapArray texture = collection.CreateCubemapArray();
		texture.Width = 1;
		texture.CubemapCount = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = (uint)int.MaxValue + 1;
		texture.ImageData = new byte[24];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task OddXbox360TextureDataIsRejectedBeforeByteSwapping()
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Xbox360, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGB565;
		texture.ImageData_C28 = [0x12];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task OversizedStreamedTextureReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.StreamData_C28!.Path = "oversized.resource";
		texture.StreamData_C28.Size = checked((uint)System.Array.MaxLength + 1u);

		await Assert.That(texture.ImageDataLength).IsEqualTo(System.Array.MaxLength);
		await Assert.That(texture.GetImageData().Length).IsZero();
		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task RawTextureExporterCopiesStreamedBytesAndPreservesResourcePosition()
	{
		const string resourceName = "texture.resource";
		using ResourceFile resource = new([10, 20, 30, 40], resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.StreamData_C28!.Path = resourceName;
		texture.StreamData_C28.SetOffset(1);
		texture.StreamData_C28.Size = 2;
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");

		bool result = new RawTextureExporter().Export(null!, texture, "/output/texture.raw", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes("/output/texture.raw").SequenceEqual(new byte[] { 20, 30 })).IsTrue();
		await Assert.That(resource.Stream.Position).IsZero();
		await Assert.That(fileSystem.Directory.GetFiles("/output", "*.tmp", System.IO.SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task RawTextureExporterRejectsOddLengthXbox360DataWithoutWritingOutput()
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Xbox360, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGB565;
		texture.ImageData_C28 = [0x12];
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");

		bool result = new RawTextureExporter().Export(null!, texture, "/output/texture.raw", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists("/output/texture.raw")).IsFalse();
		await Assert.That(fileSystem.Directory.GetFiles("/output", "*.tmp", System.IO.SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	[Arguments(false)]
	[Arguments(true)]
	public async Task RawTextureExporterRejectsTruncatedSwitchSwizzleData(bool streamed)
	{
		const string resourceName = "short-switch.resource";
		using ResourceFile resource = new(new byte[511], resourceName, resourceName);
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		if (streamed)
		{
			collection.Bundle.AddResource(resource);
		}
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.PlatformBlob_C28 = new byte[12];
		if (streamed)
		{
			texture.StreamData_C28!.Path = resourceName;
			texture.StreamData_C28.Size = 511;
		}
		else
		{
			texture.ImageData_C28 = new byte[511];
		}

		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");
		const string outputPath = "/output/texture.raw";
		fileSystem.File.WriteAllBytes(outputPath, [71, 72, 73]);

		bool result = new RawTextureExporter().Export(null!, texture, outputPath, fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 71, 72, 73 })).IsTrue();
		await Assert.That(fileSystem.Directory.GetFiles("/output", "*.tmp", System.IO.SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	[Arguments(0)]
	[Arguments(8)]
	[Arguments(11)]
	public async Task SwitchSwizzleRejectsTruncatedPlatformBlob(int platformBlobLength)
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.PlatformBlob_C28 = new byte[platformBlobLength];

		InvalidDataException? actualException = null;
		try
		{
			SwitchSwizzle.Unswizzle(texture, new byte[512]);
		}
		catch (InvalidDataException exception)
		{
			actualException = exception;
		}

		await Assert.That(actualException?.Message).IsEqualTo("Switch texture platform data is missing or truncated.");
	}

	[Test]
	[Arguments(0, 1536)]
	[Arguments(1, 2048)]
	public async Task SwitchSwizzleDeswizzlesMultipleLayersAndMipLevels(int blockHeightExponent, int layerStride)
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 16;
		texture.Height_C28 = 16;
		texture.ImageCount_C28 = 2;
		texture.MipMap_C28 = true;
		texture.MipCount_C28 = 2;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.CompleteImageSize_C28_UInt32 = 1280;
		texture.PlatformBlob_C28 = new byte[12];
		texture.PlatformBlob_C28[8] = (byte)blockHeightExponent;

		byte[][] linearMips =
		[
			Enumerable.Range(0, 16 * 16 * 4).Select(index => unchecked((byte)(index * 3 + 7))).ToArray(),
			Enumerable.Range(0, 8 * 8 * 4).Select(index => unchecked((byte)(index * 5 + 11))).ToArray(),
			Enumerable.Range(0, 16 * 16 * 4).Select(index => unchecked((byte)(index * 7 + 13))).ToArray(),
			Enumerable.Range(0, 8 * 8 * 4).Select(index => unchecked((byte)(index * 9 + 17))).ToArray(),
		];
		byte[] swizzled = CreateSwizzledMipChain(linearMips, [16, 8], [16, 8], [1024, 512], layerCount: 2,
			blockByteSize: 4, layerStride);
		byte[] expected = new byte[swizzled.Length];
		linearMips[0].CopyTo(expected, 0);
		linearMips[1].CopyTo(expected, 1024);
		linearMips[2].CopyTo(expected, 1280);
		linearMips[3].CopyTo(expected, 2304);

		// Warm the path before measuring one full unswizzle. With identical input and
		// output formats, allocation should be limited to the returned buffer and layout.
		_ = SwitchSwizzle.Unswizzle(texture, swizzled);
		long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
		byte[] actual = SwitchSwizzle.Unswizzle(texture, swizzled);
		long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();
		await Assert.That(allocatedBytes).IsLessThan((long)actual.Length + 1024);
	}

	[Test]
	public async Task SwitchSwizzlePreservesRgbMipChainsAcrossArrayLayers()
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 16;
		texture.Height_C28 = 16;
		texture.ImageCount_C28 = 2;
		texture.MipMap_C28 = true;
		texture.MipCount_C28 = 2;
		texture.Format_C28E = TextureFormat.RGB24;
		texture.CompleteImageSize_C28_UInt32 = 960;
		texture.PlatformBlob_C28 = new byte[12];

		byte[][] correctedRgbaMips =
		[
			Enumerable.Range(0, 16 * 16 * 4).Select(index => unchecked((byte)(index * 2 + 3))).ToArray(),
			Enumerable.Range(0, 8 * 8 * 4).Select(index => unchecked((byte)(index * 4 + 5))).ToArray(),
			Enumerable.Range(0, 16 * 16 * 4).Select(index => unchecked((byte)(index * 6 + 7))).ToArray(),
			Enumerable.Range(0, 8 * 8 * 4).Select(index => unchecked((byte)(index * 8 + 9))).ToArray(),
		];
		byte[] swizzled = CreateSwizzledMipChain(correctedRgbaMips, [16, 8], [16, 8], [1024, 512], layerCount: 2,
			blockByteSize: 4, layerStride: 1536);
		byte[] expected = new byte[swizzled.Length];
		CopyRgb(correctedRgbaMips[0], expected, 0);
		CopyRgb(correctedRgbaMips[1], expected, 768);
		CopyRgb(correctedRgbaMips[2], expected, 960);
		CopyRgb(correctedRgbaMips[3], expected, 1728);

		byte[] actual = SwitchSwizzle.Unswizzle(texture, swizzled);
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();

		static void CopyRgb(byte[] rgba, byte[] destination, int offset)
		{
			for (int pixel = 0; pixel < rgba.Length / 4; pixel++)
			{
				rgba.AsSpan(pixel * 4, 3).CopyTo(destination.AsSpan(offset + pixel * 3, 3));
			}
		}
	}

	[Test]
	public async Task SwitchSwizzleUsesMipMapFlagWhenMipCountFieldIsUnavailable()
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 8;
		texture.Height_C28 = 8;
		texture.ImageCount_C28 = 1;
		texture.MipMap_C28 = true;
		texture.MipCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.CompleteImageSize_C28_UInt32 = 8 * 8 * 4 + 4 * 4 * 4 + 2 * 2 * 4 + 1 * 1 * 4;
		texture.PlatformBlob_C28 = new byte[12];

		// Current generated layouts do not combine the Switch platform blob with the legacy mip-map flag.
		// Override both accessors to exercise the defensive fallback for older or custom layouts.
		ITexture2D textureWithoutMipCount = TextureWithoutMipCountProxy.Wrap(texture);
		await Assert.That(textureWithoutMipCount.Has_MipCount_C28()).IsFalse();

		byte[][] linearMips =
		[
			Enumerable.Range(0, 8 * 8 * 4).Select(index => unchecked((byte)(index * 3 + 1))).ToArray(),
			Enumerable.Range(0, 4 * 4 * 4).Select(index => unchecked((byte)(index * 5 + 2))).ToArray(),
			Enumerable.Range(0, 2 * 2 * 4).Select(index => unchecked((byte)(index * 7 + 3))).ToArray(),
			Enumerable.Range(0, 1 * 1 * 4).Select(index => unchecked((byte)(index * 11 + 4))).ToArray(),
		];
		byte[] swizzled = CreateSwizzledMipChain(linearMips, [8, 4, 2, 1], [8, 4, 2, 1], [512, 512, 512, 512],
			layerCount: 1, blockByteSize: 4, layerStride: 2048);

		byte[] actual = SwitchSwizzle.Unswizzle(textureWithoutMipCount, swizzled);
		int mipChainLength = linearMips.Sum(mip => mip.Length);
		int outputOffset = 0;
		for (int mipIndex = 0; mipIndex < linearMips.Length; mipIndex++)
		{
			byte[] mip = linearMips[mipIndex];
			if (!actual.AsSpan(outputOffset, mip.Length).SequenceEqual(mip))
			{
				int mismatchIndex = Enumerable.Range(0, mip.Length).First(index => actual[outputOffset + index] != mip[index]);
				throw new InvalidDataException($"Switch mip {mipIndex} differed at byte {mismatchIndex}, expected {mip[mismatchIndex]} and found {actual[outputOffset + mismatchIndex]}. Swizzled byte: {swizzled[512 * mipIndex]}.");
			}
			outputOffset += mip.Length;
		}
		await Assert.That(outputOffset).IsEqualTo(mipChainLength);
	}

	[Test]
	[Arguments(0)]
	[Arguments(1)]
	public async Task SwitchSwizzleUsesMipMapFlagWhenSerializedMipCountIsNotGreaterThanOne(int mipCount)
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.Switch, TransferInstructionFlags.SerializeGameRelease);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = 8;
		texture.Height_C28 = 8;
		texture.ImageCount_C28 = 1;
		texture.MipMap_C28 = true;
		texture.MipCount_C28 = mipCount;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.CompleteImageSize_C28_UInt32 = 8 * 8 * 4 + 4 * 4 * 4 + 2 * 2 * 4 + 1 * 1 * 4;
		texture.PlatformBlob_C28 = new byte[12];

		byte[][] linearMips =
		[
			Enumerable.Range(0, 8 * 8 * 4).Select(index => unchecked((byte)(index * 3 + 1))).ToArray(),
			Enumerable.Range(0, 4 * 4 * 4).Select(index => unchecked((byte)(index * 5 + 2))).ToArray(),
			Enumerable.Range(0, 2 * 2 * 4).Select(index => unchecked((byte)(index * 7 + 3))).ToArray(),
			Enumerable.Range(0, 1 * 1 * 4).Select(index => unchecked((byte)(index * 11 + 4))).ToArray(),
		];
		byte[] swizzled = CreateSwizzledMipChain(linearMips, [8, 4, 2, 1], [8, 4, 2, 1], [512, 512, 512, 512],
			layerCount: 1, blockByteSize: 4, layerStride: 2048);

		ITexture2D textureWithMipMapFlag = TextureMipMapFlagProxy.Wrap(texture);
		await Assert.That(textureWithMipMapFlag.Has_MipCount_C28()).IsEqualTo(texture.Has_MipCount_C28());
		await Assert.That(textureWithMipMapFlag.MipCount_C28).IsEqualTo(mipCount);

		byte[] actual = SwitchSwizzle.Unswizzle(textureWithMipMapFlag, swizzled);
		int outputOffset = 0;
		foreach (byte[] mip in linearMips)
		{
			await Assert.That(actual.AsSpan(outputOffset, mip.Length).SequenceEqual(mip)).IsTrue();
			outputOffset += mip.Length;
		}
		await Assert.That(outputOffset).IsEqualTo(linearMips.Sum(mip => mip.Length));
	}

	private static byte[] CreateSwizzledMipChain(byte[][] linearMips, int[] mipWidths, int[] mipHeights,
		int[] swizzledMipSizes, int layerCount, int blockByteSize, int layerStride)
	{
		const int gobXTexelCount = 4;
		const int gobYTexelCount = 8;
		const int texelByteSize = 16;
		int blocksPerTexel = texelByteSize / blockByteSize;
		using MemoryStream stream = new();
		int linearMipIndex = 0;
		for (int layer = 0; layer < layerCount; layer++)
		{
			for (int mip = 0; mip < mipWidths.Length; mip++)
			{
				int width = mipWidths[mip];
				int height = mipHeights[mip];
				int gobCountX = (width + gobXTexelCount * blocksPerTexel - 1) / (gobXTexelCount * blocksPerTexel);
				int gobCountY = (height + gobYTexelCount - 1) / gobYTexelCount;
				int sourcePosition = 0;
				byte[] tiled = new byte[swizzledMipSizes[mip]];
				for (int gobY = 0; gobY < gobCountY; gobY++)
				{
					for (int gobX = 0; gobX < gobCountX; gobX++)
					{
						for (int blockInGob = 0; blockInGob < gobXTexelCount * gobYTexelCount; blockInGob++)
						{
							int x = (gobX * gobXTexelCount + GobXPosesForTest(blockInGob)) * blocksPerTexel;
							int y = gobY * gobYTexelCount + GobYPosesForTest(blockInGob);
							for (int block = 0; block < blocksPerTexel; block++)
							{
								if (x + block < width && y < height)
								{
									int linearPosition = (y * width + x + block) * blockByteSize;
									linearMips[linearMipIndex].AsSpan(linearPosition, blockByteSize)
										.CopyTo(tiled.AsSpan(sourcePosition + block * blockByteSize, blockByteSize));
								}
							}
							sourcePosition += texelByteSize;
						}
					}
				}
				stream.Write(tiled);
				linearMipIndex++;
			}
			stream.SetLength(checked((layer + 1L) * layerStride));
			stream.Position = stream.Length;
		}
		return stream.ToArray();

		static int GobXPosesForTest(int index) => SwitchGobXPositions[index];
		static int GobYPosesForTest(int index) => SwitchGobYPositions[index];
	}

	private static readonly int[] SwitchGobXPositions =
	[
		0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 1, 1, 0, 0, 1, 1, 2, 2, 3, 3, 2, 2, 3, 3, 2, 2, 3, 3, 2, 2, 3, 3
	];

	private static readonly int[] SwitchGobYPositions =
	[
		0, 1, 0, 1, 2, 3, 2, 3, 4, 5, 4, 5, 6, 7, 6, 7, 0, 1, 0, 1, 2, 3, 2, 3, 4, 5, 4, 5, 6, 7, 6, 7
	];

	[Test]
	public async Task MissingStreamedTexture3DDataReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		var streamData = texture.StreamData ?? throw new InvalidOperationException("The test texture has no streaming info.");
		streamData.Path = "missing.resource";
		streamData.Size = 4;

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task MissingStreamedTextureArrayDataReturnsFalseInsteadOfThrowing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 4;
		var streamData = texture.StreamData ?? throw new InvalidOperationException("The test texture has no streaming info.");
		streamData.Path = "missing.resource";
		streamData.Size = 4;

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}
}

public class TextureWithoutMipCountProxy : DispatchProxy
{
	private ITexture2D m_texture = null!;

	public static ITexture2D Wrap(ITexture2D texture)
	{
		ITexture2D proxy = Create<ITexture2D, TextureWithoutMipCountProxy>();
		((TextureWithoutMipCountProxy)(object)proxy).m_texture = texture;
		return proxy;
	}

	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		ArgumentNullException.ThrowIfNull(targetMethod);
		if (targetMethod.Name == "Has_MipCount_C28")
		{
			return false;
		}
		if (targetMethod.Name == "get_MipMap_C28")
		{
			return true;
		}
		return targetMethod.Invoke(m_texture, args);
	}
}

public class TextureMipMapFlagProxy : DispatchProxy
{
	private ITexture2D m_texture = null!;

	public static ITexture2D Wrap(ITexture2D texture)
	{
		ITexture2D proxy = Create<ITexture2D, TextureMipMapFlagProxy>();
		((TextureMipMapFlagProxy)(object)proxy).m_texture = texture;
		return proxy;
	}

	protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
	{
		ArgumentNullException.ThrowIfNull(targetMethod);
		if (targetMethod.Name == "get_MipMap_C28")
		{
			return true;
		}
		return targetMethod.Invoke(m_texture, args);
	}
}
