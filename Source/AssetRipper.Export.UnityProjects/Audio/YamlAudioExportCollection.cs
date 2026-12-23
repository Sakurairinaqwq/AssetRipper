using AssetRipper.Assets;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated.Classes.ClassID_83;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.StreamedResource;

namespace AssetRipper.Export.UnityProjects.Audio;

public sealed class YamlAudioExportCollection : AssetExportCollection<IAudioClip>
{
	private string? pendingTemporarySidecarPath;
	private string? pendingSidecarPath;

	public YamlAudioExportCollection(IAssetExporter assetExporter, IAudioClip asset) : base(assetExporter, asset)
	{
	}

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		try
		{
			return base.Export(container, projectDirectory, fileSystem);
		}
		finally
		{
			AtomicExportFile.TryDelete(fileSystem, pendingTemporarySidecarPath);
			pendingTemporarySidecarPath = null;
			pendingSidecarPath = null;
		}
	}

	protected override IEnumerable<string> GetAdditionalOutputPaths(string filePath)
	{
		yield return $"{filePath}.resS";
	}

	protected override void CommitAdditionalOutputs(IExportContainer container, string filePath, string projectDirectory, FileSystem fileSystem)
	{
		if (pendingTemporarySidecarPath is { } temporaryPath && pendingSidecarPath is { } sidecarPath)
		{
			fileSystem.File.Move(temporaryPath, sidecarPath, overwrite: true);
		}
	}

	protected override bool ExportInner(IExportContainer container, string filePath, string dirPath, FileSystem fileSystem)
	{
		IStreamedResource? resource = Asset.Resource;
		if (resource is null)
		{
			return base.ExportInner(container, filePath, dirPath, fileSystem);
		}

		string resPath = filePath + ".resS";
		if (fileSystem.Directory.HasReparsePointInPath(fileSystem.Path.GetFullPath(dirPath), resPath))
		{
			Logger.Warning(LogCategory.Export, $"Audio clip '{Asset.GetBestName()}' has a reparse point in its resource output path. Skipping");
			return false;
		}

		Utf8String originalSource = resource.Source;
		ulong originalOffset = resource.Offset;
		ulong originalSize = resource.Size;
		string? temporaryResPath = null;
		try
		{
			if (resource.IsSet() && resource.CheckIntegrity(Asset.Collection))
			{
				temporaryResPath = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, resPath);
				pendingTemporarySidecarPath = temporaryResPath;
				pendingSidecarPath = resPath;
				using (Stream output = fileSystem.File.Create(temporaryResPath))
				{
					if (!resource.TryCopyContentTo(Asset.Collection, output))
					{
						return false;
					}
				}

				resource.Source = fileSystem.Path.GetRelativePath(dirPath, resPath);
				resource.Offset = 0;
			}
			else
			{
				resource.Source = Utf8String.Empty;
				resource.Offset = 0;
				resource.Size = 0;
			}

			if (!base.ExportInner(container, filePath, dirPath, fileSystem))
			{
				return false;
			}

			return true;
		}
		finally
		{
			resource.Source = originalSource;
			resource.Offset = originalOffset;
			resource.Size = originalSize;
		}
	}

	protected override string GetExportExtension(IUnityObjectBase asset) => "audioclip";
}
