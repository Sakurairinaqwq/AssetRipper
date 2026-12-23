using AssetRipper.Assets.Bundles;
using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_1001;
using AssetRipper.SourceGenerated.Classes.ClassID_142;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Extensions;
using System.Diagnostics;

namespace AssetRipper.Processing.Prefabs;

public sealed class PrefabProcessor : IAssetProcessor
{
	public void Process(GameData gameData)
	{
		ProcessedBundle processedBundle = gameData.GameBundle.AddNewProcessedBundle("Generated Hierarchy Assets");
		ProcessedAssetCollection prefabHierarchyCollection = processedBundle.AddNewProcessedCollection("Prefab Hierarchies", gameData.ProjectVersion);
		ProcessedAssetCollection prefabInstanceCollection = processedBundle.AddNewProcessedCollection("Generated Prefabs", gameData.ProjectVersion);
		Dictionary<SceneDefinition, ProcessedAssetCollection> sceneCollectionDictionary = new();
		(List<IGameObject> gameObjects, List<IPrefabInstance> prefabs, Dictionary<Bundle, IAssetBundle> assetBundles) = CollectHierarchyAssets(gameData.GameBundle.FetchAssets());

		AddMissingTransforms(gameData, processedBundle, sceneCollectionDictionary, gameObjects);

		HashSet<IGameObject> gameObjectsAlreadyProcessed = new();

		//Create scene hierarchies
		foreach (SceneDefinition scene in gameData.GameBundle.Scenes.ToList())
		{
			ProcessedAssetCollection sceneCollection = GetOrCreateSceneCollection(gameData, processedBundle, sceneCollectionDictionary, scene);
			SceneHierarchyObject sceneHierarchy = SceneHierarchyObject.Create(sceneCollection, scene);
			gameObjectsAlreadyProcessed.AddRange(sceneHierarchy.GameObjects);

			Bundle? bundle = scene.Collections.Select(c => c.Bundle).FirstOrDefault(b => b is SerializedBundle);
			if (bundle is not null)
			{
				if (assetBundles.TryGetValue(bundle, out IAssetBundle? assetBundleAsset) && assetBundleAsset is not null)
				{
					Debug.Assert(!assetBundleAsset.Has_IsStreamedSceneAssetBundle() || assetBundleAsset.IsStreamedSceneAssetBundle);
					sceneHierarchy.AssetBundleName = assetBundleAsset.GetAssetBundleName();
				}
				else
				{
					sceneHierarchy.AssetBundleName = bundle.Name;
				}
			}
		}

		Dictionary<IGameObject, IGameObject> rootLookup = CreateRootLookup(gameObjects, out _);
		Dictionary<IGameObject, List<IGameObject>> hierarchyCandidatesByRoot = new();
		foreach (IGameObject gameObject in gameObjects)
		{
			IGameObject root = rootLookup[gameObject];
			if (!hierarchyCandidatesByRoot.TryGetValue(root, out List<IGameObject>? candidates))
			{
				candidates = [];
				hierarchyCandidatesByRoot.Add(root, candidates);
			}
			candidates.Add(gameObject);
		}

		//Create hierarchies for prefabs with an existing PrefabInstance
		foreach (IPrefabInstance prefab in prefabs)
		{
			if (prefab.RootGameObjectP is { } root && !gameObjectsAlreadyProcessed.Contains(root))
			{
				prefab.SetPrefabInternal();

				PrefabHierarchyObject prefabHierarchy = PrefabHierarchyObject.Create(prefabHierarchyCollection, root, prefab, hierarchyCandidatesByRoot.GetValueOrDefault(root));
				gameObjectsAlreadyProcessed.AddRange(prefabHierarchy.GameObjects);
			}
		}

		//Create hierarchies for prefabs without an existing PrefabInstance
		foreach (IGameObject asset in gameObjects)
		{
			if (gameObjectsAlreadyProcessed.Contains(asset))
			{
				continue;
			}

			IGameObject root = rootLookup[asset];
			if (gameObjectsAlreadyProcessed.Add(root))
			{
				IPrefabInstance prefab = root.CreatePrefabForRoot(prefabInstanceCollection);

				PrefabHierarchyObject prefabHierarchy = PrefabHierarchyObject.Create(prefabHierarchyCollection, root, prefab, hierarchyCandidatesByRoot.GetValueOrDefault(root));
				gameObjectsAlreadyProcessed.AddRange(prefabHierarchy.GameObjects);
			}
		}
	}

