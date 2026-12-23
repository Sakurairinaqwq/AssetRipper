using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Processing.Scenes;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class SceneDefinitionProcessorTests
{
	[Test]
	public async Task StableSceneGuidIsDeterministicForTheSameNormalizedPath()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		UnityGuid first = SceneDefinitionProcessor.CreateStableSceneGuid(collection, "Assets\\Scenes\\Main");
		UnityGuid second = SceneDefinitionProcessor.CreateStableSceneGuid(collection, "Assets/Scenes/Main");

		await Assert.That(first).IsEqualTo(second);
		await Assert.That(first.IsZero).IsFalse();
	}

	[Test]
	public async Task StableSceneGuidChangesWhenTheScenePathChanges()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		UnityGuid first = SceneDefinitionProcessor.CreateStableSceneGuid(collection, "Assets/Scenes/Main");
		UnityGuid second = SceneDefinitionProcessor.CreateStableSceneGuid(collection, "Assets/Scenes/Other");

		await Assert.That(first).IsNotEqualTo(second);
	}

	[Test]
	public async Task StableSceneGuidFallbackUsesCollectionIdentityWhenPathIsMissing()
	{
		ProcessedAssetCollection firstCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		firstCollection.FilePath = "/source/first.assets";
		ProcessedAssetCollection secondCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		secondCollection.FilePath = "/source/second.assets";

		UnityGuid first = SceneDefinitionProcessor.CreateStableSceneGuid(firstCollection, null);
		UnityGuid repeated = SceneDefinitionProcessor.CreateStableSceneGuid(firstCollection, null);
		UnityGuid second = SceneDefinitionProcessor.CreateStableSceneGuid(secondCollection, null);

		await Assert.That(first).IsEqualTo(repeated);
		await Assert.That(first).IsNotEqualTo(second);
	}

	[Test]
	public async Task CollectionLookupPreservesFirstNameMatchAndReturnsNullForMissingNames()
	{
		ProcessedAssetCollection firstCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		firstCollection.Name = "SharedScene";
		ProcessedAssetCollection secondCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		secondCollection.Name = "SharedScene";

		Dictionary<string, AssetCollection> collectionsByName = SceneDefinitionProcessor.CreateCollectionLookup([firstCollection, secondCollection]);

		await Assert.That(SceneDefinitionProcessor.FindCollectionByName(collectionsByName, "SharedScene")).IsSameReferenceAs(firstCollection);
		await Assert.That(SceneDefinitionProcessor.FindCollectionByName(collectionsByName, "MissingScene")).IsNull();
	}
}
