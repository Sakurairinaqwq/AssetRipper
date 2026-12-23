using AssetRipper.Assets.Collections;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_117;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal class Texture3DExtensionsTests
{
	[Test]
	[Arguments(1, 1, 1, 1)]
	[Arguments(8, 1, 1, 4)]
	[Arguments(1, 1, 8, 4)]
	[Arguments(8, 4, 2, 4)]
	[Arguments(7, 3, 1, 3)]
	public async Task GetMipCountIncludesBaseLevelAndAllDimensions(int width, int height, int depth, int expectedMipCount)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(4, 7));
		ITexture3D texture = collection.CreateTexture3D();
		await Assert.That(texture.Has_MipCount()).IsFalse();

		texture.Width = width;
		texture.Height = height;
		texture.Depth = depth;
		texture.MipMap = true;

		await Assert.That(texture.GetMipCount()).IsEqualTo(expectedMipCount);
	}

	[Test]
	public async Task GetMipCountUsesOneLevelWhenMipMapsAreDisabled()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(4, 7));
		ITexture3D texture = collection.CreateTexture3D();
		await Assert.That(texture.Has_MipCount()).IsFalse();

		texture.Width = 8;
		texture.Height = 8;
		texture.Depth = 8;
		texture.MipMap = false;

		await Assert.That(texture.GetMipCount()).IsEqualTo(1);
	}

	[Test]
	public async Task GetMipCountPreservesExplicitSerializedValue()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture3D texture = collection.CreateTexture3D();
		await Assert.That(texture.Has_MipCount()).IsTrue();

		texture.MipMap = true;
		texture.MipCount = 6;

		await Assert.That(texture.GetMipCount()).IsEqualTo(6);
	}
}
