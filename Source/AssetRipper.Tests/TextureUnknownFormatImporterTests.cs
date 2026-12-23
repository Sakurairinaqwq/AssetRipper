using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Textures;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_117;
using AssetRipper.SourceGenerated.Classes.ClassID_1006;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class TextureUnknownFormatImporterTests
{
	[Test]
	[Arguments(int.MaxValue)]
	[Arguments((int)GraphicsFormat.A16_UNorm)]
	[Arguments((int)GraphicsFormat.A32R32G32B32_SFloat)]
	public async Task Texture3DUnsupportedGraphicsFormatIsNotSilentlyMappedToRgba32(int graphicsFormat)
	{
		TestExportContainer container = new(new UnityVersion(2022, 2));
		ITexture3D texture = container.Collection.CreateTexture3D();
		texture.Format = graphicsFormat;

		ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);

		await Assert.That(importer.Format).IsEqualTo(0);
	}

	[Test]
	[Arguments((int)GraphicsFormat.B8G8R8A8_SNorm)]
	[Arguments((int)GraphicsFormat.B8G8R8A8_UInt)]
	[Arguments((int)GraphicsFormat.B8G8R8A8_SInt)]
	[Arguments((int)GraphicsFormat.R8_UInt)]
	[Arguments((int)GraphicsFormat.R8_SInt)]
	[Arguments((int)GraphicsFormat.R16_UInt)]
	[Arguments((int)GraphicsFormat.R16_SInt)]
	[Arguments((int)GraphicsFormat.R_BC4_SNorm)]
	[Arguments((int)GraphicsFormat.RG_BC5_SNorm)]
	[Arguments((int)GraphicsFormat.RGB_BC6H_SFloat)]
	[Arguments((int)GraphicsFormat.S8_Uint)]
	public async Task Texture3DGraphicsFormatsWithoutExactTextureFormatEquivalentAreNotMapped(int graphicsFormat)
	{
		TestExportContainer container = new(new UnityVersion(2022, 2));
		ITexture3D texture = container.Collection.CreateTexture3D();
		texture.Format = graphicsFormat;

		ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);

		await Assert.That(importer.Format).IsEqualTo(0);
	}

	[Test]
	[Arguments((int)GraphicsFormat.RGBA_ASTC4X4_UFloat)]
	[Arguments((int)GraphicsFormat.RGBA_ASTC5X5_UFloat)]
	[Arguments((int)GraphicsFormat.RGBA_ASTC6X6_UFloat)]
	[Arguments((int)GraphicsFormat.RGBA_ASTC8X8_UFloat)]
	[Arguments((int)GraphicsFormat.RGBA_ASTC10X10_UFloat)]
	[Arguments((int)GraphicsFormat.RGBA_ASTC12X12_UFloat)]
	public async Task Texture3DHdrAstcFormatsAreNotSilentlyMappedToLdrAstc(int graphicsFormat)
	{
		TestExportContainer container = new(new UnityVersion(2022, 2));
		ITexture3D texture = container.Collection.CreateTexture3D();
		texture.Format = graphicsFormat;

		ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);

		await Assert.That(importer.Format).IsEqualTo(0);
	}

	[Test]
	[Arguments((int)GraphicsFormat.R_EAC_SNorm, (int)TextureFormat.EAC_R_SIGNED)]
	[Arguments((int)GraphicsFormat.RG_EAC_SNorm, (int)TextureFormat.EAC_RG_SIGNED)]
	public async Task Texture3DSignedEacFormatsPreserveSignedTextureFormat(int graphicsFormat, int expectedTextureFormat)
	{
		TestExportContainer container = new(new UnityVersion(2022, 2));
		ITexture3D texture = container.Collection.CreateTexture3D();
		texture.Format = graphicsFormat;

		ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);

		await Assert.That(importer.Format).IsEqualTo(expectedTextureFormat);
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
