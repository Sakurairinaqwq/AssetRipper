using AssetRipper.Assets;
using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Generics;
using AssetRipper.Assets.IO;
using AssetRipper.Assets.Metadata;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.Configuration;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.Primitives;
using AssetRipper.Processing.Prefabs;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class HierarchyExportIdTests
{
	[Test]
	public async Task SceneWithRepeatedSourceIdsExportsDistinctAnchorsAndLocalPointers()
	{
		using GameBundle bundle = new();
		SceneDefinition scene = SceneDefinition.FromName("Merged");
		(IGameObject first, ITransform firstTransform) = AddSceneObjects(bundle, scene, 1, 2);
		(IGameObject second, ITransform secondTransform) = AddSceneObjects(bundle, scene, 1, 2);
		ProcessedAssetCollection generated = bundle.AddNewProcessedCollection("Generated", UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(generated, scene);
		SceneExportCollection export = new(new SceneYamlExporter(), hierarchy);
		using BaseManager assemblies = new(_ => { });
		ProjectAssetContainer container = CreateContainer(export, assemblies);
		VirtualFileSystem fileSystem = new();

		await Assert.That(export.Export(container, "/project", fileSystem)).IsTrue();
		string yaml = fileSystem.File.ReadAllText("/project/Assets/Scenes/Merged.unity");
		await Assert.That(container.GetExportID(first)).IsEqualTo(1L);
		await Assert.That(container.GetExportID(firstTransform)).IsEqualTo(2L);
		long secondId = container.GetExportID(second);
		long secondTransformId = container.GetExportID(secondTransform);
		await Assert.That(new HashSet<long> { 0, 1, 2, secondId, secondTransformId }).Count().IsEqualTo(5);
		await Assert.That(yaml).Contains($"--- !u!1 &{secondId}");
		await Assert.That(yaml).Contains($"--- !u!4 &{secondTransformId}");
		await Assert.That(yaml).Contains($"m_GameObject: {{fileID: {secondId}}}");
		await Assert.That(yaml).Contains($"component: {{fileID: {secondTransformId}}}");
	}

	[Test]
	public async Task SceneReservesSerializedIdsBeforeGeneratingNewOnes()
	{
		using GameBundle bundle = new();
		SceneDefinition scene = SceneDefinition.FromName("Generated");
		ProcessedAssetCollection generated = bundle.AddNewProcessedCollection("Generated", UnityVersion.V_2022);
		scene.AddCollection(generated);
		IGameObject extra = generated.CreateGameObject();
		long reserved = ExportIdHandler.GetPseudoRandomValue64(0);
		(_, ITransform transform) = AddSceneObjects(bundle, scene, 1, reserved);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(generated, scene);
		SceneExportCollection export = new(new SceneYamlExporter(), hierarchy);
		using BaseManager assemblies = new(_ => { });
		ProjectAssetContainer container = CreateContainer(export, assemblies);

		await Assert.That(container.GetExportID(transform)).IsEqualTo(reserved);
		await Assert.That(container.GetExportID(extra)).IsNotEqualTo(reserved);
		await Assert.That(container.GetExportID(extra)).IsNotEqualTo(0L);
	}

	[Test]
	public async Task LargeLegacyPrefabUsesUnique32BitFileIds()
	{
		using GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Prefab", new UnityVersion(5, 4));
		IGameObject root = collection.CreateGameObject();
		var prefab = collection.CreatePrefabInstance();
		PrefabHierarchyObject hierarchy = collection.CreateAsset(-1, info => new PrefabHierarchyObject(info, root, prefab));
		hierarchy.GameObjects.Add(root);
		for (int i = 0; i < 2048; i++)
		{
			hierarchy.Components.Add(collection.CreateTransform());
		}
		PrefabExportCollection export = new(new SceneYamlExporter(), hierarchy);
		using BaseManager assemblies = new(_ => { });
		ProjectAssetContainer container = CreateContainer(export, assemblies);

		long[] ids = export.ExportableAssets.Select(container.GetExportID).ToArray();
		await Assert.That(ids.All(id => id is >= int.MinValue and <= int.MaxValue and not 0)).IsTrue();
		await Assert.That(ids.Distinct().Count()).IsEqualTo(ids.Length);
	}

	private static ProjectAssetContainer CreateContainer(IExportCollection export, BaseManager assemblies)
	{
		ProjectExporter exporter = new(new FullConfiguration(), assemblies);
		CoreConfiguration configuration = new();
		configuration.SetProjectSettings(export.File.Version);
		return new ProjectAssetContainer(exporter, configuration, [], [export]) { CurrentCollection = export };
	}

	private static (IGameObject, ITransform) AddSceneObjects(GameBundle bundle, SceneDefinition scene, long gameObjectId, long transformId)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.SupportsStrippedObject,
			Version = UnityVersion.V_2022,
		};
		builder.Objects.Add(new ObjectInfo { FileID = gameObjectId, TypeID = (int)ClassIDType.GameObject, SerializedTypeIndex = -1 });
		builder.Objects.Add(new ObjectInfo { FileID = transformId, TypeID = (int)ClassIDType.Transform, SerializedTypeIndex = -1 });
		SerializedAssetCollection collection = bundle.AddCollectionFromSerializedFile(builder.Build(), new GeneratedAssetFactory());
		scene.AddCollection(collection);
		IGameObject root = collection.TryGetAsset<IGameObject>(gameObjectId)!;
		ITransform transform = collection.TryGetAsset<ITransform>(transformId)!;
		root.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = root;
		return (root, transform);
	}

	private sealed class GeneratedAssetFactory : AssetFactoryBase
	{
		public override IUnityObjectBase ReadAsset(AssetInfo assetInfo, ReadOnlyArraySegment<byte> assetData, SerializedType? assetType, SerializedFile file)
			=> AssetFactory.Create(assetInfo, file.Version);
	}
}
