using AsmResolver.DotNet;
using AssetRipper.Assets;
using AssetRipper.Export.Scripts;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.SourceGenerated.Classes.ClassID_115;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp;
using ICSharpCode.Decompiler.CSharp.ProjectDecompiler;
using System.Xml;

namespace AssetRipper.Export.PrimaryContent.Scripts;

public sealed class ScriptExportCollection : ExportCollectionBase
{
	public ScriptExportCollection(ScriptContentExtractor contentExtractor, LanguageVersion languageVersion = LanguageVersion.Latest)
	{
		ContentExtractor = contentExtractor;
		LanguageVersion = languageVersion;
	}

	public override ScriptContentExtractor ContentExtractor { get; }

	public LanguageVersion LanguageVersion { get; }

	public override IEnumerable<IUnityObjectBase> Assets => [];

	public override string Name => nameof(ScriptExportCollection);

	public override bool Contains(IUnityObjectBase asset) => asset is IMonoScript;

	public override bool Export(string projectDirectory, FileSystem fileSystem)
	{
		IAssemblyManager assemblyManager = ContentExtractor.AssemblyManager;
		ILSpyAssemblyResolver assemblyResolver = new(assemblyManager);
		AssemblyDefinition[] assemblies = assemblyManager.GetAssemblies().ToArray();
		string[] identities = assemblies.Select(assembly => assembly.Name?.ToString() ?? throw new InvalidOperationException("Assembly name is null")).ToArray();
		IDisposable assemblyPathMapScope = AssemblyPathMap.Configure(identities);

		try
		{
			string assemblyDirectory = fileSystem.Path.Join(projectDirectory, "Assemblies");
			fileSystem.Directory.Create(assemblyDirectory);

			//Export assemblies
			foreach (AssemblyDefinition assembly in assemblies)
			{
				string assemblyName = assembly.Name?.ToString() ?? throw new InvalidOperationException("Assembly name is null");
				Stream sourceStream = assemblyManager.GetStreamForAssembly(assembly);
				sourceStream.Position = 0;
				try
				{
					string assemblyPath = fileSystem.Path.Join(assemblyDirectory, $"{AssemblyPathMap.GetPathSegment(assemblyName)}.dll");
					using Stream fileStream = fileSystem.File.Create(assemblyPath);
					sourceStream.CopyTo(fileStream);
				}
				finally
				{
					sourceStream.Position = 0;
				}
			}

			//Decompile scripts
			string scriptDirectory = fileSystem.Path.Join(projectDirectory, "Scripts");
			fileSystem.Directory.Create(scriptDirectory);
			List<(string Identity, string Segment)> assemblyNames = [];
			foreach (AssemblyDefinition assembly in assemblies)
			{
				string assemblyName = assembly.Name?.ToString() ?? throw new InvalidOperationException("Assembly name is null");
				string assemblySegment = AssemblyPathMap.GetPathSegment(assemblyName);
				Logger.Info(LogCategory.Export, $"Decompiling assembly {assemblyName}...");
				string outputDirectory = fileSystem.Path.Join(scriptDirectory, assemblySegment);
				fileSystem.Directory.Create(outputDirectory);

				DecompilerSettings settings = new();
				settings.SetLanguageVersion(LanguageVersion);
				settings.AlwaysShowEnumMemberValues = true;
				settings.ShowXmlDocumentation = true;
				settings.UseNestedDirectoriesForNamespaces = true;

				if (assemblyName is "mscorlib")
				{
					// Disable tuple types for mscorlib to avoid compilation issues.
					settings.TupleTypes = false;
				}

				string projectFilePath = fileSystem.Path.Join(outputDirectory, assemblySegment + ".csproj");
				bool projectExported = TryDecompileProject(
					() =>
					{
						ILSpyWholeProjectDecompiler decompiler = new SafeProjectDecompiler(settings, assemblyResolver, ProjectFileWriter.Instance, fileSystem, outputDirectory, assemblySegment, projectDirectory);
						decompiler.DecompileProjectSafe(assemblyResolver.Resolve(assembly), outputDirectory);
					},
					() => fileSystem.File.Exists(projectFilePath),
					exception => Logger.Error(exception));
				if (projectExported)
				{
					assemblyNames.Add((assemblyName, assemblySegment));
				}
				else
				{
					Logger.Warning(LogCategory.Export, $"Assembly '{assemblyName}' was not added to Scripts.slnx because its project file was not produced.");
				}
			}

			WriteSolution(scriptDirectory, assemblyNames, fileSystem);
		}
		finally
		{
			assemblyPathMapScope.Dispose();
		}

		return true;
	}

	internal static bool TryDecompileProject(Action decompile, Func<bool> projectFileExists, Action<Exception> logException)
	{
		try
		{
			decompile();
			return projectFileExists();
		}
		catch (Exception exception)
		{
			logException(exception);
			return false;
		}
	}

	internal static void WriteSolution(string scriptDirectory, IEnumerable<(string Identity, string Segment)> projects, FileSystem fileSystem)
	{
		string solutionPath = fileSystem.Path.Join(scriptDirectory, "Scripts.slnx");
		using Stream stream = fileSystem.File.Create(solutionPath);
		using StreamWriter streamWriter = new(stream)
		{
			NewLine = "\n",
			AutoFlush = true
		};
		using XmlTextWriter xmlWriter = new(streamWriter)
		{
			Formatting = Formatting.Indented
		};

		xmlWriter.WriteStartElement("Solution");
		foreach ((string _, string segment) in projects.OrderBy(project => project.Identity, StringComparer.Ordinal))
		{
			xmlWriter.WriteStartElement("Project");
			xmlWriter.WriteAttributeString("Path", fileSystem.Path.Join(segment, segment + ".csproj"));
			xmlWriter.WriteEndElement();
		}
		xmlWriter.WriteEndElement();
	}

	private sealed class SafeProjectDecompiler(
		DecompilerSettings settings,
		ILSpyAssemblyResolver assemblyResolver,
		IProjectFileWriter projectFileWriter,
		FileSystem fileSystem,
		string outputDirectory,
		string assemblySegment,
		string projectDirectory)
		: ILSpyWholeProjectDecompiler(settings, assemblyResolver, projectFileWriter, fileSystem, outputDirectory, projectDirectory)
	{
		protected override void CreateDirectory(string path) => base.CreateDirectory(GetSafePath(path));

		protected override TextWriter CreateFile(string path) => base.CreateFile(GetSafePath(path));

		private string GetSafePath(string path)
		{
			if (FileSystem.Path.GetExtension(path).Equals(".csproj", StringComparison.OrdinalIgnoreCase))
			{
				return FileSystem.Path.Join(OutputDirectory, assemblySegment + ".csproj");
			}

			string root = OutputDirectory.Replace('\\', '/').TrimEnd('/');
			string fullPath = FileSystem.Path.GetFullPath(path).Replace('\\', '/');
			if (fullPath.Equals(root, StringComparison.OrdinalIgnoreCase) || fullPath.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase)) return path;
			string fileName = FileSystem.Path.GetFileName(path);
			if (string.IsNullOrEmpty(fileName) || fileName is "." or "..") fileName = "Recovered";
			return FileSystem.Path.Join(OutputDirectory, FileSystem.FixInvalidFileNameCharacters(fileName));
		}
	}
}
