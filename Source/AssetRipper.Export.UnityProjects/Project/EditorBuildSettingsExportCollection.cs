using AssetRipper.SourceGenerated.Classes.ClassID_1045;
using AssetRipper.Processing.Scenes;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.Scene;

namespace AssetRipper.Export.UnityProjects.Project;

public sealed class EditorBuildSettingsExportCollection : ManagerExportCollection
{
	public EditorBuildSettingsExportCollection(IAssetExporter assetExporter, IEditorBuildSettings asset) : base(assetExporter, asset)
	{
	}

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		ResolveScenes((IEditorBuildSettings)Asset, container);
		return base.Export(container, projectDirectory, fileSystem);
	}

	private static void ResolveScenes(IEditorBuildSettings editorBuildSettings, IExportContainer container)
	{
		foreach (IScene scene in editorBuildSettings.Scenes)
		{
			if (!SceneHelpers.TryGetScenePath(scene.Path.String, out string? scenePath))
			{
				continue;
			}

			UnityGuid guid = container.ScenePathToGUID(scenePath);
			if (guid.IsZero)
			{
				continue;
			}
			scene.Path = scenePath + ".unity";
			if (scene.Has_Guid())
			{
				scene.Guid.CopyValues(guid);
			}
		}
	}
}
