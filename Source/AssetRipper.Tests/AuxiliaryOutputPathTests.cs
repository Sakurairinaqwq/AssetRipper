using AssetRipper.Assets.Bundles;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects.PathIdMapping;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Extensions;
using System.Text.Json;

namespace AssetRipper.Tests;

internal sealed class AuxiliaryOutputPathTests
{
	[Test]
	[Arguments("/output/Assets/Editor/AssetRipperPatches")]
	[Arguments("/output/Assets/Editor/AssetRipperPatches/Patch.cs")]
	public async Task UnityPatchSkipsReparseDirectoryOrEndpoint(string reparsePath)
	{
		ReparsePointTestFileSystem fileSystem = new((_, target) => target == reparsePath || target.StartsWith(reparsePath + "/", StringComparison.Ordinal));

		UnityPatches.ApplyPatchFromText("recovered patch", "Patch", "/output", fileSystem);

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.File.Exists("/output/Assets/Editor/AssetRipperPatches/Patch.cs")).IsFalse();
	}

	[Test]
	public async Task UnityPatchPreservesSafeContentAndExistingFile()
	{
		VirtualFileSystem fileSystem = new();

		UnityPatches.ApplyPatchFromText("first patch", "Patch", "/output", fileSystem);
		UnityPatches.ApplyPatchFromText("second patch", "Patch", "/output", fileSystem);

		await Assert.That(fileSystem.File.ReadAllText("/output/Assets/Editor/AssetRipperPatches/Patch.cs")).IsEqualTo("first patch");
	}

	[Test]
	public async Task UnityPatchNameCannotTraverseOutsidePatchDirectory()
	{
		VirtualFileSystem fileSystem = new();

		UnityPatches.ApplyPatchFromText("recovered patch", "../../../../outside", "/output", fileSystem);

		await Assert.That(fileSystem.File.Exists("/outside.cs")).IsFalse();
		string[] patches = fileSystem.Directory.GetFiles("/output/Assets/Editor/AssetRipperPatches", "*.cs", System.IO.SearchOption.TopDirectoryOnly);
		await Assert.That(patches.Length).IsEqualTo(1);
		await Assert.That(fileSystem.File.ReadAllText(patches.Single())).IsEqualTo("recovered patch");
	}

	[Test]
	[Arguments("/output/AuxiliaryFiles")]
	[Arguments("/output/AuxiliaryFiles/path_id_map.json")]
	public async Task PathIdMapSkipsReparseDirectoryOrEndpoint(string reparsePath)
	{
		FullConfiguration settings = new() { ExportRootPath = "/output" };
		ReparsePointTestFileSystem fileSystem = new((_, target) => target == reparsePath || target.StartsWith(reparsePath + "/", StringComparison.Ordinal));
		using BaseManager manager = new(_ => { });
		GameData gameData = new(new GameBundle(), UnityVersion.V_2022, manager, null);

		new PathIdMapExporter().DoPostExport(gameData, settings, fileSystem);

		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.File.Exists("/output/AuxiliaryFiles/path_id_map.json")).IsFalse();
	}

	[Test]
	public async Task SafePathIdMapIsValidJson()
	{
		FullConfiguration settings = new() { ExportRootPath = "/output" };
		VirtualFileSystem fileSystem = new();
		using BaseManager manager = new(_ => { });
		GameData gameData = new(new GameBundle(), UnityVersion.V_2022, manager, null);

		new PathIdMapExporter().DoPostExport(gameData, settings, fileSystem);

		using JsonDocument document = JsonDocument.Parse(fileSystem.File.ReadAllBytes("/output/AuxiliaryFiles/path_id_map.json"));
		await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
	}
}
