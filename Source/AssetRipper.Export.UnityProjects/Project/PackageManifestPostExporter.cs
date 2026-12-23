using AssetRipper.Export.Configuration;
using AssetRipper.Processing;

namespace AssetRipper.Export.UnityProjects.Project;

public class PackageManifestPostExporter : IPostExporter
{
	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		string packagesDirectory = fileSystem.Path.Join(settings.ProjectRootPath, "Packages");
		string path = fileSystem.Path.Join(packagesDirectory, "manifest.json");
		if (!PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, path, "the package manifest"))
		{
			return;
		}

		fileSystem.Directory.Create(packagesDirectory);
		AtomicExportFile.WriteAtomically(fileSystem, path, stream => CreateManifest(settings.Version).Save(stream));
	}

	protected virtual PackageManifest CreateManifest(UnityVersion version)
	{
		return PackageManifest.CreateDefault(version);
	}
}
