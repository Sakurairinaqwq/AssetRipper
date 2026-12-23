using AssetRipper.Assets;

namespace AssetRipper.Export.PrimaryContent;

public class SingleExportCollection<T> : ExportCollectionBase where T : IUnityObjectBase
{
	public SingleExportCollection(IContentExtractor contentExtractor, T asset)
	{
		ContentExtractor = contentExtractor ?? throw new ArgumentNullException(nameof(contentExtractor));
		Asset = asset ?? throw new ArgumentNullException(nameof(asset));
	}

	public override bool Export(string projectDirectory, FileSystem fileSystem)
	{
		string projectRoot = fileSystem.Path.GetFullPath(projectDirectory);
		string subPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(projectRoot, FileSystem.FixInvalidPathCharacters(Asset.GetBestDirectory())));
		if (!IsPathWithinDirectory(fileSystem, projectRoot, subPath))
		{
			string safeClassName = FileSystem.FixInvalidFileNameCharacters(Asset.ClassName)
				.Replace('/', '_')
				.Replace('\\', '_');
			subPath = fileSystem.Path.GetFullPath(fileSystem.Path.Join(projectRoot, "Assets", safeClassName));
		}
		if (!IsPathWithinDirectory(fileSystem, projectRoot, subPath)
			|| fileSystem.Directory.HasReparsePointInPath(projectRoot, subPath))
		{
			return false;
		}
		string fileName = GetUniqueFileName(Asset, subPath, fileSystem);

		string filePath = fileSystem.Path.Join(subPath, fileName);
		if (fileSystem.Directory.HasReparsePointInPath(projectRoot, filePath)
			|| fileSystem.Directory.HasReparsePointInPath(projectRoot, $"{filePath}.meta"))
		{
			return false;
		}

		fileSystem.Directory.Create(subPath);
		return ExportInner(filePath, projectRoot, fileSystem);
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

	/// <summary>
	/// 
	/// </summary>
	/// <param name="container"></param>
	/// <param name="filePath">The full path to the exported asset destination</param>
	/// <param name="dirPath">The full path to the project export directory</param>
	/// <returns>True if export was successful, false otherwise</returns>
	protected virtual bool ExportInner(string filePath, string dirPath, FileSystem fileSystem)
	{
		return ContentExtractor.Export(Asset, filePath, fileSystem);
	}

	public override IContentExtractor ContentExtractor { get; }
	public override IEnumerable<IUnityObjectBase> Assets
	{
		get { yield return Asset; }
	}
	public override string Name => Asset.GetBestName();
	public T Asset { get; }
}
