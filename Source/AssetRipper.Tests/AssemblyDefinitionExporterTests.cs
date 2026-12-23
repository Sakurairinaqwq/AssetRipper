using AsmResolver.DotNet;
using AsmResolver.DotNet.Serialized;
using AssetRipper.Export.UnityProjects.Scripts.AssemblyDefinitions;
using AssetRipper.Export.UnityProjects.Scripts;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using System.Text.Json;

namespace AssetRipper.Tests;

internal sealed class AssemblyDefinitionExporterTests
{
	[Test]
	public async Task PreservesUnmappedAssemblyReferences()
	{
		AssemblyDefinition assembly = ReadTestAssembly();
		AssemblyReference reference = GetAssetRipperAssetsReference(assembly);
		string referenceName = reference.Name!;
		VirtualFileSystem fileSystem = new();
		const string outputFolder = "/project/Assets/Scripts/CurrentAssembly";
		fileSystem.Directory.Create(outputFolder);

		ExportAssemblyDefinition(assembly, outputFolder, fileSystem, new Dictionary<string, UnityGuid>());

		string[] references = ReadReferences(outputFolder, assembly.Name!, fileSystem);
		await Assert.That(references.Contains(referenceName)).IsTrue();
	}

	[Test]
	public async Task OmitsReferencesMappedToReferenceAssemblies()
	{
		AssemblyDefinition assembly = ReadTestAssembly();
		AssemblyReference reference = GetAssetRipperAssetsReference(assembly);
		string referenceName = reference.Name!;
		VirtualFileSystem fileSystem = new();
		const string outputFolder = "/project/Assets/Scripts/CurrentAssembly";
		fileSystem.Directory.Create(outputFolder);
		Dictionary<string, UnityGuid> referenceAssemblies = new()
		{
			[referenceName] = default,
		};

		ExportAssemblyDefinition(assembly, outputFolder, fileSystem, referenceAssemblies);

		string[] references = ReadReferences(outputFolder, assembly.Name!, fileSystem);
		await Assert.That(references.Contains(referenceName)).IsFalse();
	}

	[Test]
	public async Task SanitizesAsmdefFileNameWithoutChangingAssemblyIdentity()
	{
		const string assemblyName = "Gameplay/../../Outside";
		const string outputFolder = "/project/Assets/Scripts/Gameplay";
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create(outputFolder);
		AssemblyDefinitionDetails details = new(assemblyName, outputFolder);

		AssemblyDefinitionExporter.Export(details, fileSystem, new Dictionary<string, UnityGuid>());

		string safeFileName = $"{ScriptExportCollectionBase.FixExportPathSegment(assemblyName)}.asmdef";
		string assetPath = fileSystem.Path.Join(outputFolder, safeFileName);
		using JsonDocument document = JsonDocument.Parse(fileSystem.File.ReadAllText(assetPath));
		await Assert.That(document.RootElement.GetProperty("name").GetString()).IsEqualTo(assemblyName);
		await Assert.That(fileSystem.File.Exists("/project/Assets/Outside.asmdef")).IsFalse();
	}

	private static AssemblyDefinition ReadTestAssembly() => AssemblyDefinition.FromFile(
		typeof(AssemblyDefinitionExporterTests).Assembly.Location,
		new ModuleReaderParameters(),
		createRuntimeContext: false);

	private static AssemblyReference GetAssetRipperAssetsReference(AssemblyDefinition assembly) => assembly.ManifestModule!.AssemblyReferences
		.Single(reference => reference.Name?.ToString() == "AssetRipper.Assets");

	private static void ExportAssemblyDefinition(
		AssemblyDefinition assembly,
		string outputFolder,
		FileSystem fileSystem,
		Dictionary<string, UnityGuid> referenceAssemblies)
	{
		AssemblyDefinitionDetails details = new(assembly, outputFolder);
		AssemblyDefinitionExporter.Export(details, fileSystem, referenceAssemblies);
	}

	private static string[] ReadReferences(string outputFolder, string assemblyName, FileSystem fileSystem)
	{
		string path = fileSystem.Path.Join(outputFolder, $"{ScriptExportCollectionBase.FixExportPathSegment(assemblyName)}.asmdef");
		using JsonDocument document = JsonDocument.Parse(fileSystem.File.ReadAllText(path));
		return document.RootElement.GetProperty("references").EnumerateArray().Select(element => element.GetString()!).ToArray();
	}
}
