using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.Configuration;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.Processing.Prefabs;
using AssetRipper.Processing.Scenes;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class SceneExportPathTests
{
	[Test]
	public async Task ScenePathTraversalIsRejectedBeforeWritingOutsideProject()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("../../outside"));
		SceneExportCollection exportCollection = new(new SceneYamlExporter(), hierarchy);
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists("/outside.unity")).IsFalse();
		await Assert.That(fileSystem.File.Exists("/outside.unity.meta")).IsFalse();
		await Assert.That(fileSystem.Directory.Exists("/project")).IsFalse();
	}

	[Test]
	public async Task ScenePathCannotTraverseOutsideAssetsWithinProject()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.SceneExportPathTests.").FullName;
		try
		{
			ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
			SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/../Outside"));
			SceneExportCollection exportCollection = new(new SceneYamlExporter(), hierarchy);
			string projectDirectory = Path.Join(workspace, "project");
			string escapedPath = Path.Join(projectDirectory, "Outside.unity");

			bool result = exportCollection.Export(new TestExportContainer(collection), projectDirectory, LocalFileSystem.Instance);

			await Assert.That(result).IsFalse();
			await Assert.That(File.Exists(escapedPath)).IsFalse();
			await Assert.That(File.Exists($"{escapedPath}.meta")).IsFalse();
			await Assert.That(Directory.Exists(Path.Join(projectDirectory, "Assets"))).IsFalse();
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task ValidScenePathStillExportsSceneAndMeta()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/Scenes/Valid"));
		SceneExportCollection exportCollection = new(new SceneYamlExporter(), hierarchy);
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Assets/Scenes/Valid.unity")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Assets/Scenes/Valid.unity.meta")).IsTrue();
	}

	[Test]
	public async Task ValidLibraryPackageScenePathStillExportsSceneAndMeta()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Library/PackageCache/com.example.scenes/Scenes/Valid"));
		SceneExportCollection exportCollection = new(new SceneYamlExporter(), hierarchy);
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Library/PackageCache/com.example.scenes/Scenes/Valid.unity")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Library/PackageCache/com.example.scenes/Scenes/Valid.unity.meta")).IsTrue();
	}

	[Test]
	public async Task ValidEmbeddedPackageScenePathStillExportsSceneAndMeta()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Packages/com.example.scenes/Scenes/Valid"));
		SceneExportCollection exportCollection = new(new SceneYamlExporter(), hierarchy);
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Packages/com.example.scenes/Scenes/Valid.unity")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Packages/com.example.scenes/Scenes/Valid.unity.meta")).IsTrue();
	}

	[Test]
	[Arguments("Packages/com.example.scenes/Scenes/Main.unity", "Packages/com.example.scenes/Scenes/Main.unity")]
	[Arguments(@"C:\Workspace\Game\assets\Scenes\Main.unity", "Assets/Scenes/Main.unity")]
	[Arguments("/Volumes/MyAssets/Game/Assets/Scenes/Main.unity", "Assets/Scenes/Main.unity")]
	[Arguments(@"C:\Workspace\Game\Packages\com.example.scenes\Assets\Main.unity", "Packages/com.example.scenes/Assets/Main.unity")]
	[Arguments(@"Assets\Scenes\Main.unity", "Assets/Scenes/Main.unity")]
	[Arguments("assets/Scenes/Main.unity", "Assets/Scenes/Main.unity")]
	[Arguments("Main", "Assets/Scenes/Main.unity")]
	[Arguments("Scenes/Sub/Main.unity", "Assets/Scenes/Scenes/Sub/Main.unity")]
	[Arguments("Assets/Scenes/Scene.v2", "Assets/Scenes/Scene.v2.unity")]
	public async Task RecoveredScenePathAndGuidFlowIntoEditorBuildSettingsExport(string buildSettingsPath, string projectPath)
	{
		ProcessedAssetCollection sourceCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		sourceCollection.Name = "level0";
		var buildSettings = sourceCollection.CreateBuildSettings();
		buildSettings.Scenes.Add(buildSettingsPath);
		bool pathRecovered = SceneHelpers.TryGetScenePath(sourceCollection, buildSettings, out string? scenePath);
		await Assert.That(pathRecovered).IsTrue();

		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(sourceCollection, SceneDefinition.FromPath(scenePath!));
		SceneExportCollection sceneExport = new(new SceneYamlExporter(), hierarchy);
		ProcessedAssetCollection generatedCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		var editorBuildSettings = generatedCollection.CreateEditorBuildSettings();
		var editorScene = editorBuildSettings.Scenes.AddNew();
		editorScene.Enabled = true;
		editorScene.Path = buildSettingsPath;
		EditorBuildSettingsExportCollection settingsExport = new(new DefaultYamlExporter(), editorBuildSettings);
		using BaseManager assemblyManager = new(_ => { });
		ProjectExporter exporter = new(new FullConfiguration(), assemblyManager);
		CoreConfiguration configuration = new();
		configuration.SetProjectSettings(UnityVersion.V_2022);
		ProjectAssetContainer container = new(exporter, configuration, [buildSettings], [sceneExport, settingsExport]);
		VirtualFileSystem fileSystem = new();
		container.CurrentCollection = sceneExport;
		bool sceneResult = sceneExport.Export(container, "/project", fileSystem);
		await Assert.That(sceneResult).IsTrue();
		container.CurrentCollection = settingsExport;

		bool result = settingsExport.Export(container, "/project", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(editorScene.Path.String).IsEqualTo(projectPath);
		await Assert.That(editorScene.Guid).IsEqualTo(sceneExport.GUID);
		string settingsYaml = fileSystem.File.ReadAllText("/project/ProjectSettings/EditorBuildSettings.asset");
		string sceneMeta = fileSystem.File.ReadAllText($"/project/{projectPath}.meta");
		await Assert.That(settingsYaml).Contains(projectPath);
		await Assert.That(settingsYaml.Contains(sceneExport.GUID.ToString(), StringComparison.OrdinalIgnoreCase)).IsTrue();
		await Assert.That(sceneMeta.Contains(sceneExport.GUID.ToString(), StringComparison.OrdinalIgnoreCase)).IsTrue();
	}

	[Test]
	public async Task UnavailableSceneRetainsExistingBuildSettingsEntry()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		var settings = collection.CreateEditorBuildSettings();
		var scene = settings.Scenes.AddNew();
		UnityGuid originalGuid = UnityGuid.NewGuid();
		scene.Path = "Assets/Scenes/NotInBundle.unity";
		scene.Guid!.CopyValues(originalGuid);
		scene.Enabled = false;
		EditorBuildSettingsExportCollection export = new(new DefaultYamlExporter(), settings);
		VirtualFileSystem fileSystem = new();

		using BaseManager assemblyManager = new(_ => { });
		ProjectExporter exporter = new(new FullConfiguration(), assemblyManager);
		CoreConfiguration configuration = new();
		configuration.SetProjectSettings(collection.Version);
		ProjectAssetContainer container = new(exporter, configuration, [], [export]) { CurrentCollection = export };
		bool result = export.Export(container, "/project", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(scene.Enabled).IsFalse();
		await Assert.That(scene.Path.String).IsEqualTo("Assets/Scenes/NotInBundle.unity");
		await Assert.That(scene.Guid).IsEqualTo(originalGuid);
		await Assert.That(fileSystem.File.ReadAllText("/project/ProjectSettings/EditorBuildSettings.asset")).Contains(originalGuid.ToString());
	}

	[Test]
	public async Task CaseInsensitiveScenePathCollisionDoesNotOverwriteExistingScene()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ScenePathCollisionTests.").FullName;
		try
		{
			string projectDirectory = Path.Join(workspace, "project");
			string sceneDirectory = Path.Join(projectDirectory, "Assets", "Scenes");
			Directory.CreateDirectory(sceneDirectory);
			string upperCaseProbePath = Path.Join(sceneDirectory, "CaseProbe.unity");
			File.WriteAllText(upperCaseProbePath, "probe");
			bool fileSystemIsCaseInsensitive = File.Exists(Path.Join(sceneDirectory, "caseprobe.unity"));

			ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
			SceneHierarchyObject firstHierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/Scenes/Foo"));
			SceneHierarchyObject secondHierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/Scenes/foo"));
			SceneExportCollection firstExport = new(new SceneWritingExporter("first scene"), firstHierarchy);
			SceneExportCollection secondExport = new(new SceneWritingExporter("second scene"), secondHierarchy);

			await Assert.That(firstExport.Export(new TestExportContainer(collection), projectDirectory, LocalFileSystem.Instance)).IsTrue();
			bool secondResult = secondExport.Export(new TestExportContainer(collection), projectDirectory, LocalFileSystem.Instance);

			string firstScenePath = Path.Join(sceneDirectory, "Foo.unity");
			if (fileSystemIsCaseInsensitive)
			{
				await Assert.That(secondResult).IsFalse();
				await Assert.That(File.ReadAllText(firstScenePath)).IsEqualTo("first scene");
			}
			else
			{
				await Assert.That(secondResult).IsTrue();
				await Assert.That(File.ReadAllText(firstScenePath)).IsEqualTo("first scene");
				await Assert.That(File.ReadAllText(Path.Join(sceneDirectory, "foo.unity"))).IsEqualTo("second scene");
			}
		}
		finally
		{
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task FailedSceneExportDoesNotWriteMetaOrReportSuccess()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/Scenes/Failed"));
		SceneExportCollection exportCollection = new(new ResultExporter(false), hierarchy);
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists("/project/Assets/Scenes/Failed.unity")).IsFalse();
		await Assert.That(fileSystem.File.Exists("/project/Assets/Scenes/Failed.unity.meta")).IsFalse();
	}

	[Test]
	public async Task FailedPartialSceneExportRestoresPreviousSceneAndMeta()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/Scenes/Existing"));
		SceneExportCollection exportCollection = new(new PartialWritingExporter(), hierarchy);
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets/Scenes");
		fileSystem.File.WriteAllText("/project/Assets/Scenes/Existing.unity", "previous scene");
		fileSystem.File.WriteAllText("/project/Assets/Scenes/Existing.unity.meta", "previous meta");

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.ReadAllText("/project/Assets/Scenes/Existing.unity")).IsEqualTo("previous scene");
		await Assert.That(fileSystem.File.ReadAllText("/project/Assets/Scenes/Existing.unity.meta")).IsEqualTo("previous meta");
	}

	[Test]
	public async Task SceneExportSkipsWhenOutputPathIsDirectory()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		SceneHierarchyObject hierarchy = SceneHierarchyObject.Create(collection, SceneDefinition.FromPath("Assets/Scenes/Blocked"));
		SceneExportCollection exportCollection = new(new SceneWritingExporter("scene"), hierarchy);
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets/Scenes/Blocked.unity");

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.Directory.Exists("/project/Assets/Scenes/Blocked.unity")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/project/Assets/Scenes/Blocked.unity.meta")).IsFalse();
	}

	private sealed class ResultExporter(bool result) : BinaryAssetExporter
	{
		public override bool Export(IExportContainer container, IEnumerable<IUnityObjectBase> assets, string path, FileSystem fileSystem) => result;
	}

	private sealed class SceneWritingExporter(string content) : BinaryAssetExporter
	{
		public override bool Export(IExportContainer container, IEnumerable<IUnityObjectBase> assets, string path, FileSystem fileSystem)
		{
			fileSystem.File.WriteAllText(path, content);
			return true;
		}
	}

	private sealed class PartialWritingExporter : BinaryAssetExporter
	{
		public override bool Export(IExportContainer container, IEnumerable<IUnityObjectBase> assets, string path, FileSystem fileSystem)
		{
			fileSystem.File.WriteAllText(path, "partial scene");
			return false;
		}
	}

	private sealed class TestExportContainer(AssetCollection file) : IExportContainer
	{
		public long GetExportID(IUnityObjectBase asset) => throw new NotSupportedException();
		public AssetType ToExportType(Type type) => AssetType.Serialized;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => MetaPtr.NullPtr;
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
		public AssetCollection File { get; } = file;
		public UnityVersion ExportVersion => File.Version;
	}
}
