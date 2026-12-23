using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Assets.Bundles;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Extensions;
using TUnit.Core.Exceptions;

namespace AssetRipper.Tests;

internal class AssetExportCollectionPathTests
{
	[Test]
	public async Task AssetDirectoryTraversalFallsBackInsideProject()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
		behaviour.Name = "EscapedBehaviour";
		behaviour.OriginalDirectory = "../../../../outside";

		FullConfiguration settings = new();
		VirtualFileSystem fileSystem = new();
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager((_) => { }), null);
		new ExportHandler(settings).Export(gameData, "/output", fileSystem);

		await Assert.That(fileSystem.File.Exists("/output/ExportedProject/Assets/MonoBehaviour/EscapedBehaviour.asset")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/outside/EscapedBehaviour.asset")).IsFalse();
	}

	[Test]
	public async Task AssetFileNameDoesNotCollideWithExistingDirectory()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
		behaviour.Name = "Panel";
		behaviour.OriginalDirectory = "Assets/MonoBehaviour";

		FullConfiguration settings = new();
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output/ExportedProject/Assets/MonoBehaviour/Panel.asset");
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager((_) => { }), null);

		new ExportHandler(settings).Export(gameData, "/output", fileSystem);

		await Assert.That(fileSystem.Directory.Exists("/output/ExportedProject/Assets/MonoBehaviour/Panel.asset")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/output/ExportedProject/Assets/MonoBehaviour/Panel_0.asset")).IsTrue();
		await Assert.That(fileSystem.File.Exists("/output/ExportedProject/Assets/MonoBehaviour/Panel_0.asset.meta")).IsTrue();
	}

	[Test]
	public async Task ReExportedAssetKeepsStableMetaGuid()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
		behaviour.Name = "StableGuid";
		behaviour.OriginalDirectory = "Assets/MonoBehaviour";

		FullConfiguration settings = new();
		VirtualFileSystem fileSystem = new();
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager((_) => { }), null);
		ExportHandler exportHandler = new(settings);
		exportHandler.Export(gameData, "/output", fileSystem);
		exportHandler.Export(gameData, "/output", fileSystem);

		string firstGuid = ReadMetaGuid(fileSystem, "/output/ExportedProject/Assets/MonoBehaviour/StableGuid.asset.meta");
		string[] exportedAssets = fileSystem.Directory.GetFiles("/output/ExportedProject/Assets/MonoBehaviour", "*.asset", SearchOption.TopDirectoryOnly);
		string[] exportedMetaFiles = fileSystem.Directory.GetFiles("/output/ExportedProject/Assets/MonoBehaviour", "*.asset.meta", SearchOption.TopDirectoryOnly);
		await Assert.That(exportedAssets).Count().IsEqualTo(1);
		await Assert.That(exportedMetaFiles).Count().IsEqualTo(1);
		await Assert.That(fileSystem.File.Exists("/output/ExportedProject/Assets/MonoBehaviour/StableGuid_0.asset")).IsFalse();
		await Assert.That(ReadMetaGuid(fileSystem, exportedMetaFiles.Single())).IsEqualTo(firstGuid);
	}

	[Test]
	public async Task AssetExportSkipsOrphanMetaWithAnotherGuid()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
		behaviour.Name = "OrphanMeta";
		behaviour.OriginalDirectory = "Assets/MonoBehaviour";

		FullConfiguration settings = new();
		VirtualFileSystem fileSystem = new();
		const string directory = "/output/ExportedProject/Assets/MonoBehaviour";
		const string originalMeta = "fileFormatVersion: 2\nguid: 00112233445566778899aabbccddeeff\n";
		fileSystem.Directory.Create(directory);
		fileSystem.File.WriteAllText($"{directory}/OrphanMeta.asset.meta", originalMeta);
		GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager((_) => { }), null);

		new ExportHandler(settings).Export(gameData, "/output", fileSystem);

		await Assert.That(fileSystem.File.ReadAllText($"{directory}/OrphanMeta.asset.meta")).IsEqualTo(originalMeta);
		await Assert.That(fileSystem.File.Exists($"{directory}/OrphanMeta.asset")).IsFalse();
		await Assert.That(fileSystem.File.Exists($"{directory}/OrphanMeta_0.asset")).IsTrue();
		await Assert.That(fileSystem.File.Exists($"{directory}/OrphanMeta_0.asset.meta")).IsTrue();
	}

	[Test]
	public async Task StableMetaGuidDistinguishesSameNamedCollectionsAndProcessedBundles()
	{
		GameBundle firstBundle = CreateBundleWithDuplicateProcessedCollections();
		GameBundle secondBundle = CreateBundleWithDuplicateProcessedCollections();
		UnityGuid[] firstGuids = GetAssetGuids(firstBundle);
		UnityGuid[] secondGuids = GetAssetGuids(secondBundle);

		await Assert.That(firstGuids.Distinct().Count()).IsEqualTo(4);
		await Assert.That(secondGuids.SequenceEqual(firstGuids)).IsTrue();
	}

	[Test]
	public async Task StableMetaGuidIncludesSourceDirectoryForSameNamedFiles()
	{
		UnityGuid firstGuid = GetSingleAssetGuid("/source/one/shared.assets");
		UnityGuid secondGuid = GetSingleAssetGuid("/source/two/shared.assets");
		UnityGuid repeatedFirstGuid = GetSingleAssetGuid("/source/one/shared.assets");

		await Assert.That(firstGuid).IsNotEqualTo(secondGuid);
		await Assert.That(firstGuid).IsEqualTo(repeatedFirstGuid);
	}

	[Test]
	public async Task StableMetaGuidDoesNotDependOnUniqueCollectionOrder()
	{
		Dictionary<string, UnityGuid> firstOrder = GetOrderedCollectionGuids(false);
		Dictionary<string, UnityGuid> reversedOrder = GetOrderedCollectionGuids(true);

		await Assert.That(firstOrder["/source/one/shared.assets"]).IsEqualTo(reversedOrder["/source/one/shared.assets"]);
		await Assert.That(firstOrder["/source/two/shared.assets"]).IsEqualTo(reversedOrder["/source/two/shared.assets"]);
	}

	[Test]
	public async Task StableGuidOrdinalCacheBuildsOneIndexAndMatchesUncachedGuids()
	{
		GameBundle bundle = new();
		for (int bundleIndex = 0; bundleIndex < 12; bundleIndex++)
		{
			ProcessedBundle childBundle = bundle.AddNewProcessedBundle();
			for (int collectionIndex = 0; collectionIndex < 20; collectionIndex++)
			{
				ProcessedAssetCollection collection = childBundle.AddNewProcessedCollection($"Collection_{collectionIndex % 3}", UnityVersion.V_2022);
				collection.FilePath = $"/source/{collectionIndex % 3}.assets";
				IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
				behaviour.Name = $"Asset_{bundleIndex}_{collectionIndex}";
			}
		}

		IUnityObjectBase[] assets = bundle.FetchAssets().ToArray();
		UnityGuid[] expected = assets.Select(asset => new AssetExportCollection<IUnityObjectBase>(new BinaryAssetExporter(), asset).GUID).ToArray();
		UnityGuid[] actual;
		int indexedCollectionCount;
		int indexedBundleCount;
		int collectionEntryVisits;
		int bundleEntryVisits;
		using (AssetGuidOrdinalCache cache = AssetGuidOrdinalCache.BeginScope(bundle))
		{
			indexedCollectionCount = cache.IndexedCollectionCount;
			indexedBundleCount = cache.IndexedBundleCount;
			actual = assets.Select(asset => new AssetExportCollection<IUnityObjectBase>(new BinaryAssetExporter(), asset).GUID).ToArray();
			indexedCollectionCount += cache.IndexedCollectionCount;
			indexedBundleCount += cache.IndexedBundleCount;
			collectionEntryVisits = cache.CollectionEntryVisits;
			bundleEntryVisits = cache.BundleEntryVisits;
		}

		await Assert.That(indexedCollectionCount).IsEqualTo(480);
		await Assert.That(indexedBundleCount).IsEqualTo(26);
		await Assert.That(collectionEntryVisits).IsEqualTo(240);
		await Assert.That(bundleEntryVisits).IsEqualTo(12);
		await Assert.That(actual.SequenceEqual(expected)).IsTrue();
	}

	[Test]
	public async Task StableGuidOrdinalCacheIndexesAppendedCollectionsAndBundles()
	{
		GameBundle bundle = new();
		ProcessedBundle firstBundle = bundle.AddNewProcessedBundle();
		ProcessedAssetCollection firstCollection = firstBundle.AddNewProcessedCollection("Same", UnityVersion.V_2022);
		firstCollection.FilePath = "/source/Same.assets";
		IMonoBehaviour firstAsset = firstCollection.CreateMonoBehaviour();

		UnityGuid collectionGuid;
		UnityGuid bundleGuid;
		int collectionCountAfterCollectionAppend;
		int collectionCountAfterBundleAppend;
		int bundleCountAfterAppend;
		IMonoBehaviour appendedCollectionAsset;
		IMonoBehaviour appendedBundleAsset;
		using (AssetGuidOrdinalCache cache = AssetGuidOrdinalCache.BeginScope(bundle))
		{
			ProcessedAssetCollection appendedCollection = firstBundle.AddNewProcessedCollection("Same", UnityVersion.V_2022);
			appendedCollection.FilePath = "/source/Same.assets";
			appendedCollectionAsset = appendedCollection.CreateMonoBehaviour();
			collectionGuid = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), appendedCollectionAsset).GUID;
			collectionCountAfterCollectionAppend = cache.IndexedCollectionCount;

			ProcessedBundle appendedBundle = bundle.AddNewProcessedBundle();
			ProcessedAssetCollection appendedBundleCollection = appendedBundle.AddNewProcessedCollection("Same", UnityVersion.V_2022);
			appendedBundleCollection.FilePath = "/source/Same.assets";
			appendedBundleAsset = appendedBundleCollection.CreateMonoBehaviour();
			bundleGuid = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), appendedBundleAsset).GUID;
			collectionCountAfterBundleAppend = cache.IndexedCollectionCount;
			bundleCountAfterAppend = cache.IndexedBundleCount;
		}

		await Assert.That(collectionCountAfterCollectionAppend).IsEqualTo(2);
		await Assert.That(collectionCountAfterBundleAppend).IsEqualTo(3);
		await Assert.That(bundleCountAfterAppend).IsEqualTo(3);
		await Assert.That(collectionGuid).IsEqualTo(new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), appendedCollectionAsset).GUID);
		await Assert.That(bundleGuid).IsEqualTo(new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), appendedBundleAsset).GUID);
		await Assert.That(new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), firstAsset).GUID)
			.IsNotEqualTo(collectionGuid);
	}

	[Test]
	public async Task StableGuidOrdinalCacheRestoresParentScopeAfterNestedScopeAndException()
	{
		GameBundle outerBundle = new();
		ProcessedBundle outerProcessedBundle = outerBundle.AddNewProcessedBundle();
		ProcessedAssetCollection outerCollection = outerProcessedBundle.AddNewProcessedCollection("Same", UnityVersion.V_2022);
		outerCollection.FilePath = "/source/Same.assets";
		IMonoBehaviour outerAsset = outerCollection.CreateMonoBehaviour();
		UnityGuid nestedGuid;
		UnityGuid cachedGuid;
		int collectionCountAfterAppend;
		GameBundle nestedBundle = new();

		using (AssetGuidOrdinalCache outerCache = AssetGuidOrdinalCache.BeginScope(outerBundle))
		{
			ProcessedAssetCollection nestedCollection = nestedBundle.AddNewProcessedBundle().AddNewProcessedCollection("Same", UnityVersion.V_2022);
			nestedCollection.FilePath = "/source/Same.assets";
			IMonoBehaviour nestedAsset = nestedCollection.CreateMonoBehaviour();
			using (AssetGuidOrdinalCache nestedCache = AssetGuidOrdinalCache.BeginScope(nestedBundle))
			{
				nestedGuid = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), nestedAsset).GUID;
			}

			try
			{
				using AssetGuidOrdinalCache exceptionalScope = AssetGuidOrdinalCache.BeginScope(nestedBundle);
				throw new InvalidOperationException("Scope cleanup test.");
			}
			catch (InvalidOperationException)
			{
			}

			ProcessedAssetCollection appendedCollection = outerProcessedBundle.AddNewProcessedCollection("Same", UnityVersion.V_2022);
			appendedCollection.FilePath = "/source/Same.assets";
			IMonoBehaviour appendedAsset = appendedCollection.CreateMonoBehaviour();
			cachedGuid = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), appendedAsset).GUID;
			collectionCountAfterAppend = outerCache.IndexedCollectionCount;
		}

		await Assert.That(collectionCountAfterAppend).IsEqualTo(2);
		await Assert.That(cachedGuid).IsNotEqualTo(new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), outerAsset).GUID);
		await Assert.That(nestedGuid).IsEqualTo(new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(),
			nestedBundle.FetchAssets().OfType<IMonoBehaviour>().Single()).GUID);
	}

	[Test]
	public async Task StableGuidOrdinalCacheRefreshesWhenCollectionIdentityChanges()
	{
		GameBundle bundle = new();
		ProcessedBundle processedBundle = bundle.AddNewProcessedBundle();
		ProcessedAssetCollection collection = processedBundle.AddNewProcessedCollection("Before", UnityVersion.V_2022);
		collection.FilePath = "/source/Before.assets";
		IMonoBehaviour asset = collection.CreateMonoBehaviour();
		UnityGuid cachedGuid;

		using (AssetGuidOrdinalCache cache = AssetGuidOrdinalCache.BeginScope(bundle))
		{
			_ = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), asset).GUID;
			collection.Name = "After";
			collection.FilePath = "/source/After.assets";
			cachedGuid = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), asset).GUID;
		}

		UnityGuid uncachedGuid = new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), asset).GUID;
		await Assert.That(cachedGuid).IsEqualTo(uncachedGuid);
	}

	private static Dictionary<string, UnityGuid> GetOrderedCollectionGuids(bool reverse)
	{
		GameBundle bundle = new();
		ProcessedBundle processedBundle = bundle.AddNewProcessedBundle("stable_processed");
		string[] paths = reverse ? ["/source/two/shared.assets", "/source/one/shared.assets"] : ["/source/one/shared.assets", "/source/two/shared.assets"];
		Dictionary<string, UnityGuid> result = new(StringComparer.Ordinal);
		foreach (string path in paths)
		{
			string collectionName = path.Contains("/one/", StringComparison.Ordinal) ? "one" : "two";
			ProcessedAssetCollection collection = processedBundle.AddNewProcessedCollection(collectionName, UnityVersion.V_2022);
			collection.FilePath = path;
			IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
			behaviour.Name = "SharedAssetName";
			result.Add(path, new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), behaviour).GUID);
		}
		return result;
	}

	private static UnityGuid GetSingleAssetGuid(string sourceFilePath)
	{
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedBundle().AddNewProcessedCollection("shared.assets", UnityVersion.V_2022);
		collection.FilePath = sourceFilePath;
		IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
		return new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), behaviour).GUID;
	}

	private static GameBundle CreateBundleWithDuplicateProcessedCollections()
	{
		GameBundle bundle = new();
		for (int bundleIndex = 0; bundleIndex < 2; bundleIndex++)
		{
			ProcessedBundle processedBundle = bundle.AddNewProcessedBundle();
			for (int collectionIndex = 0; collectionIndex < 2; collectionIndex++)
			{
				ProcessedAssetCollection collection = processedBundle.AddNewProcessedCollection("SameName", UnityVersion.V_2022);
				IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
				behaviour.Name = "SharedAssetName";
				behaviour.OriginalDirectory = "Assets/MonoBehaviour";
			}
		}
		return bundle;
	}

	private static UnityGuid[] GetAssetGuids(GameBundle bundle) => bundle.FetchAssets()
		.OfType<IMonoBehaviour>()
		.Select(asset => new AssetExportCollection<IMonoBehaviour>(new BinaryAssetExporter(), asset).GUID)
		.ToArray();

	[Test]
	public async Task AssetExportRejectsSymlinkedDirectoryOutsideProject()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.AssetExportSymlinkTests.").FullName;
		string projectDirectory = Path.Join(workspace, "output", "ExportedProject");
		string assetsDirectory = Path.Join(projectDirectory, "Assets");
		string outsideDirectory = Path.Join(workspace, "outside");
		string symlinkDirectory = Path.Join(assetsDirectory, "MonoBehaviour");
		Directory.CreateDirectory(assetsDirectory);
		Directory.CreateDirectory(outsideDirectory);

		try
		{
			try
			{
				Directory.CreateSymbolicLink(symlinkDirectory, outsideDirectory);
			}
			catch (Exception exception) when (exception is PlatformNotSupportedException or UnauthorizedAccessException or IOException or System.Security.SecurityException)
			{
				throw new SkipTestException($"Directory symlinks are unavailable in this environment: {exception.Message}");
			}

			ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
			IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
			behaviour.Name = "EscapedBehaviour";
			behaviour.OriginalDirectory = "Assets/MonoBehaviour";
			FullConfiguration settings = new();
			GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager((_) => { }), null);

			new ExportHandler(settings).Export(gameData, Path.Join(workspace, "output"), LocalFileSystem.Instance);

			await Assert.That(Directory.Exists(symlinkDirectory)).IsTrue();
			await Assert.That(File.Exists(Path.Join(outsideDirectory, "EscapedBehaviour.asset"))).IsFalse();
			await Assert.That(File.Exists(Path.Join(outsideDirectory, "EscapedBehaviour.asset.meta"))).IsFalse();
		}
		finally
		{
			if (Directory.Exists(symlinkDirectory))
			{
				Directory.Delete(symlinkDirectory);
			}
			Directory.Delete(workspace, recursive: true);
		}
	}

	private static string ReadMetaGuid(VirtualFileSystem fileSystem, string path)
	{
		string guidLine = fileSystem.File.ReadAllText(path)
			.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
			.Single(line => line.StartsWith("guid: ", StringComparison.Ordinal));
		return guidLine["guid: ".Length..];
	}
}
