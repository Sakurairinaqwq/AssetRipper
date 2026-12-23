using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Bundles;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated.Classes.ClassID_1034;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AssetRipper.Export.UnityProjects;

public class AssetExportCollection<T> : ExportCollection where T : IUnityObjectBase
{
	public AssetExportCollection(IAssetExporter assetExporter, T asset)
	{
		AssetExporter = assetExporter ?? throw new ArgumentNullException(nameof(assetExporter));
		Asset = asset ?? throw new ArgumentNullException(nameof(asset));
		GUID = CreateStableGuid(asset);
	}

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		string projectRoot = fileSystem.Path.GetFullPath(projectDirectory);
		string subPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(projectRoot, FileSystem.FixInvalidPathCharacters(Asset.GetBestDirectory())));
		if (!IsPathWithinDirectory(fileSystem, projectRoot, subPath))
		{
			Logger.Warning(LogCategory.Export, $"Asset '{Asset.GetBestName()}' has an export directory outside the project. Falling back to its class directory.");
			subPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(projectRoot, "Assets", FileSystem.FixInvalidPathCharacters(Asset.ClassName)));
		}
		if (fileSystem.Directory.HasReparsePointInPath(projectRoot, subPath))
		{
			Logger.Warning(LogCategory.Export, $"Asset '{Asset.GetBestName()}' has a reparse point in its export directory. Skipping");
			return false;
		}

		fileSystem.Directory.Create(subPath);

		string filePath = FindExistingOrAvailableExportPath(fileSystem, subPath, GetFileName(Asset));
		if (fileSystem.Directory.HasReparsePointInPath(projectRoot, filePath)
			|| fileSystem.Directory.HasReparsePointInPath(projectRoot, $"{filePath}.meta"))
		{
			Logger.Warning(LogCategory.Export, $"Asset '{Asset.GetBestName()}' has a reparse point in its output path. Skipping");
			return false;
		}

		string[] additionalOutputPaths = GetAdditionalOutputPaths(filePath).ToArray();
		if (additionalOutputPaths.Any(path => fileSystem.Directory.HasReparsePointInPath(projectRoot, path)))
		{
			Logger.Warning(LogCategory.Export, $"Asset '{Asset.GetBestName()}' has a reparse point in an additional output path. Skipping");
			return false;
		}

		using AtomicExportFileSet transaction = new(fileSystem, [filePath, $"{filePath}.meta", .. additionalOutputPaths]);
		try
		{
			if (!ExportInner(container, filePath, projectDirectory, fileSystem))
			{
				transaction.Dispose();
				AssetExportPathCache.Current?.ReleaseIfUnused(fileSystem, filePath, GUID);
				return false;
			}
			Meta meta = new(GUID, CreateImporter(container));
			ExportMeta(container, meta, filePath, fileSystem);
			CommitAdditionalOutputs(container, filePath, projectDirectory, fileSystem);
			transaction.Commit();
		}
		catch (Exception exception)
		{
			try
			{
				transaction.Dispose();
				AssetExportPathCache.Current?.ReleaseIfUnused(fileSystem, filePath, GUID);
			}
			catch (Exception rollbackException)
			{
				throw new AggregateException("Asset export failed and previous outputs could not be fully restored.", exception, rollbackException);
			}
			throw;
		}
		AssetExportPathCache.Current?.Register(fileSystem, filePath, GUID);
		return true;
	}

	private static bool IsPathWithinDirectory(FileSystem fileSystem, string directory, string path)
	{
		string relativePath = fileSystem.Path.GetRelativePath(directory, path);
		return !fileSystem.Path.IsPathRooted(relativePath)
			&& relativePath != ".."
			&& !relativePath.StartsWith("../", StringComparison.Ordinal)
			&& !relativePath.StartsWith("..\\", StringComparison.Ordinal);
	}

	public override bool Contains(IUnityObjectBase asset)
	{
		return Asset.AssetInfo == asset.AssetInfo;
	}

	public override long GetExportID(IExportContainer container, IUnityObjectBase asset)
	{
		if (asset.AssetInfo == Asset.AssetInfo)
		{
			return ExportIdHandler.GetMainExportID(Asset);
		}
		throw new ArgumentException(null, nameof(asset));
	}

	public override MetaPtr CreateExportPointer(IExportContainer container, IUnityObjectBase asset, bool isLocal)
	{
		long exportID = GetExportID(container, asset);
		return isLocal ?
			new MetaPtr(exportID) :
			new MetaPtr(exportID, GUID, AssetExporter.ToExportType(Asset));
	}

	/// <summary>
	/// 
	/// </summary>
	/// <param name="container"></param>
	/// <param name="filePath">The full path to the exported asset destination</param>
	/// <param name="dirPath">The full path to the project export directory</param>
	/// <returns>True if export was successful, false otherwise</returns>
	protected virtual bool ExportInner(IExportContainer container, string filePath, string dirPath, FileSystem fileSystem)
	{
		return AssetExporter.Export(container, Asset, filePath, fileSystem);
	}

	/// <summary>
	/// Returns related outputs that should commit with the primary asset and metadata.
	/// </summary>
	protected virtual IEnumerable<string> GetAdditionalOutputPaths(string filePath) => [];

	/// <summary>
	/// Commits related outputs after the primary asset and metadata have been written.
	/// </summary>
	protected virtual void CommitAdditionalOutputs(IExportContainer container, string filePath, string projectDirectory, FileSystem fileSystem)
	{
	}

	protected virtual IUnityObjectBase CreateImporter(IExportContainer container)
	{
		INativeFormatImporter importer = NativeFormatImporter.Create(container.File, container.ExportVersion);
		importer.MainObjectFileID = GetExportID(container, Asset);
		if (importer.Has_AssetBundleName_R() && Asset.AssetBundleName is not null)
		{
			importer.AssetBundleName_R = Asset.AssetBundleName;
		}
		return importer;
	}

	public override UnityGuid GUID { get; }
	public override IAssetExporter AssetExporter { get; }
	public override AssetCollection File => Asset.Collection;
	public override IEnumerable<IUnityObjectBase> Assets
	{
		get { yield return Asset; }
	}
	public override string Name => Asset.GetBestName();
	public T Asset { get; }

	private string FindExistingOrAvailableExportPath(FileSystem fileSystem, string directoryPath, string baseFileName)
	{
		if (AssetExportPathCache.Current is { } cache)
		{
			return cache.Find(fileSystem, directoryPath, baseFileName, GUID);
		}

		for (int suffix = -1; suffix < int.MaxValue; suffix++)
		{
			string fileName = GetUniqueFileNameCandidate(baseFileName, FileSystem.MaxFileNameLength - ".meta".Length, suffix);
			string assetPath = fileSystem.Path.Join(directoryPath, fileName);
			string metaPath = $"{assetPath}.meta";
			bool assetPathOccupied = fileSystem.File.Exists(assetPath) || fileSystem.Directory.Exists(assetPath);
			bool metaPathOccupied = fileSystem.File.Exists(metaPath) || fileSystem.Directory.Exists(metaPath);
			if (fileSystem.File.Exists(metaPath) && !fileSystem.Directory.Exists(assetPath))
			{
				foreach (string line in fileSystem.File.ReadAllText(metaPath).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
				{
					if (line.Trim().Equals($"{Meta.GuidName}: {GUID}", StringComparison.OrdinalIgnoreCase))
					{
						return assetPath;
					}
				}
			}

			if (!assetPathOccupied && !metaPathOccupied)
			{
				return assetPath;
			}
		}
		throw new IOException($"Can't generate a safe export file name for '{baseFileName}'.");
	}

	private static UnityGuid CreateStableGuid(IUnityObjectBase asset)
	{
		StringBuilder identity = new();
		AppendIdentity(asset.Collection.Name);
		AppendIdentity(asset.Collection.FilePath);
		AppendIdentity(asset.Collection.GetType().FullName ?? asset.Collection.GetType().Name);
		AppendIdentity(AssetGuidOrdinalCache.GetCollectionDisambiguationIndex(asset.Collection).ToString(CultureInfo.InvariantCulture));
		AppendIdentity(asset.PathID.ToString(CultureInfo.InvariantCulture));
		AppendIdentity(asset.ClassID.ToString(CultureInfo.InvariantCulture));

		for (Bundle? bundle = asset.Collection.Bundle; bundle is not null; bundle = bundle.Parent)
		{
			AppendIdentity(bundle.GetType().FullName ?? bundle.GetType().Name);
			// Processed bundle names are random. Their stable position in the parent hierarchy
			// distinguishes sibling bundles without making GUIDs change between imports.
			if (bundle is not ProcessedBundle)
			{
				AppendIdentity(bundle.Name);
			}
			AppendIdentity(AssetGuidOrdinalCache.GetBundleDisambiguationIndex(bundle).ToString(CultureInfo.InvariantCulture));
		}

		byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString()));
		return UnityGuid.Parse(Convert.ToHexString(hash.AsSpan(0, 16)));

		void AppendIdentity(string value)
		{
			identity.Append(value.Length.ToString(CultureInfo.InvariantCulture));
			identity.Append(':');
			identity.Append(value);
			identity.Append('|');
		}
	}
}
