using AssetRipper.Assets;
using AssetRipper.Export.Modules.Audio;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated.Classes.ClassID_83;

namespace AssetRipper.Export.UnityProjects.Audio;

public sealed class AudioClipExportCollection : AudioExportCollection
{
	private readonly bool preferWav;
	private byte[]? preparedData;
	private string? fileExtension;
	private string? preparationMessage;
	private bool preparationAttempted;

	public AudioClipExportCollection(AudioClipExporter assetExporter, IAudioClip asset, bool preferWav) : base(assetExporter, asset)
	{
		this.preferWav = preferWav;
	}

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		try
		{
			return base.Export(container, projectDirectory, fileSystem);
		}
		finally
		{
			preparedData = null;
			fileExtension = null;
			preparationMessage = null;
			preparationAttempted = false;
		}
	}

	protected override bool ExportInner(IExportContainer container, string filePath, string dirPath, FileSystem fileSystem)
	{
		if (!TryPrepareAudioData())
		{
			Logger.Error(LogCategory.Export, preparationMessage ?? "Audio data preparation failed.");
			return false;
		}

		fileSystem.File.WriteAllBytes(filePath, preparedData!);
		return true;
	}

	private bool TryPrepareAudioData()
	{
		if (preparationAttempted)
		{
			return preparedData is not null;
		}

		preparationAttempted = true;
		if (!AudioClipDecoder.TryDecode(Asset, out byte[]? decodedData, out string? decodedExtension, out preparationMessage))
		{
			return false;
		}

		if (preferWav && decodedExtension is "ogg")
		{
			byte[] wavData = AudioConverter.OggToWav(decodedData);
			if (wavData.Length > 0)
			{
				decodedData = wavData;
				decodedExtension = "wav";
			}
		}

		preparedData = decodedData;
		fileExtension = decodedExtension;
		return true;
	}

	protected override string GetExportExtension(IUnityObjectBase asset)
	{
		return TryPrepareAudioData() ? fileExtension! : "audioClip";
	}
}
