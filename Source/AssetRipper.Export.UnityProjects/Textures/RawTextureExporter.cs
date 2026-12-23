using AssetRipper.Assets;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Export.UnityProjects.Textures;

internal class RawTextureExporter : BinaryAssetExporter
{
	public override bool TryCreateCollection(IUnityObjectBase asset, [NotNullWhen(true)] out IExportCollection? exportCollection)
	{
		if (asset is ITexture2D texture)
		{
			exportCollection = new RawTextureExportCollection(this, texture);
			return true;
		}
		else
		{
			exportCollection = null;
			return false;
		}
	}

	public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
	{
		ITexture2D texture = (ITexture2D)asset;
		string temporaryPath = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, path);
		bool committed = false;
		try
		{
			using (Stream output = fileSystem.File.Create(temporaryPath))
			{
				if (!texture.TryCopyImageDataTo(output))
				{
					return false;
				}
			}

			fileSystem.File.Move(temporaryPath, path, overwrite: true);
			committed = true;
			return true;
		}
		finally
		{
			if (!committed)
			{
				AtomicExportFile.TryDelete(fileSystem, temporaryPath);
			}
		}
	}
}
