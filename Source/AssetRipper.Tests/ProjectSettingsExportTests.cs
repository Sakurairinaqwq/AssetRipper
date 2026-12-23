using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Metadata;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.Import.Structure.Assembly.TypeTrees;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal class ProjectSettingsExportTests
{
	[Test]
	[Arguments("Assets/Scenes/Main", @"C:\Game\Assets\Scenes\Main", true)]
	[Arguments("Assets/Scenes/Main", "Assets\\Scenes\\Main", true)]
	[Arguments("Assets/Scenes/Main", @"C:\Game\Assets\Scenes\MainBackup", false)]
	public async Task ScenePathLookupMatchesAbsoluteProjectPaths(string scenePath, string buildSettingsPath, bool expected)
	{
		UnityGuid guid = UnityGuid.NewGuid();
		ScenePathGuidLookup lookup = new([(scenePath, guid)]);
		await Assert.That(lookup.Find(buildSettingsPath)).IsEqualTo(expected ? guid : default);
	}

	[Test]
	public async Task ScenePathGuidLookupUsesSuffixIndexAndPreservesFirstDuplicate()
	{
		UnityGuid firstGuid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		UnityGuid duplicateGuid = UnityGuid.Parse("ffeeddccbbaa99887766554433221100");
		ScenePathGuidLookup lookup = new([
			("Assets/Scenes/Main.unity", firstGuid),
			("Assets/Scenes/Main.unity", duplicateGuid),
			("Assets/Scenes/MainBackup.unity", duplicateGuid),
		]);

		await Assert.That(lookup.Find(@"C:\Game\Assets\Scenes\Main.unity")).IsEqualTo(firstGuid);
		await Assert.That(lookup.Find("Packages/com.example/Assets/Scenes/Main.unity")).IsEqualTo(firstGuid);
		await Assert.That(lookup.Find("Assets/Scenes/Main.unity.bak")).IsEqualTo(default(UnityGuid));
	}

	[Test]
	public async Task ExactScenePathTakesPrecedenceOverEarlierSuffix()
	{
		UnityGuid assets = UnityGuid.NewGuid();
		UnityGuid package = UnityGuid.NewGuid();
		ScenePathGuidLookup lookup = new([
			("Assets/Scenes/Main", assets),
			("Packages/com.example/Assets/Scenes/Main", package),
		]);

		await Assert.That(lookup.Find("Packages/com.example/Assets/Scenes/Main")).IsEqualTo(package);
		await Assert.That(lookup.Find(@"D:\Project\Packages\com.example\Assets\Scenes\Main")).IsEqualTo(package);
		await Assert.That(lookup.Find("MyAssets/Scenes/Main")).IsEqualTo(default(UnityGuid));
	}

	[Test]
	public async Task ScenePathIndexDoesNotAllocatePerCharacter()
	{
		(string Path, UnityGuid Guid)[] scenes = Enumerable.Range(0, 2048)
			.Select(i => ($"Assets/Scenes/Chapter{i:D4}/Level{i:D4}", UnityGuid.NewGuid()))
			.ToArray();
		long before = GC.GetAllocatedBytesForCurrentThread();
		ScenePathGuidLookup lookup = new(scenes);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		await Assert.That(allocated).IsLessThan(1024L * 1024);
		foreach ((string path, UnityGuid guid) in scenes)
		{
			await Assert.That(lookup.Find(path)).IsEqualTo(guid);
		}
	}

	[Test]
	public async Task YamlExportPreservesExistingFilesWhenSerializationFails()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		TypeTreeNodeStruct root = new("PlayerSettings", "Base", 0, default, []);
		TypeTreeObject asset = TypeTreeObject.Create(new AssetInfo(collection, 1, 129), root, ITypeResolver.Null);
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project");
		const string singlePath = "/project/single.asset";
		const string multiplePath = "/project/multiple.asset";
		fileSystem.File.WriteAllBytes(singlePath, [11, 12, 13]);
		fileSystem.File.WriteAllBytes(multiplePath, [21, 22, 23]);
		DefaultYamlExporter exporter = new();
		TestExportContainer container = new(collection, throwOnGetExportID: true);

		await Assert.That(() => exporter.Export(container, asset, singlePath, fileSystem)).Throws<InvalidOperationException>();
		await Assert.That(() => exporter.Export(container, new[] { asset }, multiplePath, fileSystem)).Throws<InvalidOperationException>();

		await Assert.That(fileSystem.File.ReadAllBytes(singlePath).SequenceEqual(new byte[] { 11, 12, 13 })).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes(multiplePath).SequenceEqual(new byte[] { 21, 22, 23 })).IsTrue();
		await Assert.That(fileSystem.Directory.GetFiles("/project", "*.tmp", System.IO.SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	[Arguments(false)]
	[Arguments(true)]
	public async Task ManagerExportReturnsTheProjectSettingsWriterResult(bool expectedResult)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		TypeTreeNodeStruct root = new("PlayerSettings", "Base", 0, default, []);
		TypeTreeObject settings = TypeTreeObject.Create(new AssetInfo(collection, 1, 129), root, ITypeResolver.Null);
		ResultExporter exporter = new(expectedResult);
		ManagerExportCollection exportCollection = new(exporter, settings);
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsEqualTo(expectedResult);
		await Assert.That(exporter.LastPath).IsEqualTo("/project/ProjectSettings/ProjectSettings.asset");
	}

	private sealed class ResultExporter(bool result) : BinaryAssetExporter
	{
		public string? LastPath { get; private set; }

		public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
		{
			LastPath = path;
			return result;
		}
	}

	private sealed class TestExportContainer(AssetCollection file, bool throwOnGetExportID = false) : IExportContainer
	{
		public AssetCollection File { get; } = file;
		public UnityVersion ExportVersion => File.Version;
		public long GetExportID(IUnityObjectBase asset) => throwOnGetExportID ? throw new InvalidOperationException("Injected YAML serialization failure.") : 1;
		public AssetType ToExportType(Type type) => AssetType.Serialized;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
	}
}
