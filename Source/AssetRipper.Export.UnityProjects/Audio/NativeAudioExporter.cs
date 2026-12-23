using AssetRipper.Assets;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated.Classes.ClassID_83;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Export.UnityProjects.Audio;

public class NativeAudioExporter : BinaryAssetExporter
{
	public override bool TryCreateCollection(IUnityObjectBase asset, [NotNullWhen(true)] out IExportCollection? exportCollection)
	{
		if (asset is IAudioClip clip)
		{
			exportCollection = new NativeAudioExportCollection(this, clip);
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
		IAudioClip audioClip = (IAudioClip)asset;

		if (audioClip.Has_AudioData() && audioClip.AudioData.Length > 0)
		{
			byte[] audioData = audioClip.AudioData;
			AtomicExportFile.WriteAtomically(fileSystem, path, output => output.Write(audioData));
			return true;
		}

		if (audioClip.Has_Resource() && audioClip.Resource is { } resource
			&& resource.IsSet() && resource.CheckIntegrity(audioClip.Collection))
		{
			AtomicExportFile.WriteAtomically(fileSystem, path, output =>
			{
				if (!resource.TryCopyContentTo(audioClip.Collection, output))
				{
					throw new IOException($"Could not copy audio data for '{audioClip.GetBestName()}'.");
				}
			});
			return true;
		}

		Logger.Log(LogType.Warning, LogCategory.Export, $"Can't export '{audioClip.GetBestName()}' because no valid data was found");
		return false;
	}
}
