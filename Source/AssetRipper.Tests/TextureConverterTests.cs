using AssetRipper.Export.Modules.Textures;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_117;
using AssetRipper.SourceGenerated.Classes.ClassID_187;
using AssetRipper.SourceGenerated.Classes.ClassID_188;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal class TextureConverterTests
{
	[Test]
	public async Task Texture2DArrayRejectsDataContainingOnlyOneLayer()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 8;
		texture.ImageData = [1, 2, 3, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task Texture2DArrayDecodesAllLayersWithSupportedGraphicsFormat()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 8;
		texture.ImageData = [1, 2, 3, 4, 5, 6, 7, 8];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Width).IsEqualTo(1);
		await Assert.That(bitmap.Height).IsEqualTo(1);
		await Assert.That(bitmap.Depth).IsEqualTo(2);
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })).IsTrue();
	}

	[Test]
	public async Task Texture2DArraySkipsMipDataBetweenBaseLayers()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 2;
		texture.Height = 1;
		texture.Depth = 2;
		texture.MipCount = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 24;
		texture.ImageData = [1, 2, 3, 4, 5, 6, 7, 8, 90, 90, 90, 90, 9, 10, 11, 12, 13, 14, 15, 16, 91, 91, 91, 91];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(Enumerable.Range(1, 16).Select(value => (byte)value))).IsTrue();
	}

	[Test]
	public async Task Texture3DReadsBaseSlicesBeforeTrailingMipData()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 2;
		texture.Height = 1;
		texture.Depth = 2;
		texture.MipCount = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.CompleteImageSize_UInt32 = 20;
		texture.ImageData = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 90, 90, 90, 90];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(Enumerable.Range(1, 16).Select(value => (byte)value))).IsTrue();
	}

	[Test]
	public async Task Texture2DArrayFlipsEachLayerWithoutReorderingLayerData()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Width = 1;
		texture.Height = 2;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.DataSize = 16;
		texture.ImageData = [1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(new byte[]
		{
			2, 2, 2, 2, 1, 1, 1, 1,
			4, 4, 4, 4, 3, 3, 3, 3,
		})).IsTrue();
	}

	[Test]
	public async Task Texture2DArrayUnpacksDxt5NormalMapsInEveryLayer()
	{
		var collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		ITexture2DArray texture = collection.CreateTexture2DArray();
		await Assert.That(texture.Has_UsageMode()).IsTrue();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.UsageModeE = TextureUsageMode.NormalmapDXT5nm;
		texture.DataSize = 8;
		texture.ImageData = [127, 127, 0, 255, 127, 127, 0, 255];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(string.Join(',', bitmap.Bits.ToArray())).IsEqualTo("255,127,127,127,255,127,127,127");
	}

	[Test]
	public async Task CubemapArrayUnpacksDxt5NormalMapsInEveryFace()
	{
		var collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		ICubemapArray texture = collection.CreateCubemapArray();
		await Assert.That(texture.Has_UsageMode()).IsTrue();
		texture.Width = 1;
		texture.CubemapCount = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.UsageModeE = TextureUsageMode.NormalmapDXT5nm;
		texture.DataSize = 24;
		texture.ImageData = Enumerable.Repeat(new byte[] { 127, 127, 0, 255 }, 6).SelectMany(pixel => pixel).ToArray();

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Depth).IsEqualTo(6);
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(Enumerable.Repeat(new byte[] { 255, 127, 127, 127 }, 6).SelectMany(pixel => pixel))).IsTrue();
	}

	[Test]
	public async Task Texture3DStillAcceptsImageSizeIncludingAllDepthSlices()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		if (texture.Has_CompleteImageSize_UInt32())
		{
			texture.CompleteImageSize_UInt32 = 8;
		}
		else
		{
			texture.CompleteImageSize_Int32 = 8;
		}
		texture.ImageData = [1, 2, 3, 4, 5, 6, 7, 8];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Width).IsEqualTo(1);
		await Assert.That(bitmap.Height).IsEqualTo(1);
		await Assert.That(bitmap.Depth).IsEqualTo(2);
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 })).IsTrue();
	}

	[Test]
	public async Task Texture3DFlipsEachDepthSliceIndependently()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		texture.Width = 1;
		texture.Height = 2;
		texture.Depth = 2;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		if (texture.Has_CompleteImageSize_UInt32())
		{
			texture.CompleteImageSize_UInt32 = 16;
		}
		else
		{
			texture.CompleteImageSize_Int32 = 16;
		}
		texture.ImageData = [1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(bitmap.Bits.ToArray().SequenceEqual(new byte[]
		{
			2, 2, 2, 2, 1, 1, 1, 1,
			4, 4, 4, 4, 3, 3, 3, 3,
		})).IsTrue();
	}

	[Test]
	public async Task Texture3DUsesUsageModeForNormalMapWhenLightmapFormatIsMissing()
	{
		var collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		ITexture3D texture = collection.CreateTexture3D();
		await Assert.That(texture.Has_LightmapFormat()).IsFalse();
		texture.Width = 1;
		texture.Height = 1;
		texture.Depth = 1;
		texture.Format = (int)GraphicsFormat.R8G8B8A8_UNorm;
		texture.UsageModeE = TextureUsageMode.NormalmapDXT5nm;
		if (texture.Has_CompleteImageSize_UInt32())
		{
			texture.CompleteImageSize_UInt32 = 4;
		}
		else
		{
			texture.CompleteImageSize_Int32 = 4;
		}
		texture.ImageData = [127, 127, 0, 255];

		bool result = TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap);

		await Assert.That(result).IsTrue();
		await Assert.That(texture.GetLightmapFormat()).IsEqualTo(TextureUsageMode.NormalmapDXT5nm);
		await Assert.That(string.Join(',', bitmap.Bits.ToArray())).IsEqualTo("255,127,127,127");
	}
}
