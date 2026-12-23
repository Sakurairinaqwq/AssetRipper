using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Bundles;
using AssetRipper.Checksum;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimationClips;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_95;
using AssetRipper.SourceGenerated.Classes.ClassID_111;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests.AnimationClipTests;

public class PathChecksumCacheTests
{
	[Test]
	public async Task CyclicTransformHierarchyDoesNotPreventPathCacheConstruction()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4.SetAsset(collection, gameObject);
		transform.Children_C4P.Add(transform);

		IAnimator animator = collection.CreateAnimator();
		animator.GameObject.SetAsset(collection, gameObject);
		GameData gameData = new((GameBundle)collection.Bundle, version, new BaseManager(_ => { }), null);

		PathChecksumCache cache = new(gameData);

		await Assert.That(cache.TryGetPath(Crc32Algorithm.HashUTF8(gameObject.Name), out string? path)).IsTrue();
		await Assert.That(path).IsEqualTo(gameObject.Name);
	}

	[Test]
	public async Task RepeatedAnimatorAndAnimationRootsAreIndexedOnce()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "Root");
		ITransform child = CreateTransform(collection, "Child", root);
		CreateTransform(collection, "Grandchild", child);
		for (int i = 0; i < 128; i++)
		{
			IAnimator animator = collection.CreateAnimator();
			animator.GameObjectP = root.GameObject_C4P;
			animator.HasTransformHierarchy = true;
			IAnimation animation = collection.CreateAnimation();
			animation.GameObjectP = root.GameObject_C4P;
		}
		using BaseManager manager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, manager, null);

		PathChecksumCache cache = new(gameData);

		await Assert.That(cache.IndexedHierarchyRootCount).IsEqualTo(1);
		await Assert.That(cache.TryGetPath(Crc32Algorithm.HashUTF8("Child/Grandchild"), out string? path)).IsTrue();
		await Assert.That(path).IsEqualTo("Child/Grandchild");
	}

	[Test]
	public async Task SharedChildIsIndexedUnderEachPathAndRoot()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform firstRoot = CreateTransform(collection, "FirstRoot");
		ITransform secondRoot = CreateTransform(collection, "SecondRoot");
		ITransform firstChild = CreateTransform(collection, "First", firstRoot);
		ITransform secondChild = CreateTransform(collection, "Second", firstRoot);
		ITransform shared = CreateTransform(collection, "Shared", firstChild);
		secondChild.Children_C4P.Add(shared);
		secondRoot.Children_C4P.Add(shared);
		foreach (ITransform root in new[] { firstRoot, secondRoot })
		{
			IAnimator animator = collection.CreateAnimator();
			animator.GameObjectP = root.GameObject_C4P;
			animator.HasTransformHierarchy = true;
		}
		using BaseManager manager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, manager, null);

		PathChecksumCache cache = new(gameData);

		await Assert.That(cache.IndexedHierarchyRootCount).IsEqualTo(2);
		foreach (string expected in new[] { "First/Shared", "Second/Shared", "Shared" })
		{
			await Assert.That(cache.TryGetPath(Crc32Algorithm.HashUTF8(expected), out string? path)).IsTrue();
			await Assert.That(path).IsEqualTo(expected);
		}
	}

	[Test]
	public async Task DeepTransformHierarchyUsesAnIterativePathWalk()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "Root");
		ITransform parent = root;
		const int depth = 2048;
		for (int i = 0; i < depth; i++)
		{
			parent = CreateTransform(collection, "x", parent);
		}
		IAnimator animator = collection.CreateAnimator();
		animator.GameObjectP = root.GameObject_C4P;
		animator.HasTransformHierarchy = true;
		using BaseManager manager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, manager, null);

		PathChecksumCache cache = new(gameData);

		string expected = string.Join('/', Enumerable.Repeat("x", depth));
		await Assert.That(cache.TryGetPath(Crc32Algorithm.HashUTF8(expected), out string? path)).IsTrue();
		await Assert.That(path).IsEqualTo(expected);
	}

	private static ITransform CreateTransform(ProcessedAssetCollection collection, string name, ITransform? parent = null)
	{
		IGameObject gameObject = collection.CreateGameObject();
		gameObject.Name = name;
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		if (parent is not null)
		{
			parent.Children_C4P.Add(transform);
			transform.Father_C4P = parent;
		}
		return transform;
	}
}
