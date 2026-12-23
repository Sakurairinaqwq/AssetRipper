using AssetRipper.Assets.Collections;
using AssetRipper.Checksum;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Primitives;
using AssetRipper.Processing.AnimationClips;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.AnimationClip.GenericBinding;

namespace AssetRipper.Tests.AnimationClipTests;

public class CustomCurveResolverTests
{
	[Test]
	[Arguments(BindingCustomType.SpriteRenderer)]
	[Arguments(BindingCustomType.MonoBehaviour)]
	[Arguments(BindingCustomType.Light)]
	[Arguments(BindingCustomType.RendererShadows)]
	[Arguments(BindingCustomType.RectTransform)]
	[Arguments(BindingCustomType.LineRenderer)]
	[Arguments(BindingCustomType.TrailRenderer)]
	[Arguments(BindingCustomType.PositionConstraint)]
	[Arguments(BindingCustomType.RotationConstraint)]
	[Arguments(BindingCustomType.ScaleConstraint)]
	[Arguments(BindingCustomType.AimConstraint)]
	[Arguments(BindingCustomType.LookAtConstraint)]
	[Arguments(BindingCustomType.Camera)]
	public async Task UnknownPropertyOnKnownBindingTypeKeepsARecoverableAttributeName(BindingCustomType type)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		CustomCurveResolver resolver = new(collection.CreateAnimationClip());
		const uint attribute = 0xDEADBEEF;

		string name = resolver.ToAttributeName(type, attribute, string.Empty);

		await Assert.That(name.StartsWith($"{type}_0x{attribute:X}_", StringComparison.Ordinal)).IsTrue();
		await Assert.That(Crc32Algorithm.HashUTF8(name)).IsEqualTo(attribute);
	}

	[Test]
	public async Task UnknownBindingTypeKeepsARecoverableAttributeName()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		CustomCurveResolver resolver = new(collection.CreateAnimationClip());
		const BindingCustomType unknownType = (BindingCustomType)255;
		const uint attribute = 0xDEADBEEF;

		string name = resolver.ToAttributeName(unknownType, attribute, string.Empty);

		await Assert.That(name.StartsWith($"255_0x{attribute:X}_", StringComparison.Ordinal)).IsTrue();
		await Assert.That(Crc32Algorithm.HashUTF8(name)).IsEqualTo(attribute);
	}

	[Test]
	public async Task KnownSpriteAttributeKeepsItsOriginalName()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		CustomCurveResolver resolver = new(collection.CreateAnimationClip());

		string name = resolver.ToAttributeName(BindingCustomType.SpriteRenderer, 0, string.Empty);

		await Assert.That(name).IsEqualTo("m_Sprite");
	}

	[Test]
	public async Task KnownConstraintAttributeKeepsItsSourceIndex()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		CustomCurveResolver resolver = new(collection.CreateAnimationClip());

		string name = resolver.ToAttributeName(BindingCustomType.PositionConstraint, 3 << 8 | 11, string.Empty);

		await Assert.That(name).IsEqualTo("m_Sources.Array.data[3].sourceTransform");
	}

	[Test]
	public async Task CustomAttributeResolutionIsCachedPerTypeHashAndPath()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 1));
		CustomCurveResolver resolver = new(collection.CreateAnimationClip());
		const uint attribute = 0xDEADBEEF;

		string first = resolver.ToAttributeName(BindingCustomType.BlendShape, attribute, "Root/Body");
		string repeated = resolver.ToAttributeName(BindingCustomType.BlendShape, attribute, "Root/Body");
		await Assert.That(repeated).IsEqualTo(first);
		await Assert.That(resolver.CachedAttributeCount).IsEqualTo(1);

		resolver.ToAttributeName(BindingCustomType.BlendShape, attribute, "Root/Face");
		resolver.ToAttributeName(BindingCustomType.RendererMaterial, attribute, "Root/Body");
		await Assert.That(resolver.CachedAttributeCount).IsEqualTo(3);
	}
}
