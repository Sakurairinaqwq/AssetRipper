using AssetRipper.Export.UnityProjects.Scripts;
using AssetRipper.Export.UnityProjects;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using System.Text;
using TUnit.Core.Exceptions;

namespace AssetRipper.Tests;

public class ScriptExportPathTests
{
	[Test]
	[Arguments("..")]
	[Arguments(".")]
	[Arguments("../Outside")]
	[Arguments("..\\Outside")]
	[Arguments("CON")]
	public async Task ScriptPathSegmentsCannotEscapeOrUseReservedNames(string segment)
	{
		string sanitized = ScriptExportCollectionBase.FixExportPathSegment(segment);

		await Assert.That(string.IsNullOrWhiteSpace(sanitized)).IsFalse();
		await Assert.That(sanitized).IsNotEqualTo(".");
		await Assert.That(sanitized).IsNotEqualTo("..");
		await Assert.That(sanitized.Contains('/') || sanitized.Contains('\\')).IsFalse();
		await Assert.That(sanitized.EndsWith('.')).IsFalse();
	}

	[Test]
	public async Task ScriptExportPathRemainsInsideAssetsForMalformedNames()
	{
		TestScriptExportCollection.GetPath("..\\..\\Injected.dll", "Gameplay/../../Outside", "..\\..\\escape", out string folderPath, out string fileName);
		string assetsRoot = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "AssetRipperScriptExportPathTests", "Assets"));
		string fullPath = Path.GetFullPath(Path.Combine(assetsRoot, folderPath, fileName));
		string relativePath = Path.GetRelativePath(assetsRoot, fullPath);

		await Assert.That(Path.IsPathRooted(relativePath)).IsFalse();
		await Assert.That(relativePath == ".." || relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)).IsFalse();
		await Assert.That(fileName.Contains('/') || fileName.Contains('\\')).IsFalse();
	}

	[Test]
	public async Task EmptyScriptAssemblyFolderUsesThePrecomputedSafeName()
	{
		MonoScriptInfo script = new("GameplayController", "Gameplay", "Gameplay/../../Outside.dll");
		string assemblyFolder = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames([script.Assembly])[script.Assembly];

		ScriptExportCollectionBase.GetExportSubPath(script, assemblyFolder, out string folderPath, out string fileName);

		string[] pathSegments = folderPath.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
		await Assert.That(pathSegments).Contains(assemblyFolder);
		await Assert.That(pathSegments.Contains("Outside", StringComparer.Ordinal)).IsFalse();
		await Assert.That(fileName).IsEqualTo("GameplayController.cs");
	}

	[Test]
	public async Task AssemblyFoldersAreUniqueAfterSanitizationAndCaseFolding()
	{
		string[] assemblyNames = ["Game/Logic", "Game\\Logic", "Game_Logic", "game_logic"];
		Dictionary<string, string> first = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames(assemblyNames);
		Dictionary<string, string> reversed = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames(assemblyNames.Reverse());

		await Assert.That(first.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count()).IsEqualTo(assemblyNames.Length);
		foreach (string assemblyName in assemblyNames)
		{
			await Assert.That(first[assemblyName]).IsEqualTo(reversed[assemblyName]);
			await Assert.That(first[assemblyName].Contains('/') || first[assemblyName].Contains('\\')).IsFalse();
		}
	}

	[Test]
	public async Task LongAssemblyNamesProduceUniqueFileSystemSizedPathSegments()
	{
		string firstAssembly = new('界', 100);
		string secondAssembly = string.Concat(firstAssembly.AsSpan(0, firstAssembly.Length - 1), "界/");
		Dictionary<string, string> folderNames = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames([firstAssembly, secondAssembly]);

		await Assert.That(Encoding.UTF8.GetByteCount(folderNames[firstAssembly]) <= FileSystem.MaxFileNameLength).IsTrue();
		await Assert.That(Encoding.UTF8.GetByteCount(folderNames[secondAssembly]) <= FileSystem.MaxFileNameLength).IsTrue();
		await Assert.That(folderNames[firstAssembly]).IsNotEqualTo(folderNames[secondAssembly]);
	}

	[Test]
	public async Task SavedAssemblyPathsDoNotOverwriteExistingPlugins()
	{
		VirtualFileSystem fileSystem = new();
		const string directory = "/project/Assets/Plugins";
		fileSystem.Directory.Create(directory);
		fileSystem.File.WriteAllText($"{directory}/Game_Logic.dll", "existing plugin");

		string fileName = ScriptExportCollectionBase.GetUniqueAssemblyFileName(fileSystem, directory, "Game/Logic");

		await Assert.That(fileName).IsNotEqualTo("Game_Logic.dll");
		await Assert.That(fileName.Contains('/') || fileName.Contains('\\')).IsFalse();
		await Assert.That(fileSystem.File.ReadAllText($"{directory}/Game_Logic.dll")).IsEqualTo("existing plugin");
	}

	[Test]
	public async Task SavedAssemblyReusesOnlyItsOwnMetaGuid()
	{
		VirtualFileSystem fileSystem = new();
		const string directory = "/project/Assets/Plugins";
		fileSystem.Directory.Create(directory);
		fileSystem.File.WriteAllText($"{directory}/Game_Logic.dll", "other plugin");
		fileSystem.File.WriteAllText($"{directory}/Game_Logic.dll.meta", "guid: 00112233445566778899aabbccddeeff\n");
		string fileName = ScriptExportCollectionBase.GetAssemblyFileName(fileSystem, "/project", directory, "Game_Logic", "Game/Logic");
		fileSystem.File.WriteAllText($"{directory}/{fileName}", "exported plugin");
		fileSystem.File.WriteAllText($"{directory}/{fileName}.meta", $"guid: {ScriptHashing.CalculateAssemblyGuid("Game/Logic")}\n");

		string repeatedFileName = ScriptExportCollectionBase.GetAssemblyFileName(fileSystem, "/project", directory, "Game_Logic", "Game/Logic");

		await Assert.That(fileName).IsEqualTo("Game_Logic_0.dll");
		await Assert.That(repeatedFileName).IsEqualTo(fileName);
		await Assert.That(fileSystem.File.ReadAllText($"{directory}/Game_Logic.dll")).IsEqualTo("other plugin");
		await Assert.That(fileSystem.Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly)).Count().IsEqualTo(2);
	}

	[Test]
	public async Task LongSavedAssemblyNamesReuseTheTruncatedCandidate()
	{
		VirtualFileSystem fileSystem = new();
		const string directory = "/project/Assets/Plugins";
		fileSystem.Directory.Create(directory);
		string assemblyName = new('界', 100);
		string folderName = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames([assemblyName])[assemblyName];
		string oldFileName = ScriptExportCollectionBase.GetUniqueAssemblyFileName(fileSystem, directory, folderName);
		fileSystem.File.WriteAllText($"{directory}/{oldFileName}", "other plugin");
		fileSystem.File.WriteAllText($"{directory}/{oldFileName}.meta", "guid: 00112233445566778899aabbccddeeff\n");
		string firstFileName = ScriptExportCollectionBase.GetAssemblyFileName(fileSystem, "/project", directory, folderName, assemblyName);
		fileSystem.File.WriteAllText($"{directory}/{firstFileName}", "exported plugin");
		fileSystem.File.WriteAllText($"{directory}/{firstFileName}.meta", $"guid: {ScriptHashing.CalculateAssemblyGuid(assemblyName)}\n");

		string repeatedFileName = ScriptExportCollectionBase.GetAssemblyFileName(fileSystem, "/project", directory, folderName, assemblyName);

		await Assert.That(firstFileName).IsNotEqualTo(oldFileName);
		await Assert.That(Encoding.UTF8.GetByteCount(firstFileName) <= FileSystem.MaxFileNameLength - ".meta".Length).IsTrue();
		await Assert.That(repeatedFileName).IsEqualTo(firstFileName);
	}

	[Test]
	public async Task ScriptOutputRejectsSymlinkedMetaEndpoint()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.ScriptMetaSymlink.").FullName;
		string path = Path.Join(workspace, "project", "Assets", "Scripts", "Widget.cs");
		string outsidePath = Path.Join(workspace, "outside.meta");
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(outsidePath, "outside meta");
		try
		{
			try
			{
				File.CreateSymbolicLink($"{path}.meta", outsidePath);
			}
			catch (Exception exception) when (exception is PlatformNotSupportedException or UnauthorizedAccessException or IOException or System.Security.SecurityException)
			{
				throw new SkipTestException($"File symlinks are unavailable in this environment: {exception.Message}");
			}

			bool createdContent = ScriptExportCollectionBase.ExportScriptIfMissing(null!, null!, path, "source", LocalFileSystem.Instance, Path.Join(workspace, "project"));

			await Assert.That(createdContent).IsFalse();
			await Assert.That(File.Exists(path)).IsFalse();
			await Assert.That(File.ReadAllText(outsidePath)).IsEqualTo("outside meta");
		}
		finally
		{
			File.Delete($"{path}.meta");
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task SavedAssemblySkipsSymlinkedEndpointAndRejectsSymlinkedDirectory()
	{
		string workspace = Directory.CreateTempSubdirectory("AssetRipper.PluginSymlink.").FullName;
		string projectDirectory = Path.Join(workspace, "project");
		string pluginsDirectory = Path.Join(projectDirectory, "Assets", "Plugins");
		string outsideDirectory = Path.Join(workspace, "outside");
		string outsidePath = Path.Join(outsideDirectory, "outside.dll");
		string pluginPath = Path.Join(pluginsDirectory, "Game.dll");
		string linkedDirectory = Path.Join(projectDirectory, "Assets", "LinkedPlugins");
		Directory.CreateDirectory(pluginsDirectory);
		Directory.CreateDirectory(outsideDirectory);
		File.WriteAllText(outsidePath, "outside plugin");
		try
		{
			try
			{
				File.CreateSymbolicLink(pluginPath, outsidePath);
				Directory.CreateSymbolicLink(linkedDirectory, outsideDirectory);
			}
			catch (Exception exception) when (exception is PlatformNotSupportedException or UnauthorizedAccessException or IOException or System.Security.SecurityException)
			{
				throw new SkipTestException($"Symlinks are unavailable in this environment: {exception.Message}");
			}
			File.WriteAllText($"{pluginPath}.meta", $"guid: {ScriptHashing.CalculateAssemblyGuid("Game")}\n");

			string fileName = ScriptExportCollectionBase.GetAssemblyFileName(LocalFileSystem.Instance, projectDirectory, pluginsDirectory, "Game", "Game");

			await Assert.That(fileName).IsEqualTo("Game_0.dll");
			await Assert.That(File.ReadAllText(outsidePath)).IsEqualTo("outside plugin");
			await Assert.That(() => ScriptExportCollectionBase.GetAssemblyFileName(LocalFileSystem.Instance, projectDirectory, linkedDirectory, "Game", "Game")).Throws<IOException>();
		}
		finally
		{
			File.Delete(pluginPath);
			if (Directory.Exists(linkedDirectory))
			{
				Directory.Delete(linkedDirectory);
			}
			Directory.Delete(workspace, recursive: true);
		}
	}

	[Test]
	public async Task ScriptPathsAreUniqueForCaseAndSanitizationCollisions()
	{
		MonoScriptInfo[] scripts =
		[
			new("Controller", "Foo", "Assembly-CSharp"),
			new("Controller", "foo", "Assembly-CSharp"),
			new("A/B", "Gameplay", "Assembly-CSharp"),
			new("A_B", "Gameplay", "Assembly-CSharp"),
		];
		Dictionary<string, string> assemblies = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames(["Assembly-CSharp"]);
		Dictionary<MonoScriptInfo, ScriptExportCollectionBase.ScriptExportPath> first = ScriptExportCollectionBase.CreateUniqueScriptPaths(scripts, assemblies);
		Dictionary<MonoScriptInfo, ScriptExportCollectionBase.ScriptExportPath> reversed = ScriptExportCollectionBase.CreateUniqueScriptPaths(scripts.Reverse(), assemblies);
		string[] fullPaths = first.Values.Select(path => Path.Join(path.FolderPath, path.FileName)).ToArray();

		await Assert.That(first.Count).IsEqualTo(scripts.Length);
		await Assert.That(fullPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count()).IsEqualTo(scripts.Length);
		foreach (MonoScriptInfo script in scripts)
		{
			await Assert.That(first[script]).IsEqualTo(reversed[script]);
		}
	}

	[Test]
	public async Task DuplicateScriptIdentityReusesOnePathAndGenericClassUsesUnityTypeName()
	{
		MonoScriptInfo ordinary = new("Widget", "Game", "Assembly-CSharp");
		MonoScriptInfo generic = new("Widget`1", "Game", "Assembly-CSharp");
		Dictionary<string, string> assemblies = ScriptExportCollectionBase.CreateUniqueAssemblyFolderNames(["Assembly-CSharp"]);
		Dictionary<MonoScriptInfo, ScriptExportCollectionBase.ScriptExportPath> paths = ScriptExportCollectionBase.CreateUniqueScriptPaths([ordinary, generic, ordinary], assemblies);

		await Assert.That(paths.Count).IsEqualTo(2);
		await Assert.That(paths[ordinary].FileName).IsEqualTo("Widget.cs");
		await Assert.That(paths[generic]).IsNotEqualTo(paths[ordinary]);
	}

	[Test]
	public async Task ExportingExistingScriptPreservesContentAndMetaGuid()
	{
		VirtualFileSystem fileSystem = new();
		const string path = "/project/Assets/Scripts/Widget.cs";
		const string originalContent = "// existing source";
		const string originalMeta = "fileFormatVersion: 2\nguid: 00112233445566778899aabbccddeeff\n";
		fileSystem.Directory.Create(fileSystem.Path.GetDirectoryName(path)!);
		fileSystem.File.WriteAllText(path, originalContent);
		fileSystem.File.WriteAllText($"{path}.meta", originalMeta);

		bool createdContent = ScriptExportCollectionBase.ExportScriptIfMissing(null!, null!, path, "// replacement", fileSystem, "/project");

		await Assert.That(createdContent).IsFalse();
		await Assert.That(fileSystem.File.ReadAllText(path)).IsEqualTo(originalContent);
		await Assert.That(fileSystem.File.ReadAllText($"{path}.meta")).IsEqualTo(originalMeta);
	}

	private sealed class TestScriptExportCollection : ScriptExportCollectionBase
	{
		private TestScriptExportCollection() : base(null!, null!) { }

		public static void GetPath(string assembly, string @namespace, string @class, out string folderPath, out string fileName) =>
			GetExportSubPath(assembly, @namespace, @class, out folderPath, out fileName);

		public override bool Export(IExportContainer container, string projectDirectory, FileSystem fileSystem) => false;
		public override string Name => nameof(TestScriptExportCollection);
	}
}
