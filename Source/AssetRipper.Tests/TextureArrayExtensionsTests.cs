using AssetRipper.Assets.Collections;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_187;
using AssetRipper.SourceGenerated.Classes.ClassID_188;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class TextureArrayExtensionsTests
{
	[Test]
	public async Task Texture2DArrayCompleteImageSizeRejectsNonDivisibleOrOverflowingData()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2DArray texture = collection.CreateTexture2DArray();
		texture.Depth = 2;

		texture.DataSize = 9;
		await Assert.That(texture.GetCompleteImageSize()).IsEqualTo(0);

		texture.DataSize = uint.MaxValue;
		await Assert.That(texture.GetCompleteImageSize()).IsEqualTo(0);
	}

	[Test]
	public async Task CubemapArrayCompleteImageSizeRejectsNonDivisibleData()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ICubemapArray texture = collection.CreateCubemapArray();
		texture.CubemapCount = 1;
		texture.DataSize = 25;

		await Assert.That(texture.GetCompleteImageSize()).IsEqualTo(0);
	}
}
