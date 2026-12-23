using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.RawAssets;
using AssetRipper.Import.AssetCreation;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal class RawAssetExportTests
{
	[Test]
	public async Task UnknownObjectBatchExportDoesNotOverwriteOneAssetWithAnother()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		UnknownObject first = collection.CreateAsset(-1, info => new UnknownObject(info, [1, 2, 3]));
		UnknownObject second = collection.CreateAsset(-2, info => new UnknownObject(info, [4, 5, 6]));
		UnknownObjectExporter exporter = new();
		VirtualFileSystem fileSystem = new();
		const string path = "/output/raw.unknown";

		bool result = exporter.Export(new TestExportContainer(collection), [first, second], path, fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists(path)).IsFalse();
	}

	[Test]
	public async Task UnknownObjectExportPreservesRawBytes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		UnknownObject asset = collection.CreateAsset(-1, info => new UnknownObject(info, [1, 2, 3, 4]));
		UnknownObjectExporter exporter = new();
		VirtualFileSystem fileSystem = new();
		const string path = "/output/raw.unknown";
		fileSystem.Directory.Create("/output");

		bool result = exporter.Export(new TestExportContainer(collection), asset, path, fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes(path).SequenceEqual(new byte[] { 1, 2, 3, 4 })).IsTrue();
	}

	[Test]
	public async Task UnreadableObjectBatchExportDoesNotOverwriteOneAssetWithAnother()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		UnreadableObject first = collection.CreateAsset(28, info => new UnreadableObject(info, [1, 2, 3]));
		UnreadableObject second = collection.CreateAsset(28, info => new UnreadableObject(info, [4, 5, 6]));
		UnreadableObjectExporter exporter = new();
		VirtualFileSystem fileSystem = new();
		const string path = "/output/raw.unreadable";

		bool result = exporter.Export(new TestExportContainer(collection), [first, second], path, fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists(path)).IsFalse();
	}

	[Test]
	public async Task UnreadableObjectExportSanitizesNameAndPreservesRawBytes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		UnreadableObject asset = collection.CreateAsset(28, info => new UnreadableObject(info, [7, 8, 9]));
		asset.Name = "../outside";
		UnreadableObjectExporter exporter = new();
		UnreadableExportCollection exportCollection = new(exporter, asset);
		VirtualFileSystem fileSystem = new();
		TestExportContainer container = new(collection);

		bool result = exportCollection.Export(container, "/output", fileSystem);

		string safePath = "/output/AssetRipper/UnreadableAssets/Texture2D/.._outside.unreadable";
		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.Exists(safePath)).IsTrue();
		await Assert.That(fileSystem.File.Exists("/output/AssetRipper/outside.unreadable")).IsFalse();
		await Assert.That(fileSystem.File.ReadAllBytes(safePath).SequenceEqual(new byte[] { 7, 8, 9 })).IsTrue();
	}

	private sealed class TestExportContainer : IExportContainer
	{
		public TestExportContainer(AssetCollection file) => File = file;

		public long GetExportID(IUnityObjectBase asset) => throw new NotSupportedException();
		public AssetType ToExportType(Type type) => AssetType.Meta;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
		public AssetCollection File { get; }
		public UnityVersion ExportVersion => File.Version;
	}
}
