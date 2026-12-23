using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class ManagerExportCollectionTests
{
	[Test]
	public async Task ExportReturnsFalseWhenManagerAssetExportFails()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ManagerExportCollection exportCollection = new(new FailingExporter(), collection.CreateMonoBehaviour());
		VirtualFileSystem fileSystem = new();

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists("/project/ProjectSettings/MonoBehaviour.asset")).IsFalse();
	}

	[Test]
	public async Task FailedManagerExportRestoresExistingOutputAfterPartialWrite()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ManagerExportCollection exportCollection = new(new PartialFailingExporter(), collection.CreateMonoBehaviour());
		VirtualFileSystem fileSystem = new();
		const string outputPath = "/project/ProjectSettings/MonoBehaviour.asset";
		fileSystem.Directory.Create("/project/ProjectSettings");
		fileSystem.File.WriteAllBytes(outputPath, [91, 92, 93]);

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 91, 92, 93 })).IsTrue();
	}

	[Test]
	[Arguments("/project/ProjectSettings")]
	[Arguments("/project/ProjectSettings/MonoBehaviour.asset")]
	public async Task ManagerExportRejectsReparsePointBeforeCreatingDirectories(string reparsePath)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		FailingExporter exporter = new();
		ManagerExportCollection exportCollection = new(exporter, collection.CreateMonoBehaviour());
		ReparsePointTestFileSystem fileSystem = new((_, target) => target == reparsePath || target.StartsWith(reparsePath + "/", StringComparison.Ordinal));

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(exporter.CallCount).IsEqualTo(0);
		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.Storage.Count).IsEqualTo(1);
		await Assert.That(fileSystem.CheckedPaths.Single()).IsEqualTo(("/project", "/project/ProjectSettings/MonoBehaviour.asset"));
	}

	private sealed class FailingExporter : BinaryAssetExporter
	{
		public int CallCount { get; private set; }

		public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
		{
			CallCount++;
			return false;
		}
	}

	private sealed class PartialFailingExporter : BinaryAssetExporter
	{
		public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
		{
			fileSystem.File.WriteAllBytes(path, [1, 2, 3]);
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
