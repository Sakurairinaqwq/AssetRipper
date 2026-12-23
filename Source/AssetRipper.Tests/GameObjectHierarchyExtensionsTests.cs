using AssetRipper.Assets.Collections;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_18;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.Primitives;

namespace AssetRipper.Tests;

internal sealed class GameObjectHierarchyExtensionsTests
{
	[Test]
	public async Task GetRootTerminatesAndChoosesStableCycleRepresentative()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject first = collection.CreateGameObject();
		IGameObject second = collection.CreateGameObject();
		ITransform firstTransform = collection.CreateTransform();
		ITransform secondTransform = collection.CreateTransform();
		first.AddComponent(ClassIDType.Transform, firstTransform);
		second.AddComponent(ClassIDType.Transform, secondTransform);
		firstTransform.GameObject_C4P = first;
		secondTransform.GameObject_C4P = second;
		firstTransform.Father_C4P = secondTransform;
		secondTransform.Father_C4P = firstTransform;

		IGameObject root = first.GetRoot();

		await Assert.That(root).IsSameReferenceAs(first);
		await Assert.That(first.GetRootDepth()).IsEqualTo(2);
		await Assert.That(second.GetRootDepth()).IsEqualTo(2);
	}

	[Test]
	public async Task FetchHierarchyStopsAtAncestorCycles()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		(IGameObject root, ITransform rootTransform) = CreateGameObject(collection);
		(IGameObject child, ITransform childTransform) = CreateGameObject(collection);
		rootTransform.Children_C4P.Add(childTransform);
		childTransform.Children_C4P.Add(rootTransform);

		IEditorExtension[] hierarchy = root.FetchHierarchy().Take(5).ToArray();

		await Assert.That(hierarchy.Length).IsEqualTo(4);
		await Assert.That(hierarchy[0]).IsSameReferenceAs(root);
		await Assert.That(hierarchy[1]).IsSameReferenceAs(rootTransform);
		await Assert.That(hierarchy[2]).IsSameReferenceAs(child);
		await Assert.That(hierarchy[3]).IsSameReferenceAs(childTransform);
	}

	[Test]
	public async Task FetchHierarchyPreservesRepeatedChildReferencesAndOrder()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		(IGameObject root, ITransform rootTransform) = CreateGameObject(collection);
		(IGameObject first, ITransform firstTransform) = CreateGameObject(collection);
		(IGameObject second, ITransform secondTransform) = CreateGameObject(collection);
		rootTransform.Children_C4P.Add(firstTransform);
		rootTransform.Children_C4P.Add(secondTransform);
		rootTransform.Children_C4P.Add(firstTransform);

		IEditorExtension[] hierarchy = root.FetchHierarchy().ToArray();

		await Assert.That(hierarchy.Length).IsEqualTo(8);
		await Assert.That(hierarchy[0]).IsSameReferenceAs(root);
		await Assert.That(hierarchy[1]).IsSameReferenceAs(rootTransform);
		await Assert.That(hierarchy[2]).IsSameReferenceAs(first);
		await Assert.That(hierarchy[3]).IsSameReferenceAs(firstTransform);
		await Assert.That(hierarchy[4]).IsSameReferenceAs(second);
		await Assert.That(hierarchy[5]).IsSameReferenceAs(secondTransform);
		await Assert.That(hierarchy[6]).IsSameReferenceAs(first);
		await Assert.That(hierarchy[7]).IsSameReferenceAs(firstTransform);
	}

	[Test]
	public async Task SetPrefabInternalHandlesCyclicLegacyHierarchy()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2017);
		(IGameObject root, ITransform rootTransform) = CreateGameObject(collection);
		(IGameObject child, ITransform childTransform) = CreateGameObject(collection);
		rootTransform.Children_C4P.Add(childTransform);
		childTransform.Children_C4P.Add(rootTransform);
		IEditorExtension[] hierarchy = root.FetchHierarchy().Take(5).ToArray();
		await Assert.That(hierarchy.Length).IsEqualTo(4);
		var prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;

		prefab.SetPrefabInternal();

		await Assert.That(root.PrefabInternal_C18P).IsSameReferenceAs(prefab);
		await Assert.That(rootTransform.PrefabInternal_C18P).IsSameReferenceAs(prefab);
		await Assert.That(child.PrefabInternal_C18P).IsSameReferenceAs(prefab);
		await Assert.That(childTransform.PrefabInternal_C18P).IsSameReferenceAs(prefab);
	}

	[Test]
	public async Task GetRootFallsBackWhenTransformGameObjectPointerIsMissing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);

		IGameObject root = gameObject.GetRoot();

		await Assert.That(root).IsSameReferenceAs(gameObject);
	}

	[Test]
	public async Task GetRootTraversesPastParentTransformWithoutGameObjectPointer()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject ancestor = collection.CreateGameObject();
		ITransform ancestorTransform = collection.CreateTransform();
		ancestor.AddComponent(ClassIDType.Transform, ancestorTransform);
		ancestorTransform.GameObject_C4P = ancestor;

		IGameObject descendant = collection.CreateGameObject();
		ITransform descendantTransform = collection.CreateTransform();
		descendant.AddComponent(ClassIDType.Transform, descendantTransform);
		descendantTransform.GameObject_C4P = descendant;

		ITransform missingGameObjectTransform = collection.CreateTransform();
		descendantTransform.Father_C4P = missingGameObjectTransform;
		missingGameObjectTransform.Father_C4P = ancestorTransform;

		IGameObject root = descendant.GetRoot();

		await Assert.That(root).IsSameReferenceAs(ancestor);
	}

	private static (IGameObject GameObject, ITransform Transform) CreateGameObject(ProcessedAssetCollection collection)
	{
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		return (gameObject, transform);
	}
}
