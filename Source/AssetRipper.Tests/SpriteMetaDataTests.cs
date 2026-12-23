using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_213;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.SpriteBone;
using AssetRipper.SourceGenerated.Subclasses.SpriteMetaData;

namespace AssetRipper.Tests;

internal class SpriteMetaDataTests
{
	[Test]
	public async Task FillingSpriteMetaDataPreservesSourceBonesAcrossRepeatedExports()
	{
		var collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ISprite sprite = collection.CreateSprite()!;
		sprite.Rect.X = 0;
		sprite.Rect.Y = 0;
		sprite.Rect.Width = 80;
		sprite.Rect.Height = 40;
		sprite.RD.TextureRect.X = 0;
		sprite.RD.TextureRect.Y = 0;
		sprite.RD.TextureRect.Width = 80;
		sprite.RD.TextureRect.Height = 40;
		sprite.Pivot!.SetValues(.5f, .5f);
		sprite.PixelsToUnits = 10;
		ISpriteBone rootBone = sprite.Bones!.AddNew();
		rootBone.ParentId = -1;
		rootBone.Position.SetValues(1, 2, 3);
		rootBone.Length = 4;
		ISpriteBone childBone = sprite.Bones.AddNew();
		childBone.ParentId = 0;
		childBone.Position.SetValues(5, 6, 7);
		childBone.Length = 8;
		ISpriteMetaData first = SpriteMetaData.Create(collection.Version)!;
		ISpriteMetaData second = SpriteMetaData.Create(collection.Version)!;

		first.FillSpriteMetaData(sprite, null);
		second.FillSpriteMetaData(sprite, null);

		await Assert.That((rootBone.Position.X, rootBone.Position.Y, rootBone.Position.Z, rootBone.Length)).IsEqualTo((1f, 2f, 3f, 4f));
		await Assert.That((childBone.Position.X, childBone.Position.Y, childBone.Position.Z, childBone.Length)).IsEqualTo((5f, 6f, 7f, 8f));
		var firstBones = first.Bones!;
		var secondBones = second.Bones!;
		await Assert.That(firstBones.Count).IsEqualTo(2);
		await Assert.That(rootBone.ParentId).IsEqualTo(-1);
		await Assert.That(firstBones[0].ParentId).IsEqualTo(-1);
		await Assert.That((firstBones[0].Position.X, firstBones[0].Position.Y, firstBones[0].Position.Z, firstBones[0].Length)).IsEqualTo((50f, 40f, 30f, 40f));
		await Assert.That((firstBones[1].Position.X, firstBones[1].Position.Y, firstBones[1].Position.Z, firstBones[1].Length)).IsEqualTo((50f, 60f, 70f, 80f));
		await Assert.That((secondBones[0].Position.X, secondBones[0].Position.Y, secondBones[0].Position.Z, secondBones[0].Length))
			.IsEqualTo((firstBones[0].Position.X, firstBones[0].Position.Y, firstBones[0].Position.Z, firstBones[0].Length));
		await Assert.That((secondBones[1].Position.X, secondBones[1].Position.Y, secondBones[1].Position.Z, secondBones[1].Length))
			.IsEqualTo((firstBones[1].Position.X, firstBones[1].Position.Y, firstBones[1].Position.Z, firstBones[1].Length));
	}
}
