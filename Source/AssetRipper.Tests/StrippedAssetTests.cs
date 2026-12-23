using AssetRipper.Assets;
using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Generics;
using AssetRipper.Assets.IO;
using AssetRipper.Assets.Metadata;
using AssetRipper.Export.UnityProjects;
using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.Primitives;
using AssetRipper.Processing.Prefabs;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_1001;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.Yaml;

namespace AssetRipper.Tests;

public class StrippedAssetTests
{
	[Test]
	public async Task IsStrippedReturnsTrueForStrippedAsset()
	{
		ProcessedAssetCollection collection = CreateCollection(new UnityVersion(2020, 1));
		IGameObject root = collection.CreateGameObject();
		IPrefabInstance prefab = collection.CreatePrefabInstance();
		PrefabHierarchyObject hierarchy = collection.CreateAsset(-1, (assetInfo) => new PrefabHierarchyObject(assetInfo, root, prefab));
		hierarchy.GameObjects.Add(root);
		hierarchy.SetMainAsset();

		hierarchy.StrippedAssets.Add(root);

		await Assert.That(root.IsStripped()).IsTrue();
	}

	[Test]
	public async Task StrippedGameObjectYamlContent()
	{
		ProcessedAssetCollection collection = CreateCollection(new UnityVersion(2020, 1));
		SceneDefinition scene = SceneDefinition.FromName("TestScene");
		scene.AddCollection(collection);
		IGameObject gameObject = collection.CreateGameObject();
		SceneHierarchyObject hierarchy = collection.CreateAsset(-1, (assetInfo) => new SceneHierarchyObject(assetInfo, scene));
		hierarchy.GameObjects.Add(gameObject);
		hierarchy.SetMainAsset();

		hierarchy.StrippedAssets.Add(gameObject);

		string yaml = GetYamlForAsset(gameObject);
		const string expected = """
			%YAML 1.1
			%TAG !u! tag:unity3d.com,2011:
			--- !u!1 &1 stripped
			GameObject:
			  m_CorrespondingSourceObject: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 18}
			  m_PrefabInstance: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 1001}
			  m_PrefabAsset: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 1001480554}

			""";

		await Assert.That(yaml.ReplaceLineEndings()).IsEqualTo(expected.ReplaceLineEndings());
	}

	[Test]
	public async Task StrippedMonoBehaviourYamlContent()
	{
		ProcessedAssetCollection collection = CreateCollection(new UnityVersion(2020, 1));
		SceneDefinition scene = SceneDefinition.FromName("TestScene");
		scene.AddCollection(collection);
		IMonoBehaviour monoBehaviour = collection.CreateMonoBehaviour();
		SceneHierarchyObject hierarchy = collection.CreateAsset(-1, (assetInfo) => new SceneHierarchyObject(assetInfo, scene));
		hierarchy.Components.Add(monoBehaviour);
		hierarchy.SetMainAsset();

		hierarchy.StrippedAssets.Add(monoBehaviour);

		string yaml = GetYamlForAsset(monoBehaviour);
		const string expected = """
			%YAML 1.1
			%TAG !u! tag:unity3d.com,2011:
			--- !u!114 &1 stripped
			MonoBehaviour:
			  m_CorrespondingSourceObject: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 18}
			  m_PrefabInstance: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 1001}
			  m_PrefabAsset: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 1001480554}
			  m_GameObject: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 1}
			  m_Enabled: 0
			  m_EditorHideFlags: 0
			  m_Script: {m_FileID: 0, m_PathID: 0, m_TargetClassID: 115}
			  m_Name: ''
			  m_EditorClassIdentifier: ''

			""";

		// Note: The source yaml from Unity had a trailing space after the colon for m_Name and m_EditorClassIdentifier.
		// AssetRipper does not currently add a trailing space, which might be a bug in its serialization.
		// However, that's unrelated to stripping, and there doesn't seem to be any issues arising from the difference.

		await Assert.That(yaml.ReplaceLineEndings()).IsEqualTo(expected.ReplaceLineEndings());
	}

