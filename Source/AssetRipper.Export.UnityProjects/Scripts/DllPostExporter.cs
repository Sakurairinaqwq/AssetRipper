using AsmResolver.DotNet;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Processing;

namespace AssetRipper.Export.UnityProjects.Scripts;

public class DllPostExporter : IPostExporter
{
	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		Logger.Info(LogCategory.Export, "Saving game assemblies...");
		IAssemblyManager assemblyManager = gameData.AssemblyManager;
		AssemblyDefinition[] assemblies = assemblyManager.GetAssemblies().ToArray();
		if (assemblies.Length != 0)
		{
			string outputDirectory = fileSystem.Path.Join(settings.AuxiliaryFilesPath, "GameAssemblies");
			if (!PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, outputDirectory, "the game assemblies directory"))
			{
				return;
			}

			fileSystem.Directory.Create(outputDirectory);
			foreach (AssemblyDefinition assembly in assemblies)
			{
				string assemblyName = assembly.Name?.ToString() ?? string.Empty;
				string fileName = ScriptExportCollectionBase.GetUniqueAssemblyFileName(fileSystem, outputDirectory, assemblyName);
				string filepath = fileSystem.Path.Join(outputDirectory, fileName);
				if (!PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, filepath, "a game assembly"))
				{
					continue;
				}

				assemblyManager.SaveAssembly(assembly, filepath, fileSystem);
			}
		}
	}
}
