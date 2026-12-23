using AssetRipper.Export.Modules.Textures;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_213;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_687078895;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.Rectf;

namespace AssetRipper.Tests;

internal class SpriteConverterTests
{
	[Test]
	public async Task SpriteUsesItsBottomLeftTextureRectangleInsteadOfTheWholeTexture()
	{
		ISprite sprite = CreateSprite(4, 4, Enumerable.Range(0, 16).Select(value => (byte)value).ToArray());
		SetRectangle(sprite.RD.TextureRect, 1, 1, 2, 2);

		bool success = SpriteConverter.TryConvertToBitmap(sprite, out DirectBitmap bitmap);

		await Assert.That(success).IsTrue();
		await Assert.That((bitmap.Width, bitmap.Height)).IsEqualTo((2, 2));
		await Assert.That(GetPixelValues(bitmap)).IsEqualTo("9,10,5,6");
	}

	[Test]
	[Arguments(SpritePackingRotation.None, 2, 3, "4,5,2,3,0,1")]
	[Arguments(SpritePackingRotation.FlipHorizontal, 2, 3, "5,4,3,2,1,0")]
	[Arguments(SpritePackingRotation.FlipVertical, 2, 3, "0,1,2,3,4,5")]
	[Arguments(SpritePackingRotation.Rotate180, 2, 3, "1,0,3,2,5,4")]
	[Arguments(SpritePackingRotation.Rotate90, 3, 2, "0,2,4,1,3,5")]
	public async Task PackedSpriteRestoresItsOriginalOrientation(SpritePackingRotation rotation, int width, int height, string expectedPixels)
	{
		ISprite sprite = CreateSprite(2, 3, [0, 1, 2, 3, 4, 5]);
		sprite.RD.SettingsRaw = 1u | (uint)rotation << 2;

		bool success = SpriteConverter.TryConvertToBitmap(sprite, out DirectBitmap bitmap);

		await Assert.That(success).IsTrue();
		await Assert.That((bitmap.Width, bitmap.Height)).IsEqualTo((width, height));
		await Assert.That(GetPixelValues(bitmap)).IsEqualTo(expectedPixels);
	}

	[Test]
	public async Task SpriteWithoutDirectTextureUsesAtlasTextureAndRectangle()
	{
		ISprite sprite = CreateSprite(4, 2, [0, 1, 2, 3, 4, 5, 6, 7]);
		ITexture2D texture = sprite.TryGetTexture()!;
		sprite.RD.Texture.SetAsset(sprite.Collection, null);
		var collection = (AssetRipper.Assets.Collections.ProcessedAssetCollection)sprite.Collection;
		ISpriteAtlas atlas = collection.CreateSpriteAtlas();
		sprite.SpriteAtlasP = atlas;
		var renderDataKey = sprite.RenderDataKey!;
		var atlasEntry = atlas.RenderDataMap.AddNew();
		var atlasKey = atlasEntry.Key!;
		atlasKey.Key!.CopyValues((UnityGuid)renderDataKey.Key);
		atlasKey.Value = renderDataKey.Value;
		atlasEntry.Value.Texture.SetAsset(collection, texture);
		SetRectangle(atlasEntry.Value.TextureRect, 1, 0, 2, 1);
		atlasEntry.Value.SettingsRaw = 1u | (uint)SpritePackingRotation.FlipHorizontal << 2;

		bool supported = SpriteConverter.Supported(sprite);
		bool success = SpriteConverter.TryConvertToBitmap(sprite, out DirectBitmap bitmap);

		await Assert.That(supported).IsTrue();
		await Assert.That(success).IsTrue();
		await Assert.That((bitmap.Width, bitmap.Height)).IsEqualTo((2, 1));
		await Assert.That(GetPixelValues(bitmap)).IsEqualTo("2,1");
	}

	[Test]
	public async Task SpriteFallsBackToDirectTextureWhenAtlasTextureCannotBeResolved()
	{
		ISprite sprite = CreateSprite(4, 2, [0, 1, 2, 3, 4, 5, 6, 7]);
		var collection = (AssetRipper.Assets.Collections.ProcessedAssetCollection)sprite.Collection;
		ISpriteAtlas atlas = collection.CreateSpriteAtlas();
		sprite.SpriteAtlasP = atlas;
		var renderDataKey = sprite.RenderDataKey!;
		var atlasEntry = atlas.RenderDataMap.AddNew();
		var atlasKey = atlasEntry.Key!;
		atlasKey.Key!.CopyValues((UnityGuid)renderDataKey.Key);
		atlasKey.Value = renderDataKey.Value;

		bool success = SpriteConverter.TryConvertToBitmap(sprite, out DirectBitmap bitmap);

		await Assert.That(success).IsTrue();
		await Assert.That((bitmap.Width, bitmap.Height)).IsEqualTo((4, 2));
		await Assert.That(GetPixelValues(bitmap)).IsEqualTo("4,5,6,7,0,1,2,3");
	}

	[Test]
	[Arguments(0f, 0f, 0f, 1f)]
	[Arguments(0f, 0f, 1f, -1f)]
	[Arguments(4f, 0f, 1f, 1f)]
	[Arguments(0f, float.NaN, 1f, 1f)]
	[Arguments(0f, 0f, float.PositiveInfinity, 1f)]
	public async Task InvalidSpriteRectangleReturnsFalse(float x, float y, float width, float height)
	{
		ISprite sprite = CreateSprite(2, 2, [0, 1, 2, 3]);
		SetRectangle(sprite.RD.TextureRect, x, y, width, height);

		bool success = SpriteConverter.TryConvertToBitmap(sprite, out DirectBitmap bitmap);

		await Assert.That(success).IsFalse();
		await Assert.That(bitmap.IsEmpty).IsTrue();
	}

	[Test]
	public async Task PartlyOutsideSpriteRectangleClampsToTheTexture()
	{
		ISprite sprite = CreateSprite(2, 2, [0, 1, 2, 3]);
		SetRectangle(sprite.RD.TextureRect, -1, 0, 2, 1);

		bool success = SpriteConverter.TryConvertToBitmap(sprite, out DirectBitmap bitmap);

		await Assert.That(success).IsTrue();
		await Assert.That((bitmap.Width, bitmap.Height)).IsEqualTo((1, 1));
		await Assert.That(GetPixelValues(bitmap)).IsEqualTo("0");
	}

	private static ISprite CreateSprite(int width, int height, byte[] pixelValues)
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2D texture = collection.CreateTexture2D();
		texture.Width_C28 = width;
		texture.Height_C28 = height;
		texture.ImageCount_C28 = 1;
		texture.Format_C28E = TextureFormat.RGBA32;
		texture.ImageData_C28 = pixelValues.SelectMany(value => new byte[] { value, value, value, value }).ToArray();
		ISprite sprite = collection.CreateSprite();
		sprite.RD.Texture.SetAsset(collection, texture);
		SetRectangle(sprite.RD.TextureRect, 0, 0, width, height);
		return sprite;
	}

	private static void SetRectangle(IRectf rect, float x, float y, float width, float height)
	{
		rect.X = x;
		rect.Y = y;
		rect.Width = width;
		rect.Height = height;
	}

	private static string GetPixelValues(DirectBitmap bitmap) =>
		string.Join(',', bitmap.Bits.ToArray().Where((_, index) => index % bitmap.PixelSize == 0));
}
