using AssetRipper.Assets;
using AssetRipper.Import.AssetCreation;

namespace AssetRipper.Export.UnityProjects.RawAssets;

internal class UnreadableObjectExporter : IAssetExporter
{
	public bool TryCreateCollection(IUnityObjectBase asset, [NotNullWhen(true)] out IExportCollection? exportCollection)
	{
		if (asset is UnreadableObject @object)
		{
			exportCollection = new UnreadableExportCollection(this, @object);
			return true;
		}
		else
		{
			exportCollection = null;
			return false;
		}
	}

	public bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
	{
		fileSystem.File.WriteAllBytes(path, ((UnreadableObject)asset).RawData);
		return true;
	}

	public void Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem, Action<IExportContainer, IUnityObjectBase, string, FileSystem>? callback)
	{
		if (Export(container, asset, path, fileSystem))
		{
			callback?.Invoke(container, asset, path, fileSystem);
		}
	}

	public bool Export(IExportContainer container, IEnumerable<IUnityObjectBase> assets, string path, FileSystem fileSystem)
	{
		using IEnumerator<IUnityObjectBase> enumerator = assets.GetEnumerator();
		if (!enumerator.MoveNext())
		{
			return true;
		}
		IUnityObjectBase asset = enumerator.Current;
		if (enumerator.MoveNext())
		{
			return false;
		}
		return Export(container, asset, path, fileSystem);
	}

	public void Export(IExportContainer container, IEnumerable<IUnityObjectBase> assets, string path, FileSystem fileSystem, Action<IExportContainer, IUnityObjectBase, string, FileSystem>? callback)
	{
		using IEnumerator<IUnityObjectBase> enumerator = assets.GetEnumerator();
		if (!enumerator.MoveNext())
		{
			return;
		}
		IUnityObjectBase asset = enumerator.Current;
		if (enumerator.MoveNext())
		{
			throw new NotSupportedException("Raw object export supports only one asset per output file.");
		}
		Export(container, asset, path, fileSystem, callback);
	}

	public AssetType ToExportType(IUnityObjectBase asset)
	{
		return AssetType.Meta;
	}

	public bool ToUnknownExportType(Type type, out AssetType assetType)
	{
		assetType = AssetType.Meta;
		return true;
	}
}
