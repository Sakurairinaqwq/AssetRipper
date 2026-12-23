using System.Collections;
using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Primitives;
using AssetRipper.Processing.Prefabs;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_1001;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class PrefabHierarchyObjectTests
{
	[Test]
	public async Task RootLookupTraversesLargeHierarchyOnceAndPreservesResolvedRoot()
	{
		const int gameObjectCount = 2048;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		List<IGameObject> gameObjects = new(gameObjectCount);
		List<ITransform> transforms = new(gameObjectCount);
		for (int i = 0; i < gameObjectCount; i++)
		{
			IGameObject gameObject = collection.CreateGameObject();
			ITransform transform = collection.CreateTransform();
			gameObject.AddComponent(ClassIDType.Transform, transform);
			transform.GameObject_C4P = gameObject;
			gameObjects.Add(gameObject);
			transforms.Add(transform);
		}
		for (int i = 1; i < gameObjectCount; i++)
		{
			transforms[i].Father_C4P = transforms[i - 1];
			transforms[i - 1].Children_C4P.Add(transforms[i]);
		}

		Dictionary<IGameObject, IGameObject> roots = PrefabProcessor.CreateRootLookup(gameObjects, out int parentLinkVisits);

		await Assert.That(roots.Count).IsEqualTo(gameObjectCount);
		await Assert.That(roots.Values.All(root => ReferenceEquals(root, gameObjects[0]))).IsTrue();
		await Assert.That(parentLinkVisits).IsEqualTo(gameObjectCount);
	}

	[Test]
	public async Task RootLookupKeepsStableRepresentativeForCyclesRegardlessOfInputOrder()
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

		Dictionary<IGameObject, IGameObject> roots = PrefabProcessor.CreateRootLookup([second, first], out _);

		await Assert.That(ReferenceEquals(roots[first], first)).IsTrue();
		await Assert.That(ReferenceEquals(roots[second], first)).IsTrue();
	}

	[Test]
	public async Task RootLookupFallsBackWhenTransformGameObjectPointerIsMissing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);

		Dictionary<IGameObject, IGameObject> roots = PrefabProcessor.CreateRootLookup([gameObject], out _);

		await Assert.That(roots[gameObject]).IsSameReferenceAs(gameObject);
	}

	[Test]
	public async Task RootLookupTraversesPastParentTransformWithoutGameObjectPointer()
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

		Dictionary<IGameObject, IGameObject> roots = PrefabProcessor.CreateRootLookup([descendant], out _);

		await Assert.That(roots[descendant]).IsSameReferenceAs(ancestor);
	}

	[Test]
	public async Task CollectHierarchyAssetsEnumeratesOnceAndPreservesOrderAndDuplicates()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject firstGameObject = collection.CreateGameObject();
		IPrefabInstance firstPrefab = collection.CreatePrefabInstance();
		IGameObject secondGameObject = collection.CreateGameObject();
		IPrefabInstance secondPrefab = collection.CreatePrefabInstance();
		CountingAssetEnumerable assets = new([firstGameObject, firstPrefab, firstGameObject, secondGameObject, secondPrefab, firstPrefab]);

		var collectedAssets = PrefabProcessor.CollectHierarchyAssets(assets);
		List<IGameObject> gameObjects = collectedAssets.GameObjects;
		List<IPrefabInstance> prefabs = collectedAssets.Prefabs;

		await Assert.That(assets.EnumerationCount).IsEqualTo(1);
		await Assert.That(gameObjects.Count).IsEqualTo(3);
		await Assert.That(gameObjects[0]).IsSameReferenceAs(firstGameObject);
		await Assert.That(gameObjects[1]).IsSameReferenceAs(firstGameObject);
		await Assert.That(gameObjects[2]).IsSameReferenceAs(secondGameObject);
		await Assert.That(prefabs.Count).IsEqualTo(3);
		await Assert.That(prefabs[0]).IsSameReferenceAs(firstPrefab);
		await Assert.That(prefabs[1]).IsSameReferenceAs(secondPrefab);
		await Assert.That(prefabs[2]).IsSameReferenceAs(firstPrefab);
	}

	[Test]
	public async Task CyclicTransformChildrenAreIncludedOnlyOnce()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = root;
		transform.Children_C4P.Add(transform);

		IPrefabInstance prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;

		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(collection, root, prefab);

		await Assert.That(hierarchy.GameObjects.Count).IsEqualTo(1);
		await Assert.That(hierarchy.Components.Count).IsEqualTo(1);
		await Assert.That(hierarchy.Components[0]).IsSameReferenceAs(transform);
	}

	[Test]
	public async Task ParentTransformRecoversChildMissingFromParentsChildrenList()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		IGameObject child = collection.CreateGameObject();
		ITransform rootTransform = collection.CreateTransform();
		ITransform childTransform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, rootTransform);
		child.AddComponent(ClassIDType.Transform, childTransform);
		rootTransform.GameObject_C4P = root;
		childTransform.GameObject_C4P = child;
		childTransform.Father_C4P = rootTransform;

		Dictionary<IGameObject, IGameObject> roots = PrefabProcessor.CreateRootLookup([root, child], out _);
		IPrefabInstance prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;
		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(collection, root, prefab,
			new[] { root, child }.Where(gameObject => ReferenceEquals(roots[gameObject], root)));

		await Assert.That(hierarchy.GameObjects.Count).IsEqualTo(2);
		await Assert.That(hierarchy.GameObjects.Contains(child)).IsTrue();
		await Assert.That(hierarchy.Components.Contains(childTransform)).IsTrue();
	}

	[Test]
	public async Task ReferencedNestedPrefabInstanceIsIncludedOnce()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = root;
		IPrefabInstance prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;
		IPrefabInstance nestedPrefab = collection.CreatePrefabInstance();
		root.PrefabInstance_C18P = nestedPrefab;
		transform.PrefabInstance_C18P = nestedPrefab;

		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(collection, root, prefab);

		await Assert.That(hierarchy.PrefabInstances.Count).IsEqualTo(1);
		await Assert.That(hierarchy.PrefabInstances[0]).IsSameReferenceAs(nestedPrefab);
		await Assert.That(nestedPrefab.MainAsset).IsSameReferenceAs(hierarchy);
		await Assert.That(hierarchy.ExportableAssets.Contains(nestedPrefab)).IsTrue();
	}

	[Test]
	public async Task DistinctNestedPrefabInstancesAreAllIncluded()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		IGameObject child = collection.CreateGameObject();
		ITransform rootTransform = collection.CreateTransform();
		ITransform childTransform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, rootTransform);
		child.AddComponent(ClassIDType.Transform, childTransform);
		rootTransform.GameObject_C4P = root;
		childTransform.GameObject_C4P = child;
		rootTransform.Children_C4P.Add(childTransform);

		IPrefabInstance prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;
		IPrefabInstance rootNestedPrefab = collection.CreatePrefabInstance();
		IPrefabInstance childNestedPrefab = collection.CreatePrefabInstance();
		root.PrefabInstance_C18P = rootNestedPrefab;
		child.PrefabInstance_C18P = childNestedPrefab;

		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(collection, root, prefab);

		await Assert.That(hierarchy.PrefabInstances.Count).IsEqualTo(2);
		await Assert.That(hierarchy.PrefabInstances.Contains(rootNestedPrefab)).IsTrue();
		await Assert.That(hierarchy.PrefabInstances.Contains(childNestedPrefab)).IsTrue();
	}

	[Test]
	public async Task MainPrefabInstanceIsNotAddedAsNestedInstance()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		IPrefabInstance prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;
		root.PrefabInstance_C18P = prefab;

		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(collection, root, prefab);

		await Assert.That(hierarchy.PrefabInstances.Count).IsEqualTo(0);
	}

	[Test]
	public async Task RepeatedChildReferencesPreserveHierarchyOrderInPrefabAssets()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		IGameObject child = collection.CreateGameObject();
		ITransform rootTransform = collection.CreateTransform();
		ITransform childTransform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, rootTransform);
		child.AddComponent(ClassIDType.Transform, childTransform);
		rootTransform.GameObject_C4P = root;
		childTransform.GameObject_C4P = child;
		rootTransform.Children_C4P.Add(childTransform);
		rootTransform.Children_C4P.Add(childTransform);

		IPrefabInstance prefab = collection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;
		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(collection, root, prefab);

		await Assert.That(hierarchy.GameObjects.Count).IsEqualTo(3);
		await Assert.That(hierarchy.Components.Count).IsEqualTo(3);
		await Assert.That(hierarchy.GameObjects[0]).IsSameReferenceAs(root);
		await Assert.That(hierarchy.GameObjects[1]).IsSameReferenceAs(child);
		await Assert.That(hierarchy.GameObjects[2]).IsSameReferenceAs(child);
	}

	private sealed class CountingAssetEnumerable(IEnumerable<IUnityObjectBase> assets) : IEnumerable<IUnityObjectBase>
	{
		public int EnumerationCount { get; private set; }

		public IEnumerator<IUnityObjectBase> GetEnumerator()
		{
			EnumerationCount++;
			return assets.GetEnumerator();
		}

		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}
}
