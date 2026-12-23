using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Logging;
using AssetRipper.Processing.Prefabs;
using AssetRipper.Processing.Scenes;
using AssetRipper.SourceGenerated.Classes.ClassID_1030;
using AssetRipper.SourceGenerated.Classes.ClassID_3;

namespace AssetRipper.Export.UnityProjects.Project;

public class SceneExportCollection : ExportCollection, IComparer<IUnityObjectBase>
{
	public SceneExportCollection(IAssetExporter assetExporter, SceneHierarchyObject hierarchy)
	{
		ArgumentNullException.ThrowIfNull(assetExporter);
		ArgumentNullException.ThrowIfNull(hierarchy);

		AssetExporter = assetExporter;
		Hierarchy = hierarchy;
		CurrentFile = Hierarchy.Collection;//Have to set it to something.

		// Path IDs are local to the source file. Reserve the originals before
		// assigning IDs to generated objects or merging multiple source files.
		HashSet<long> usedIds = [0];
		List<IUnityObjectBase> pending = [];
		foreach (IUnityObjectBase asset in Hierarchy.Assets)
		{
			if (asset.Collection is SerializedAssetCollection && usedIds.Add(asset.PathID))
			{
				m_exportIDs.Add(asset, asset.PathID);
			}
			else
			{
				pending.Add(asset);
			}
		}
		int index = 0;
		foreach (IUnityObjectBase asset in pending)
		{
			m_exportIDs.Add(asset, ExportIdHandler.ReserveNextId(asset, usedIds, ref index));
		}

		componentArray = hierarchy.ExportableAssets.Order(this).ToArray();
	}

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		string projectRoot = fileSystem.Path.GetFullPath(projectDirectory);
		if (!TryGetAllowedSceneRoot(Scene.Path, out string? sceneRoot))
		{
			Logger.Log(LogType.Warning, LogCategory.Export, $"Scene '{Scene.Name}' has an invalid export path. Skipping");
			return false;
		}
		string normalizedScenePath = Scene.Path.Replace('\\', '/');
		string filePath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(projectRoot, $"{normalizedScenePath}.{ExportExtension}"));
		string sceneRootPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(projectRoot, sceneRoot));
		if (!IsPathWithinDirectory(fileSystem, sceneRootPath, filePath))
		{
			Logger.Log(LogType.Warning, LogCategory.Export, $"Scene '{Scene.Name}' has an export path outside its Unity asset directory. Skipping");
			return false;
		}
		if (fileSystem.Directory.HasReparsePointInPath(projectRoot, filePath)
			|| fileSystem.Directory.HasReparsePointInPath(projectRoot, $"{filePath}.meta"))
		{
			Logger.Log(LogType.Warning, LogCategory.Export, $"Scene '{Scene.Name}' has a reparse point in its output path. Skipping");
			return false;
		}
		if (fileSystem.Directory.Exists(filePath) || fileSystem.Directory.Exists($"{filePath}.meta"))
		{
			Logger.Log(LogType.Warning, LogCategory.Export, $"Scene '{Scene.Name}' has a directory at its output path. Skipping");
			return false;
		}
		string folderPath = fileSystem.Path.GetDirectoryName(filePath)!;

		if (IsSceneDuplicate(container))
		{
			if (fileSystem.File.Exists(filePath))
			{
				Logger.Log(LogType.Warning, LogCategory.Export, $"Duplicate scene '{Scene.Path}' has been found. Skipping");
				return false;
			}
		}
		if (HasCaseInsensitiveScenePathCollision(fileSystem, folderPath, filePath))
		{
			Logger.Log(LogType.Warning, LogCategory.Export, $"Scene '{Scene.Path}' collides with an existing scene path on a case-insensitive file system. Skipping");
			return false;
		}

		fileSystem.Directory.Create(folderPath);
		return ExportScene(container, folderPath, filePath, Scene.Name, fileSystem);
	}

	private static bool HasCaseInsensitiveScenePathCollision(FileSystem fileSystem, string folderPath, string filePath)
	{
		if (!fileSystem.File.Exists(filePath))
		{
			return false;
		}

		string fileName = fileSystem.Path.GetFileName(filePath);
		return fileSystem.Directory.GetFiles(folderPath, "*.unity", SearchOption.TopDirectoryOnly)
			.Any(existingPath => !string.Equals(fileSystem.Path.GetFileName(existingPath), fileName, StringComparison.Ordinal)
				&& string.Equals(fileSystem.Path.GetFileName(existingPath), fileName, StringComparison.OrdinalIgnoreCase));
	}

	private static bool TryGetAllowedSceneRoot(string scenePath, [NotNullWhen(true)] out string? sceneRoot)
	{
		string normalizedPath = scenePath.Replace('\\', '/');
		if (normalizedPath.StartsWith('/')
			|| (normalizedPath.Length >= 2 && char.IsAsciiLetter(normalizedPath[0]) && normalizedPath[1] == ':'))
		{
			sceneRoot = null;
			return false;
		}

		string[] segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
		if (segments.Length < 2 || segments.Any(segment => segment is "." or ".."))
		{
			sceneRoot = null;
			return false;
		}

		if (segments[0].Equals("Assets", StringComparison.Ordinal))
		{
			sceneRoot = "Assets";
			return true;
		}
		if (segments[0].Equals("Packages", StringComparison.Ordinal) && segments.Length >= 3)
		{
			sceneRoot = "Packages";
			return true;
		}
		if (segments[0].Equals("Library", StringComparison.Ordinal)
			&& segments[1].Equals("PackageCache", StringComparison.Ordinal))
		{
			sceneRoot = "Library/PackageCache";
			return true;
		}

		sceneRoot = null;
		return false;
	}

	private static bool IsPathWithinDirectory(FileSystem fileSystem, string directory, string path)
	{
		string relativePath = fileSystem.Path.GetRelativePath(directory, path);
		return !fileSystem.Path.IsPathRooted(relativePath)
			&& relativePath != ".."
			&& !relativePath.StartsWith("../", StringComparison.Ordinal)
			&& !relativePath.StartsWith("..\\", StringComparison.Ordinal);
	}

	protected virtual bool ExportScene(IExportContainer container, string folderPath, string filePath, string sceneName, FileSystem fileSystem)
	{
		using AtomicExportFileSet outputs = new(fileSystem, [filePath, $"{filePath}.meta"]);
		if (!AssetExporter.Export(container, ExportableAssets, filePath, fileSystem))
		{
			return false;
		}

		IDefaultImporter sceneImporter = DefaultImporter.Create(container.File, container.ExportVersion);
		if (sceneImporter.Has_AssetBundleName_R() && Hierarchy.AssetBundleName is not null)
		{
			sceneImporter.AssetBundleName_R = Hierarchy.AssetBundleName;
		}
		Meta meta = new Meta(GUID, sceneImporter);
		ExportMeta(container, meta, filePath, fileSystem);
		outputs.Commit();
		return true;
	}

	public override bool Contains(IUnityObjectBase asset)
	{
		return m_exportIDs.ContainsKey(asset);
	}

	public override long GetExportID(IExportContainer container, IUnityObjectBase asset)
	{
		return m_exportIDs[asset];
	}

	public override MetaPtr CreateExportPointer(IExportContainer container, IUnityObjectBase asset, bool isLocal)
	{
		long exportID = GetExportID(container, asset);
		if (isLocal)
		{
			return new MetaPtr(exportID);
		}
		else
		{
			return new MetaPtr(exportID, GUID, AssetType.Serialized);
		}
	}

	public int Compare(IUnityObjectBase? obj1, IUnityObjectBase? obj2)
	{
		if (obj1?.ClassID == obj2?.ClassID)
		{
			return 0;
		}

		if (obj1 is ILevelGameManager)
		{
			if (obj2 is ILevelGameManager)
			{
				return obj1.ClassID < obj2.ClassID ? -1 : 1;
			}
			else
			{
				return -1;
			}
		}
		else if (obj2 is ILevelGameManager)
		{
			return 1;
		}
		else
		{
			return 0;
		}
	}

	private bool IsSceneDuplicate(IExportContainer container)
	{
		if (SceneHelpers.TryGetFileNameToSceneIndex(File.Name, File.OriginalVersion, out int index))
		{
			return container.IsSceneDuplicate(index);
		}
		return false;
	}

	public override IEnumerable<IUnityObjectBase> Assets
	{
		get
		{
			foreach (IUnityObjectBase asset in Hierarchy.Assets)
			{
				CurrentFile = asset.Collection;
				yield return asset;
			}
			CurrentFile = Hierarchy.Collection;
			yield return Hierarchy;
		}
	}

	public override IEnumerable<IUnityObjectBase> ExportableAssets
	{
		get
		{
			foreach (IUnityObjectBase asset in componentArray)
			{
				CurrentFile = asset.Collection;
				yield return asset;
			}
		}
	}

	public virtual string ExportExtension => "unity";

	/// <summary>
	/// The <see cref="SceneDefinition.Name"/> of <see cref="Scene"/>.
	/// </summary>
	public override string Name => Scene.Name;

	public override AssetCollection File => CurrentFile;
	public override UnityGuid GUID => Scene.GUID;
	public override IAssetExporter AssetExporter { get; }
	public SceneHierarchyObject Hierarchy { get; }
	public SceneDefinition Scene => Hierarchy.Scene;
	private AssetCollection CurrentFile { get; set; }

	private readonly IUnityObjectBase[] componentArray;
	private readonly Dictionary<IUnityObjectBase, long> m_exportIDs = new();
}
