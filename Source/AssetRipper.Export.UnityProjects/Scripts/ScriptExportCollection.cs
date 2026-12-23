using AsmResolver.DotNet;
using AssetRipper.SerializationLogic;
using AssetRipper.Export.UnityProjects.Scripts.AssemblyDefinitions;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.SourceGenerated.Classes.ClassID_1050;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Classes.ClassID_115;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.PlatformSettingsData_Plugin;
using System.Diagnostics;

namespace AssetRipper.Export.UnityProjects.Scripts;

public sealed class ScriptExportCollection : ScriptExportCollectionBase
{
	public ScriptExportCollection(ScriptExporter assetExporter, IMonoScript firstScript) : base(assetExporter, firstScript)
	{
		Debug.Assert(assetExporter.AssemblyManager.IsSet);

		// find copies in whole project and skip them
		Dictionary<MonoScriptInfo, IMonoScript> uniqueDictionary = new();
		foreach (IMonoScript assetScript in firstScript.Collection.Bundle.FetchAssetsInHierarchy().OfType<IMonoScript>())
		{
			MonoScriptInfo info = MonoScriptInfo.From(assetScript);
			if (uniqueDictionary.TryAdd(info, assetScript))
			{
				if (ShouldExport(assetScript))
				{
					m_export.Add(assetScript);
				}
			}
		}
	}

	private bool ShouldExport(IMonoScript script)
	{
		if (AssetExporter.GetExportType(script) is AssemblyExportType.Decompile)
		{
			return script.IsScriptPresents(AssetExporter.AssemblyManager);
		}
		else
		{
			return false;
		}
	}

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		Logger.Info(LogCategory.Export, "Exporting scripts...");

		string assetsDirectoryPath = fileSystem.Path.Join(projectDirectory, AssetsKeyword);

		Dictionary<string, AssemblyDefinitionDetails> assemblyDefinitionDetailsDictionary = new();
		Dictionary<MonoScriptInfo, RecoveredFieldLayout> recoveredFields = CreateRecoveredFields();

		string pluginsFolder = fileSystem.Path.Join(assetsDirectoryPath, "Plugins");
		AssemblyDefinition[] assemblies = AssetExporter.AssemblyManager.GetAssemblies().ToArray();
		Dictionary<string, string> assemblyFolderNames = CreateUniqueAssemblyFolderNames(
			assemblies
				.Select(assembly => assembly.Name!.ToString())
				.Concat(m_export.Select(script => script.GetAssemblyNameFixed())));
		HashSet<string> usedAssemblyFolderNames = new(assemblyFolderNames.Values, StringComparer.OrdinalIgnoreCase);
		Dictionary<MonoScriptInfo, ScriptExportPath> scriptPaths = CreateUniqueScriptPaths(m_export.Select(MonoScriptInfo.From), assemblyFolderNames);

		foreach (AssemblyDefinition assembly in assemblies)
		{
			string assemblyName = assembly.Name!;
			AssemblyExportType exportType = AssetExporter.GetExportType(assemblyName);

			if (exportType is AssemblyExportType.Decompile)
			{
				Logger.Info(LogCategory.Export, $"Decompiling {assemblyName}");
				string assemblyFolderName = GetOrCreateAssemblyFolderName(assemblyName, assemblyFolderNames, usedAssemblyFolderNames);
				string outputDirectory = fileSystem.Path.Join(assetsDirectoryPath, GetScriptsFolderName(assemblyName), assemblyFolderName);
				if (fileSystem.Directory.HasReparsePointInPath(projectDirectory, outputDirectory))
				{
					Logger.Warning(LogCategory.Export, $"Assembly output directory '{outputDirectory}' has a reparse point. Skipping");
					continue;
				}
				fileSystem.Directory.Create(outputDirectory);
				AssetExporter.Decompiler.DecompileWholeProject(assembly, outputDirectory, fileSystem, projectDirectory);

				assemblyDefinitionDetailsDictionary.TryAdd(assemblyName, new AssemblyDefinitionDetails(assembly, outputDirectory));
			}
			else if (exportType is AssemblyExportType.Save)
			{
				Logger.Info(LogCategory.Export, $"Saving {assemblyName}");
				if (fileSystem.Directory.HasReparsePointInPath(projectDirectory, pluginsFolder))
				{
					Logger.Warning(LogCategory.Export, $"Assembly output directory '{pluginsFolder}' has a reparse point. Skipping");
					continue;
				}
				fileSystem.Directory.Create(pluginsFolder);
				string assemblyFolderName = GetOrCreateAssemblyFolderName(assemblyName, assemblyFolderNames, usedAssemblyFolderNames);
				string fileName = GetAssemblyFileName(fileSystem, projectDirectory, pluginsFolder, assemblyFolderName, assemblyName);
				string outputPath = fileSystem.Path.Join(pluginsFolder, fileName);
				if (!IsSafeOutputPath(fileSystem, projectDirectory, outputPath))
				{
					Logger.Warning(LogCategory.Export, $"Assembly output '{outputPath}' has a reparse point. Skipping");
					continue;
				}
				AssetExporter.AssemblyManager.SaveAssembly(assembly, outputPath, fileSystem);
				OnAssemblyExported(container, outputPath, assemblyName, fileSystem);
			}
		}

