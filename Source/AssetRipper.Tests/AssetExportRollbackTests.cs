using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class AssetExportRollbackTests
{
	[Test]
	[Arguments(false, false)]
	[Arguments(false, true)]
	[Arguments(true, false)]
	[Arguments(true, true)]
	public async Task FailureRestoresAssetAndMetaAndReleasesNewFileName(bool existing, bool failDuringImporter)
	{
		const string folder = "/project/Assets/Tests";
		const string path = folder + "/Panel.asset";
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		var asset = collection.CreateMonoBehaviour();
		asset.Name = "Panel";
		asset.OriginalDirectory = "Assets/Tests";
		FailingCollection export = new(asset, failDuringImporter);
		Container container = new(collection);
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create(folder);
		string meta = $"guid: {export.GUID}\n";
		if (existing)
		{
			fileSystem.File.WriteAllText(path, "original");
			fileSystem.File.WriteAllText(path + ".meta", meta);
		}

		using (AssetExportPathCache cache = AssetExportPathCache.BeginScope())
		{
			try
			{
				bool result = export.Export(container, "/project", fileSystem);
				if (failDuringImporter || result)
				{
					throw new InvalidOperationException("A simulated failure must propagate.");
				}
			}
			catch (IOException) when (failDuringImporter)
			{
			}
			string retry = cache.Find(fileSystem, folder, "Panel.asset", export.GUID);
			if (retry != path)
			{
				throw new InvalidOperationException($"Retry selected '{retry}' instead of '{path}'.");
			}
		}

		await Assert.That(fileSystem.Directory.GetFiles(folder, "*", SearchOption.TopDirectoryOnly)).Count().IsEqualTo(existing ? 2 : 0);
		if (existing)
		{
			await Assert.That(fileSystem.File.ReadAllText(path)).IsEqualTo("original");
			await Assert.That(fileSystem.File.ReadAllText(path + ".meta")).IsEqualTo(meta);
		}
	}

	private sealed class FailingCollection(IUnityObjectBase asset, bool failDuringImporter)
		: AssetExportCollection<IUnityObjectBase>(new BinaryAssetExporter(), asset)
	{
		protected override bool ExportInner(IExportContainer container, string filePath, string dirPath, FileSystem fileSystem)
		{
			fileSystem.File.WriteAllText(filePath, "partial");
			return failDuringImporter;
		}

		protected override IUnityObjectBase CreateImporter(IExportContainer container) => throw new IOException("Importer failure");
	}

	private sealed class Container(AssetCollection collection) : IExportContainer
	{
		public AssetCollection File => collection;
		public UnityVersion ExportVersion => File.Version;
		public long GetExportID(IUnityObjectBase asset) => throw new NotSupportedException();
		public AssetType ToExportType(Type type) => AssetType.Serialized;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => MetaPtr.NullPtr;
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
	}
}
