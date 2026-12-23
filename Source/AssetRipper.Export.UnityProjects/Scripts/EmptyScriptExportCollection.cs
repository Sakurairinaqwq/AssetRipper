using AssetRipper.Export.UnityProjects.Scripts.AssemblyDefinitions;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated.Classes.ClassID_115;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.SerializationLogic;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using System.Diagnostics;

namespace AssetRipper.Export.UnityProjects.Scripts;

public sealed class EmptyScriptExportCollection : ScriptExportCollectionBase
{
	public EmptyScriptExportCollection(ScriptExporter assetExporter, IMonoScript firstScript) : base(assetExporter, firstScript)
	{
		Debug.Assert(!assetExporter.AssemblyManager.IsSet);

		// Find all scripts in the project
		foreach (IMonoScript assetScript in firstScript.Collection.Bundle.FetchAssetsInHierarchy().OfType<IMonoScript>())
		{
			UniqueScripts.TryAdd(MonoScriptInfo.From(assetScript), assetScript);
		}
	}

	private Dictionary<MonoScriptInfo, IMonoScript> UniqueScripts { get; } = new();

	public override string Name => nameof(EmptyScriptExportCollection);

	public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem)
	{
		Logger.Info(LogCategory.Export, "Exporting scripts...");

		string assetsDirectoryPath = fileSystem.Path.Join(projectDirectory, AssetsKeyword);

		Dictionary<string, AssemblyDefinitionDetails> assemblyDefinitionDetailsDictionary = new();
		Dictionary<string, string> assemblyFolderNames = CreateUniqueAssemblyFolderNames(UniqueScripts.Keys.Select(info => info.Assembly));
		Dictionary<MonoScriptInfo, ScriptExportPath> scriptPaths = CreateUniqueScriptPaths(UniqueScripts.Keys, assemblyFolderNames);
		Dictionary<MonoScriptInfo, RecoveredFieldLayout> recoveredFields = CreateRecoveredFields();

		foreach ((MonoScriptInfo info, IMonoScript script) in UniqueScripts)
		{
			if (info.IsInjected())
			{
				continue;
			}

			string assemblyFolderName = assemblyFolderNames[info.Assembly];
			ScriptExportPath exportPath = scriptPaths[info];
			string folderPath = fileSystem.Path.Join(assetsDirectoryPath, exportPath.FolderPath);
			string filePath = fileSystem.Path.Join(folderPath, exportPath.FileName);
			RecoveredFieldLayout layout = recoveredFields.TryGetValue(info, out RecoveredFieldLayout recovered)
				? recovered
				: new RecoveredFieldLayout([], []);
			ExportScriptIfMissing(container, script, filePath, EmptyScript.GetContent(info, layout), fileSystem, projectDirectory);
			string assemblyName = info.Assembly;
			if (!assemblyDefinitionDetailsDictionary.ContainsKey(assemblyName))
			{
				string assemblyDirectoryPath = fileSystem.Path.Join(assetsDirectoryPath, GetScriptsFolderName(assemblyName), assemblyFolderName);
				AssemblyDefinitionDetails details = new AssemblyDefinitionDetails(assemblyName, assemblyDirectoryPath);
				assemblyDefinitionDetailsDictionary.Add(assemblyName, details);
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

	private Dictionary<MonoScriptInfo, RecoveredFieldLayout> CreateRecoveredFields()
	{
		Dictionary<MonoScriptInfo, List<SerializableType.Field[]>> layoutsByScript = new();
		foreach (IMonoBehaviour monoBehaviour in FirstScript.Collection.Bundle.FetchAssetsInHierarchy().OfType<IMonoBehaviour>())
		{
			if (monoBehaviour.ScriptP is not { } script
				|| monoBehaviour.Structure is not SerializableStructure structure
				|| structure.Type.Fields.Count == 0)
			{
				continue;
			}

			MonoScriptInfo info = MonoScriptInfo.From(script);
			if (!UniqueScripts.ContainsKey(info))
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
}