	[Test]
	public async Task ImportedStrippedFlagFlowsThroughSceneHierarchyIntoYaml()
	{
		GameBundle bundle = new();
		SerializedAssetCollection sourceCollection = CreateImportedStrippedCollection(bundle);
		IGameObject root = sourceCollection.TryGetAsset<IGameObject>(1)!;
		ITransform transform = sourceCollection.TryGetAsset<ITransform>(2)!;
		root.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = root;

		SceneDefinition scene = SceneDefinition.FromName("ImportedStrippedScene");
		scene.AddCollection(sourceCollection);
		ProcessedAssetCollection hierarchyCollection = bundle.AddNewProcessedCollection("Generated Scene", UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(hierarchyCollection, scene);

		await Assert.That(root.IsStripped()).IsTrue();
		await Assert.That(transform.IsStripped()).IsTrue();
		await Assert.That(GetYamlForAsset(root)).Contains("--- !u!1 &1 stripped");
		await Assert.That(GetYamlForAsset(transform)).Contains("--- !u!4 &1 stripped");
	}

	[Test]
	public async Task ImportedStrippedFlagFlowsThroughPrefabHierarchyIntoYaml()
	{
		GameBundle bundle = new();
		SerializedAssetCollection sourceCollection = CreateImportedStrippedCollection(bundle);
		IGameObject root = sourceCollection.TryGetAsset<IGameObject>(1)!;
		ITransform transform = sourceCollection.TryGetAsset<ITransform>(2)!;
		root.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = root;

		ProcessedAssetCollection hierarchyCollection = bundle.AddNewProcessedCollection("Generated Prefab", UnityVersion.V_2022);
		IPrefabInstance prefab = hierarchyCollection.CreatePrefabInstance();
		prefab.RootGameObjectP = root;
		PrefabHierarchyObject hierarchy = PrefabHierarchyObject.Create(hierarchyCollection, root, prefab);

		await Assert.That(root.IsStripped()).IsTrue();
		await Assert.That(transform.IsStripped()).IsTrue();
		await Assert.That(GetYamlForAsset(root)).Contains("--- !u!1 &1 stripped");
		await Assert.That(GetYamlForAsset(transform)).Contains("--- !u!4 &1 stripped");
	}

	private static SerializedAssetCollection CreateImportedStrippedCollection(GameBundle bundle)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.SupportsStrippedObject,
			Version = UnityVersion.V_2022,
			EndianType = EndianType.LittleEndian,
		};
		builder.Objects.Add(new ObjectInfo { FileID = 1, TypeID = (int)ClassIDType.GameObject, SerializedTypeIndex = -1, Stripped = true });
		builder.Objects.Add(new ObjectInfo { FileID = 2, TypeID = (int)ClassIDType.Transform, SerializedTypeIndex = -1, Stripped = true });
		return bundle.AddCollectionFromSerializedFile(builder.Build(), new GeneratedAssetFactory());
	}

	private sealed class GeneratedAssetFactory : AssetFactoryBase
	{
		public override IUnityObjectBase? ReadAsset(AssetInfo assetInfo, ReadOnlyArraySegment<byte> assetData, SerializedType? assetType, SerializedFile file)
		{
			return AssetFactory.Create(assetInfo, file.Version);
		}
	}

	private static string GetYamlForAsset(IUnityObjectBase asset)
	{
		using StringWriter writer = new();
		YamlWriter yamlWriter = new();
		yamlWriter.WriteHead(writer);
		YamlWalker walker = new();
		yamlWriter.WriteDocument(walker.ExportYamlDocument(asset, 1));
		yamlWriter.WriteTail(writer);
		return writer.ToString();
	}

	private static ProcessedAssetCollection CreateCollection(UnityVersion version) => new GameBundle().AddNewProcessedCollection("Collection", version);
}