	/// <summary>
	/// Resolves roots for a set of GameObjects while memoizing transform chains shared
	/// by descendants. The optional visit count is useful for validating the linear
	/// traversal bound on generated hierarchies.
	/// </summary>
	internal static Dictionary<IGameObject, IGameObject> CreateRootLookup(IEnumerable<IGameObject> gameObjects, out int parentLinkVisits)
	{
		ArgumentNullException.ThrowIfNull(gameObjects);
		Dictionary<IGameObject, IGameObject> rootByGameObject = new();
		Dictionary<ITransform, IGameObject> rootByTransform = new();
		Dictionary<ITransform, (long Generation, int Index)> pathIndices = new();
		List<ITransform> path = [];
		long generation = 0;
		parentLinkVisits = 0;

		foreach (IGameObject gameObject in gameObjects)
		{
			if (rootByGameObject.ContainsKey(gameObject))
			{
				continue;
			}

			if (!gameObject.TryGetComponent(out ITransform? transform))
			{
				rootByGameObject.Add(gameObject, gameObject);
				continue;
			}

			path.Clear();
			long currentGeneration = ++generation;
			IGameObject? resolvedRoot;
			while (true)
			{
				if (rootByTransform.TryGetValue(transform, out resolvedRoot))
				{
					break;
				}

				if (pathIndices.TryGetValue(transform, out (long Generation, int Index) state) && state.Generation == currentGeneration)
				{
					resolvedRoot = FindStableCycleRoot(path, state.Index, gameObject);
					break;
				}

				pathIndices[transform] = (currentGeneration, path.Count);
				path.Add(transform);
				parentLinkVisits++;
				ITransform? parent = transform.Father_C4P;
				if (parent is null)
				{
					resolvedRoot = transform.GameObject_C4P ?? gameObject;
					break;
				}

				transform = parent;
			}

			foreach (ITransform pathTransform in path)
			{
				rootByTransform.TryAdd(pathTransform, resolvedRoot!);
			}
			rootByGameObject.Add(gameObject, resolvedRoot!);
		}

		return rootByGameObject;
	}

	private static IGameObject FindStableCycleRoot(List<ITransform> path, int cycleStart, IGameObject fallback)
	{
		return path.Skip(cycleStart)
			.Select(transform => transform.GameObject_C4P)
			.WhereNotNull()
			.OrderBy(candidate => candidate.Collection.FilePath, StringComparer.Ordinal)
			.ThenBy(candidate => candidate.Collection.Name, StringComparer.Ordinal)
			.ThenBy(candidate => candidate.PathID)
			.FirstOrDefault() ?? fallback;
	}

	internal static (List<IGameObject> GameObjects, List<IPrefabInstance> Prefabs, Dictionary<Bundle, IAssetBundle> AssetBundles) CollectHierarchyAssets(IEnumerable<IUnityObjectBase> assets)
	{
		List<IGameObject> gameObjects = new();
		List<IPrefabInstance> prefabs = new();
		Dictionary<Bundle, IAssetBundle> assetBundles = new();
		foreach (IUnityObjectBase asset in assets)
		{
			if (asset is IGameObject gameObject)
			{
				gameObjects.Add(gameObject);
			}
			if (asset is IPrefabInstance prefab)
			{
				prefabs.Add(prefab);
			}
			if (asset is IAssetBundle assetBundle)
			{
				for (Bundle? bundle = asset.Collection.Bundle; bundle is not null; bundle = bundle.Parent)
				{
					if (bundle is SerializedBundle)
					{
						assetBundles.TryAdd(bundle, assetBundle);
					}
				}
			}
		}
		return (gameObjects, prefabs, assetBundles);
	}

	private static void AddMissingTransforms(GameData gameData, ProcessedBundle processedBundle, Dictionary<SceneDefinition, ProcessedAssetCollection> sceneCollectionDictionary, IEnumerable<IGameObject> gameObjects)
	{
		ProcessedAssetCollection missingPrefabTransformCollection = processedBundle.AddNewProcessedCollection("Missing Prefab Transforms", gameData.ProjectVersion);
		foreach (IGameObject gameObject in gameObjects)
		{
			if (!HasNoTransform(gameObject))
			{
				continue;
			}

			Logger.Warning(LogCategory.Processing, $"GameObject {gameObject.Name} has no Transform. Adding one.");

			ProcessedAssetCollection collection;
			if (gameObject.Collection.IsScene)
			{
				SceneDefinition scene = gameObject.Collection.Scene;
				collection = GetOrCreateSceneCollection(gameData, processedBundle, sceneCollectionDictionary, scene);
			}
			else
			{
				collection = missingPrefabTransformCollection;
			}

			ITransform transform = collection.CreateTransform();

			transform.InitializeDefault();

			transform.GameObject_C4P = gameObject;
			gameObject.AddComponent(ClassIDType.Transform, transform);
		}
	}

	private static ProcessedAssetCollection GetOrCreateSceneCollection(GameData gameData, ProcessedBundle processedBundle, Dictionary<SceneDefinition, ProcessedAssetCollection> sceneCollectionDictionary, SceneDefinition scene)
	{
		ProcessedAssetCollection collection;
		if (sceneCollectionDictionary.TryGetValue(scene, out ProcessedAssetCollection? sceneCollection))
		{
			collection = sceneCollection;
		}
		else
		{
			collection = processedBundle.AddNewProcessedCollection(scene.Name + " (Generated Assets)", gameData.ProjectVersion);
			scene.AddCollection(collection);
			sceneCollectionDictionary.Add(scene, collection);
		}

		return collection;
	}

	private static bool HasNoTransform(IGameObject gameObject)
	{
		return !gameObject.TryGetComponent<ITransform>(out _);
	}
}
