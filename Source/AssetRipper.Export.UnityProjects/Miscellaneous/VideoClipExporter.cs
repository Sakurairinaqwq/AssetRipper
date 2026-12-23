using AssetRipper.Assets;
using AssetRipper.SourceGenerated.Classes.ClassID_329;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Export.UnityProjects.Miscellaneous;

public sealed class VideoClipExporter : BinaryAssetExporter
{
	public override bool TryCreateCollection(IUnityObjectBase asset, [NotNullWhen(true)] out IExportCollection? exportCollection)
	{
		if (asset is IVideoClip clip && clip.ExternalResources.IsSet() && clip.ExternalResources.CheckIntegrity(clip.Collection))
		{
			exportCollection = new VideoClipExportCollection(this, clip);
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
		IVideoClip clip = (IVideoClip)asset;
		if (clip.ExternalResources.IsSet() && clip.ExternalResources.CheckIntegrity(clip.Collection))
		{
			string temporaryPath = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, path);
			bool committed = false;
			try
			{
				using (Stream output = fileSystem.File.Create(temporaryPath))
				{
					if (!clip.ExternalResources.TryCopyContentTo(clip.Collection, output))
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
		else
		{
			return false;
		}
	}
}