		foreach (IMonoScript asset in m_export)
		{
			MonoScriptInfo info = MonoScriptInfo.From(asset);
			string assemblyName = info.Assembly;
			string assemblyFolderName = GetOrCreateAssemblyFolderName(assemblyName, assemblyFolderNames, usedAssemblyFolderNames);
			ScriptExportPath exportPath = scriptPaths[info];
			string folderPath = fileSystem.Path.Join(assetsDirectoryPath, exportPath.FolderPath);
			string filePath = fileSystem.Path.Join(folderPath, exportPath.FileName);
			bool createdContent = ExportScriptIfMissing(container, asset, filePath, GetFallbackScriptContent(asset, recoveredFields), fileSystem, projectDirectory);
			if (createdContent)
			{
				if (!assemblyDefinitionDetailsDictionary.ContainsKey(assemblyName))
				{
					string assemblyDirectoryPath = fileSystem.Path.Join(assetsDirectoryPath, GetScriptsFolderName(assemblyName), assemblyFolderName);
					AssemblyDefinitionDetails details = new AssemblyDefinitionDetails(assemblyName, assemblyDirectoryPath);
					assemblyDefinitionDetailsDictionary.Add(assemblyName, details);
				}
			}
		}

		// assembly definitions were added in 2017.3
		//     see: https://blog.unity.com/technology/unity-2017-3b-feature-preview-assembly-definition-files-and-transform-tool
		if (assemblyDefinitionDetailsDictionary.Count > 0 && container.ExportVersion.GreaterThanOrEquals(2017, 3))
		{
			foreach (AssemblyDefinitionDetails details in assemblyDefinitionDetailsDictionary.Values)
			{
				// exclude predefined assemblies like Assembly-CSharp.dll
				//    see: https://docs.unity3d.com/2017.3/Documentation/Manual/ScriptCompilationAssemblyDefinitionFiles.html
				if (!ReferenceAssemblies.IsPredefinedAssembly(details.AssemblyName))
				{
					AssemblyDefinitionExporter.Export(details, fileSystem, AssetExporter.ReferenceAssemblyDictionary);
				}
			}
		}

		return true;
	}

	internal static string GetFallbackScriptContent(IMonoScript script, IReadOnlyDictionary<MonoScriptInfo, RecoveredFieldLayout> recoveredFields)
	{
		MonoScriptInfo info = MonoScriptInfo.From(script);
		return EmptyScript.GetContent(info, recoveredFields.TryGetValue(info, out RecoveredFieldLayout layout)
			? layout
			: new RecoveredFieldLayout([], []));
	}

	private Dictionary<MonoScriptInfo, RecoveredFieldLayout> CreateRecoveredFields()
	{
		Dictionary<MonoScriptInfo, List<SerializableType.Field[]>> layoutsByScript = new();
		HashSet<MonoScriptInfo> exportedScripts = m_export.Select(MonoScriptInfo.From).ToHashSet();
		foreach (IMonoBehaviour monoBehaviour in FirstScript.Collection.Bundle.FetchAssetsInHierarchy().OfType<IMonoBehaviour>())
		{
			if (monoBehaviour.ScriptP is not { } script)
			{
				continue;
			}

			SerializableStructure? structure = monoBehaviour.LoadStructure();
			if (structure is null || structure.Type.Fields.Count == 0)
			{
				continue;
			}

			MonoScriptInfo info = MonoScriptInfo.From(script);
			if (!exportedScripts.Contains(info))
			{
				continue;
			}

			if (!layoutsByScript.TryGetValue(info, out List<SerializableType.Field[]>? scriptLayouts))
			{
				scriptLayouts = new List<SerializableType.Field[]>();
				layoutsByScript.Add(info, scriptLayouts);
			}
			scriptLayouts.Add(structure.Type.Fields.ToArray());
		}

		return layoutsByScript.ToDictionary(
			pair => pair.Key,
			pair => RecoveredScriptFields.MergeLayouts(pair.Value));
	}

	private void OnAssemblyExported(IExportContainer container, string path, string assemblyName, FileSystem fileSystem)
	{
		UnityGuid guid = ScriptHashing.CalculateAssemblyGuid(assemblyName);
		IPluginImporter importer = PluginImporter.Create(Assets.First().Collection, container.ExportVersion);
		if (importer.HasPlatformData())
		{
			PlatformSettingsData_Plugin anyPlatformSettings = importer.AddPlatformSettings("Any", Utf8String.Empty);
			anyPlatformSettings.Enabled = true;

			PlatformSettingsData_Plugin editorPlatformSettings = importer.AddPlatformSettings("Editor", "Editor");
			editorPlatformSettings.Enabled = false;
			editorPlatformSettings.Settings.Add("DefaultValueInitialized", "true");
		}

		Meta meta = new Meta(guid, importer);
		ExportMeta(container, meta, path, fileSystem);

	}

	public override string Name => nameof(ScriptExportCollection);

	private readonly List<IMonoScript> m_export = new();
}
