using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Textures;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_117;
using AssetRipper.SourceGenerated.Classes.ClassID_187;
using AssetRipper.SourceGenerated.Classes.ClassID_188;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_89;
using AssetRipper.SourceGenerated.Classes.ClassID_1006;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal class TextureImporterCubemapModeTests
{
	[Test]
	public async Task NonCubemapTextureShapesDoNotEnableCubemapGeneration()
	{
		TestExportContainer container = new(new UnityVersion(2022, 1));
		IUnityObjectBase[] textures =
		[
			container.Collection.CreateTexture2D(),
			container.Collection.CreateTexture2DArray(),
			container.Collection.CreateCubemapArray(),
			container.Collection.CreateTexture3D(),
		];

		foreach (IUnityObjectBase texture in textures)
		{
			ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);
			await Assert.That(importer.GenerateCubemapE).IsEqualTo(TextureImporterGenerateCubemap.None);
		}
	}

	[Test]
	public async Task CubemapTextureUsesFullCubemapImportMode()
	{
		TestExportContainer container = new(new UnityVersion(2022, 1));
		ICubemap texture = container.Collection.CreateCubemap();

		ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);

		await Assert.That(importer.GenerateCubemapE).IsEqualTo(TextureImporterGenerateCubemap.FullCubemap);
	}

	private sealed class TestExportContainer(UnityVersion version) : IExportContainer
	{
		public ProcessedAssetCollection Collection { get; } = AssetCreator.CreateCollection(version);
		public AssetCollection File => Collection;
		public UnityVersion ExportVersion { get; } = version;
		public long GetExportID(IUnityObjectBase asset) => throw new NotSupportedException();
		public AssetRipper.IO.Files.AssetType ToExportType(Type type) => throw new NotSupportedException();
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
	}
}
