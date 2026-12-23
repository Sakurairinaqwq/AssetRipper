using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Shaders;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_1007;
using AssetRipper.SourceGenerated.Classes.ClassID_27;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class MaterialFidelityTests
{
	[Test]
	public async Task ShaderImporterPreservesDefaultTextureReferences()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 2));
		IShader shader = collection.CreateShader();
		ITexture2D texture = collection.CreateTexture2D();
		texture.Name = "DefaultTexture";
			var defaultTexture = shader.DefaultTextures!.AddNew();
		defaultTexture.Key = "_MainTex";
		defaultTexture.Value.SetAsset(collection, texture);

		ExposedShaderExportCollection exportCollection = new(new DummyShaderTextExporter(), shader);
		IShaderImporter importer = (IShaderImporter)exportCollection.Create(new TestExportContainer(collection));

		await Assert.That(importer.Has_DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_5()).IsTrue();
		AssetRipper.Assets.Generics.AssetList<AssetRipper.Assets.Generics.AssetPair<Utf8String, AssetRipper.SourceGenerated.Subclasses.PPtr_Texture.PPtr_Texture_5>> importedTextures = importer.DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_5!;
		await Assert.That(importedTextures.Count).IsEqualTo(1);
		var importedPair = importedTextures[0];
		await Assert.That(importedPair.Key).IsEqualTo("_MainTex");
		await Assert.That(importedPair.Value.TryGetAsset(collection, out ITexture? importedTexture)).IsTrue();
		await Assert.That(importedTexture).IsSameReferenceAs(texture);
	}

	[Test]
	public async Task ShaderImporterPreservesDefaultTextureReferencesInLegacyPointerLayout()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(4, 7));
		IShader shader = collection.CreateShader();
		ITexture2D texture = collection.CreateTexture2D();
		texture.Name = "LegacyDefaultTexture";
		var defaultTexture = shader.DefaultTextures!.AddNew();
		defaultTexture.Key = "_MainTex";
		defaultTexture.Value.SetAsset(collection, texture);

		ExposedShaderExportCollection exportCollection = new(new DummyShaderTextExporter(), shader);
		IShaderImporter importer = (IShaderImporter)exportCollection.Create(new TestExportContainer(collection));

		await Assert.That(importer.Has_DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_3_5()).IsTrue();
		var importedTextures = importer.DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_3_5!;
		await Assert.That(importedTextures.Count).IsEqualTo(1);
		var importedPair = importedTextures[0];
		await Assert.That(importedPair.Key).IsEqualTo("_MainTex");
		await Assert.That(importedPair.Value.TryGetAsset(collection, out ITexture? importedTexture)).IsTrue();
		await Assert.That(importedTexture).IsSameReferenceAs(texture);
	}

	[Test]
	public async Task ShaderImporterHandlesEmptyDefaultTextureListInEarlyUnity()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2017);
		IShader shader = collection.CreateShader();
		await Assert.That(shader.DefaultTextures?.Count ?? -1).IsEqualTo(0);

		ExposedShaderExportCollection exportCollection = new(new DummyShaderTextExporter(), shader);
		IShaderImporter importer = (IShaderImporter)exportCollection.Create(new TestExportContainer(collection));

		await Assert.That(importer).IsNotNull();
	}

	private sealed class ExposedShaderExportCollection(ShaderExporterBase exporter, IShader shader) : ShaderExportCollection(exporter, shader)
	{
		public IUnityObjectBase Create(IExportContainer container) => CreateImporter(container);
	}

	private sealed class TestExportContainer(AssetCollection file) : IExportContainer
	{
		public AssetCollection File { get; } = file;
		public UnityVersion ExportVersion => File.Version;
		public long GetExportID(IUnityObjectBase asset) => asset.PathID;
		public AssetType ToExportType(Type type) => AssetType.Serialized;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
	}
}
