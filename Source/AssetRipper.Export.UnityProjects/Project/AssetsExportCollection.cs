using AssetRipper.Assets;
using AssetRipper.Assets.Collections;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// A collection of assets that are exported together.
/// </summary>
/// <typeparam name="T">The type of <see cref="AssetExportCollection{T}.Asset"/>.</typeparam>
public abstract class AssetsExportCollection<T> : AssetExportCollection<T> where T : IUnityObjectBase
{
	public AssetsExportCollection(IAssetExporter assetExporter, T asset) : base(assetExporter, asset)
	{
		m_file = asset.Collection;
	}

	public override bool Contains(IUnityObjectBase asset)
	{
		return base.Contains(asset) || m_exportIDs.ContainsKey(asset);
	}

	public override long GetExportID(IExportContainer container, IUnityObjectBase asset)
	{
		if (asset.AssetInfo == Asset.AssetInfo)
		{
			return base.GetExportID(container, asset);
		}
		return m_exportIDs[asset];
	}

	protected override bool ExportInner(IExportContainer container, string filePath, string dirPath, FileSystem fileSystem)
	{
		return AssetExporter.Export(container, ExportableAssets, filePath, fileSystem);
	}

	public override IEnumerable<IUnityObjectBase> Assets
	{
		get
		{
			foreach (IUnityObjectBase asset in base.Assets)
			{
				m_file = asset.Collection;
				yield return asset;
			}
			foreach ((IUnityObjectBase asset, long _) in m_exportIDs)
			{
				m_file = asset.Collection;
				yield return asset;
			}
		}
	}

	protected virtual long GenerateExportID(IUnityObjectBase asset)
	{
		m_usedIds ??= [0, ExportIdHandler.GetMainExportID(Asset)];
		long id = ExportIdHandler.GetPseudoRandomExportId(asset, m_exportIDs.Count);
		return m_usedIds.Add(id) ? id : ExportIdHandler.ReserveNextId(asset, m_usedIds, ref m_fallbackSeed);
	}

	/// <summary>
	/// Add an asset to this export collection.
	/// </summary>
	/// <param name="asset">The asset to be added to this export collection.</param>
	/// <returns><see langword="true"/> if the <paramref name="asset"/> is added to the <see cref="AssetExportCollection{T}"/> object; <see langword="false"/> if the <paramref name="asset"/> is already present.</returns>
	protected bool AddAsset(IUnityObjectBase? asset)
	{
		if (asset is null || asset == (IUnityObjectBase)Asset || m_exportIDs.ContainsKey(asset))
		{
			return false;
		}

		m_exportIDs.Add(asset, GenerateExportID(asset));
		return true;
	}

	protected void AddAssets(IEnumerable<IUnityObjectBase?> assets)
	{
		foreach (IUnityObjectBase? asset in assets)
		{
			AddAsset(asset);
		}
	}

	public override AssetCollection File => m_file;
	protected AssetCollection m_file;

	/// <summary>
	/// A one-to-one dictionary of export id's
	/// </summary>
	private readonly Dictionary<IUnityObjectBase, long> m_exportIDs = new();
	private HashSet<long>? m_usedIds;
	private int m_fallbackSeed;
}
