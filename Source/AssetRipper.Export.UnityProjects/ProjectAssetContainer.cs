using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.Configuration;
using AssetRipper.Processing.Scenes;
using AssetRipper.SourceGenerated.Classes.ClassID_141;
using System.Diagnostics;


namespace AssetRipper.Export.UnityProjects;

public class ProjectAssetContainer : IExportContainer
{
	public ProjectAssetContainer(ProjectExporter exporter, CoreConfiguration options, IEnumerable<IUnityObjectBase> assets,
		IReadOnlyList<IExportCollection> collections)
	{
		m_exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
		CurrentCollection = null!;

		ExportVersion = options.Version;

		m_buildSettings = assets.OfType<IBuildSettings>().FirstOrDefault();

		List<(string Path, UnityGuid Guid)> scenes = new();
		foreach (IExportCollection collection in collections)
		{
			foreach (IUnityObjectBase asset in collection.Assets)
			{
				CheckIfAlreadyAdded(this, asset, collection);
				m_assetCollections.Add(asset, collection);
			}
			if (collection is SceneExportCollection scene)
			{
				scenes.Add((scene.Scene.Path, scene.GUID));
			}
		}
		m_scenePathLookup = new ScenePathGuidLookup(scenes);

		[Conditional("DEBUG")]
		static void CheckIfAlreadyAdded(ProjectAssetContainer container, IUnityObjectBase asset, IExportCollection currentCollection)
		{
			if (container.m_assetCollections.TryGetValue(asset, out IExportCollection? previousCollection))
			{
				throw new ArgumentException($"Asset {asset} is already added by {previousCollection}");
			}
		}
	}

	public long GetExportID(IUnityObjectBase asset)
	{
		if (m_assetCollections.TryGetValue(asset, out IExportCollection? collection))
		{
			return collection.GetExportID(this, asset);
		}

		return ExportIdHandler.GetMainExportID(asset);
	}

	public AssetType ToExportType(Type type)
	{
		return m_exporter.ToExportType(type);
	}

	public MetaPtr CreateExportPointer(IUnityObjectBase asset)
	{
		if (m_assetCollections.TryGetValue(asset, out IExportCollection? collection))
		{
			return collection.CreateExportPointer(this, asset, collection == CurrentCollection);
		}

		return MetaPtr.CreateMissingReference(asset.ClassID, AssetType.Meta);
	}

	public UnityGuid ScenePathToGUID(string path)
	{
		return m_scenePathLookup.Find(path);
	}

	public bool IsSceneDuplicate(int sceneIndex) => SceneHelpers.IsSceneDuplicate(sceneIndex, m_buildSettings);

	public IExportCollection CurrentCollection { get; set; }
	public AssetCollection File => CurrentCollection.File;
	public UnityVersion ExportVersion { get; }

	private readonly ProjectExporter m_exporter;
	private readonly Dictionary<IUnityObjectBase, IExportCollection> m_assetCollections = new();

	private readonly IBuildSettings? m_buildSettings;
	private readonly ScenePathGuidLookup m_scenePathLookup;
}

internal sealed class ScenePathGuidLookup
{
	private readonly Dictionary<string, UnityGuid> paths;
	private readonly int longestPath;

	internal ScenePathGuidLookup(IEnumerable<(string Path, UnityGuid Guid)> scenes)
	{
		paths = new(scenes.TryGetNonEnumeratedCount(out int count) ? count : 0, StringComparer.Ordinal);
		foreach ((string path, UnityGuid guid) in scenes)
		{
			string normalized = path.Replace('\\', '/');
			paths.TryAdd(normalized, guid);
			longestPath = Math.Max(longestPath, normalized.Length);
		}
	}

	internal UnityGuid Find(string buildSettingsPath)
	{
		ReadOnlySpan<char> path = buildSettingsPath.Replace('\\', '/');
		var lookup = paths.GetAlternateLookup<ReadOnlySpan<char>>();
		// Prefer the longest registered path. An Assets directory can also be inside a package.
		if (path.Length > longestPath)
		{
			path = path[^(longestPath + 1)..];
		}
		else if (lookup.TryGetValue(path, out UnityGuid exact))
		{
			return exact;
		}
		int slash;
		while ((slash = path.IndexOf('/')) >= 0)
		{
			path = path[(slash + 1)..];
			if (lookup.TryGetValue(path, out UnityGuid guid))
			{
				return guid;
			}
		}
		return default;
	}
}
