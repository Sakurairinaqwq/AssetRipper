using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class RealExportSmokeTests
{
    [Test]
    public async Task PublishedArknightsBundleImportsProcessesAndExportsAUnityProject()
    {
        const string resourceName = "AssetRipper.Tests.Samples.arknights-2.5.04-custom-compression.unityfs";
        using Stream sample = typeof(RealExportSmokeTests).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Missing embedded UnityFS fixture {resourceName}.");
        using MemoryStream sampleBytes = new();
        sample.CopyTo(sampleBytes);

        string rootPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"AssetRipper.ArknightsSmoke.{Guid.NewGuid():N}");
        string inputPath = System.IO.Path.Combine(rootPath, "Arknights.unityfs");
        string outputPath = System.IO.Path.Combine(rootPath, "output");
        System.IO.Directory.CreateDirectory(rootPath);
        System.IO.File.WriteAllBytes(inputPath, sampleBytes.ToArray());

        FullConfiguration settings = new();
        ExportHandler exporter = new(settings);
        GameData gameData = exporter.LoadAndProcess([inputPath], LocalFileSystem.Instance);
        try
        {
            await Assert.That(gameData.GameBundle.FetchAssetCollections().Count()).IsGreaterThan(0);
            await Assert.That(gameData.GameBundle.FailedFiles).IsEmpty();

            exporter.Export(gameData, outputPath, LocalFileSystem.Instance);

            string[] exportedAssets = LocalFileSystem.Instance.Directory.GetFiles(
                System.IO.Path.Combine(outputPath, "ExportedProject", "Assets"), "*", System.IO.SearchOption.AllDirectories);
            await Assert.That(exportedAssets.Length).IsGreaterThan(0);
            await Assert.That(System.IO.File.Exists(System.IO.Path.Combine(outputPath, "ExportedProject", "ProjectSettings", "ProjectVersion.txt"))).IsTrue();
            await Assert.That(System.IO.File.Exists(System.IO.Path.Combine(outputPath, "ExportedProject", "Packages", "manifest.json"))).IsTrue();
        }
        finally
        {
            gameData.GameBundle.Dispose();
            gameData.AssemblyManager.Dispose();
            try
            {
                System.IO.Directory.Delete(rootPath, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    [Test]
    public async Task ProcessAndExportPreservesPrefabMeshReferenceAndTextureContent()
    {
        ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
        var root = collection.CreateGameObject();
        root.Name = "SmokeRoot";
        root.OriginalDirectory = "Assets/Smoke";
        var transform = collection.CreateTransform();
        transform.InitializeDefault();
        transform.GameObject_C4P = root;
        root.AddComponent(ClassIDType.Transform, transform);

        IMesh mesh = collection.CreateMesh();
        mesh.Name = "ReferencedMesh";
        mesh.OriginalDirectory = "Assets/Smoke";
        mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh());
        var meshFilter = collection.CreateMeshFilter();
        meshFilter.GameObject_C2P = root;
        meshFilter.MeshP = mesh;
        root.AddComponent(ClassIDType.MeshFilter, meshFilter);

        ITexture2D texture = collection.CreateTexture2D();
        texture.Name = "SmokeTexture";
        texture.OriginalDirectory = "Assets/Smoke";
        texture.Width_C28 = 1;
        texture.Height_C28 = 1;
        texture.Format_C28E = TextureFormat.RGBA32;
        texture.ImageCount_C28 = 1;
        texture.CompleteImageSize_C28_UInt32 = 4;
        texture.ImageData_C28 = [40, 80, 120, 255];

        FullConfiguration settings = new();
        VirtualFileSystem fileSystem = new();
        GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager(_ => { }), null);
        ExportHandler exporter = new(settings);
        exporter.Process(gameData);
        exporter.Export(gameData, "/output", fileSystem);

        string[] prefabs = fileSystem.Directory.GetFiles("/output/ExportedProject/Assets", "*.prefab", System.IO.SearchOption.AllDirectories);
        string[] textures = fileSystem.Directory.GetFiles("/output/ExportedProject/Assets", "*.png", System.IO.SearchOption.AllDirectories);
        await Assert.That(prefabs).Count().IsEqualTo(1);
        await Assert.That(textures).Count().IsEqualTo(1);
        await Assert.That(fileSystem.File.ReadAllText(prefabs.Single())).Contains(ReadGuid(fileSystem, "/output/ExportedProject/Assets/Smoke/ReferencedMesh.asset.meta"));
        await Assert.That(fileSystem.File.ReadAllBytes(textures.Single()).Length).IsGreaterThan(8);
    }

    [Test]
    public async Task MultiAssetExportRoundTripsAcrossRepeatedExport()
    {
        ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
        IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
        behaviour.Name = "SmokeBehaviour";
        behaviour.OriginalDirectory = "Assets/Smoke";

        IMesh mesh = collection.CreateMesh();
        mesh.Name = "SmokeMesh";
        mesh.OriginalDirectory = "Assets/Smoke";
        mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh());

        FullConfiguration settings = new();
        VirtualFileSystem fileSystem = new();
        GameData gameData = new((GameBundle)collection.Bundle, collection.Version, new BaseManager(_ => { }), null);
        ExportHandler exporter = new(settings);

        exporter.Process(gameData);

        exporter.Export(gameData, "/output", fileSystem);
        string behaviourPath = "/output/ExportedProject/Assets/Smoke/SmokeBehaviour.asset";
        string meshPath = "/output/ExportedProject/Assets/Smoke/SmokeMesh.asset";
        string behaviourMeta = $"{behaviourPath}.meta";
        string meshMeta = $"{meshPath}.meta";
        string firstBehaviourGuid = ReadGuid(fileSystem, behaviourMeta);
        string firstMeshGuid = ReadGuid(fileSystem, meshMeta);

        await Assert.That(fileSystem.File.Exists(behaviourPath)).IsTrue();
        await Assert.That(fileSystem.File.Exists(meshPath)).IsTrue();
        await Assert.That(fileSystem.File.ReadAllBytes(behaviourPath).Length).IsGreaterThan(0);
        await Assert.That(fileSystem.File.ReadAllBytes(meshPath).Length).IsGreaterThan(0);

        exporter.Export(gameData, "/output", fileSystem);

        await Assert.That(fileSystem.Directory.GetFiles("/output/ExportedProject/Assets/Smoke", "*.asset", System.IO.SearchOption.TopDirectoryOnly)).Count().IsEqualTo(2);
        await Assert.That(ReadGuid(fileSystem, behaviourMeta)).IsEqualTo(firstBehaviourGuid);
        await Assert.That(ReadGuid(fileSystem, meshMeta)).IsEqualTo(firstMeshGuid);
        await Assert.That(fileSystem.File.Exists("/output/ExportedProject/Assets/Smoke/SmokeBehaviour_0.asset")).IsFalse();
        await Assert.That(fileSystem.File.Exists("/output/ExportedProject/Assets/Smoke/SmokeMesh_0.asset")).IsFalse();
    }

    private static string ReadGuid(VirtualFileSystem fileSystem, string path)
    {
        return fileSystem.File.ReadAllText(path)
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Single(line => line.StartsWith("guid: ", StringComparison.Ordinal))["guid: ".Length..];
    }
}

