using AssetRipper.SourceGenerated.Classes.ClassID_213;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.Rectf;
using AssetRipper.SourceGenerated.Subclasses.SpriteAtlasData;

namespace AssetRipper.Export.Modules.Textures;

public static class SpriteConverter
{
	public static bool Supported(ISprite sprite)
	{
		return TryGetSpriteTexture(sprite, out ITexture2D? texture, out _, out _, out _) && texture.CheckAssetIntegrity();
	}

	public static bool TryConvertToBitmap(ISprite sprite, out DirectBitmap bitmap)
	{
		if (!TryGetSpriteTexture(sprite, out ITexture2D? texture, out IRectf? rect, out bool isPacked, out SpritePackingRotation rotation)
			|| !TextureConverter.TryConvertToBitmap(texture, out DirectBitmap textureBitmap)
			|| textureBitmap.Depth != 1
			|| !TryGetCropRanges(rect, textureBitmap, out Range xRange, out Range yRange))
		{
			return ReturnFalse(out bitmap);
		}

		bitmap = textureBitmap.Crop(xRange, yRange);
		if (isPacked)
		{
			switch (rotation)
			{
				case SpritePackingRotation.None:
					break;
				case SpritePackingRotation.FlipHorizontal:
					bitmap.FlipX();
					break;
				case SpritePackingRotation.FlipVertical:
					bitmap.FlipY();
					break;
				case SpritePackingRotation.Rotate180:
					bitmap.Rotate180();
					break;
				case SpritePackingRotation.Rotate90:
					// TextureConverter has already changed the image to top-left row order.
					bitmap.Rotate90();
					break;
				default:
					return ReturnFalse(out bitmap);
			}
		}
		return true;
	}

	private static bool TryGetSpriteTexture(ISprite sprite,
		[NotNullWhen(true)] out ITexture2D? texture,
		[NotNullWhen(true)] out IRectf? rect,
		out bool isPacked,
		out SpritePackingRotation rotation)
	{
		if (sprite.SpriteAtlasP is { } atlas && sprite.Has_RenderDataKey()
			&& atlas.RenderDataMap.TryGetValue(sprite.RenderDataKey, out ISpriteAtlasData? atlasData)
			&& atlasData is not null
			&& atlasData.Texture.TryGetAsset(atlas.Collection) is { } atlasTexture)
		{
			texture = atlasTexture;
			rect = atlasData.TextureRect;
			isPacked = atlasData.IsPacked;
			rotation = atlasData.PackingRotation;
		}
		else
		{
			texture = sprite.TryGetTexture();
			rect = sprite.RD.TextureRect;
			isPacked = sprite.RD.IsPacked;
			rotation = sprite.RD.PackingRotation;
		}
		return texture is not null;
	}

	private static bool TryGetCropRanges(IRectf rect, DirectBitmap bitmap, out Range xRange, out Range yRange)
	{
		xRange = default;
		yRange = default;
		if (!float.IsFinite(rect.X) || !float.IsFinite(rect.Y) || !float.IsFinite(rect.Width) || !float.IsFinite(rect.Height)
			|| rect.Width <= 0 || rect.Height <= 0)
		{
			return false;
		}

		double left = Math.Max(0, Math.Floor(rect.X));
		double bottom = Math.Max(0, Math.Floor(rect.Y));
		double right = Math.Min(bitmap.Width, Math.Ceiling((double)rect.X + rect.Width));
		double top = Math.Min(bitmap.Height, Math.Ceiling((double)rect.Y + rect.Height));
		if (right <= left || top <= bottom)
		{
			return false;
		}
		xRange = (int)left..(int)right;
		// Sprite rectangles use a bottom-left origin, while decoded bitmaps use a top-left origin.
		yRange = (bitmap.Height - (int)top)..(bitmap.Height - (int)bottom);
		return true;
	}

	private static bool ReturnFalse(out DirectBitmap bitmap)
	{
		bitmap = DirectBitmap.Empty;
		return false;
	}
}
