using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Textures;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_117;
using AssetRipper.SourceGenerated.Classes.ClassID_187;
using AssetRipper.SourceGenerated.Classes.ClassID_188;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_1006;
using AssetRipper.SourceGenerated.Classes.ClassID_1055;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using Swizzle = AssetRipper.SourceGenerated.Enums.TextureImporterSwizzle;

namespace AssetRipper.Tests;

internal class TextureImporterTests
{
	[Test]
	public async Task DefaultSwizzleIsZero()
	{

		{
			ITextureImporter importer = CreateImporterWithSwizzleField();
			await Assert.That(importer.Has_Swizzle()).IsTrue();
			await Assert.That(importer.Swizzle).IsZero();
		}

		{
			ITextureImporter importer = CreateImporterWithoutSwizzleField();
			await Assert.That(importer.Has_Swizzle()).IsFalse();
			await Assert.That(importer.Swizzle).IsZero();
		}
	}

	[Test]
	public async Task DefaultFieldSwizzleIsRRRR()
	{

		{
			ITextureImporter importer = CreateImporterWithSwizzleField();
			importer.GetSwizzle(out Swizzle channel0, out Swizzle channel1, out Swizzle channel2, out Swizzle channel3);
			await Assert.That(channel0).IsEqualTo(Swizzle.R);
			await Assert.That(channel1).IsEqualTo(Swizzle.R);
			await Assert.That(channel2).IsEqualTo(Swizzle.R);
			await Assert.That(channel3).IsEqualTo(Swizzle.R);
			await Assert.That(importer.Swizzle).IsZero();//Check that GetSwizzle hasn't changed the value.
		}
	}

	[Test]
	public async Task SwizzleHasCorrectRGBA()
	{

		{
			ITextureImporter importer = CreateImporterWithSwizzleField();
			importer.SetSwizzle(Swizzle.R, Swizzle.G, Swizzle.B, Swizzle.A);
			await Assert.That(importer.Swizzle).IsEqualTo(0x_03_02_01_00);
		}
	}

	[Test]
	public async Task FieldlessSwizzleIsAlwaysRGBA()
	{

		{
			ITextureImporter importer = CreateImporterWithoutSwizzleField();
			importer.Swizzle = 534232;//arbitrary
			await Assert.That(importer.Swizzle).IsZero();
			importer.SetSwizzle(Swizzle.One, Swizzle.OneMinusR, Swizzle.G, Swizzle.OneMinusA);//arbitrary
			importer.GetSwizzle(out Swizzle channel0, out Swizzle channel1, out Swizzle channel2, out Swizzle channel3);
			await Assert.That(channel0).IsEqualTo(Swizzle.R);
			await Assert.That(channel1).IsEqualTo(Swizzle.G);
			await Assert.That(channel2).IsEqualTo(Swizzle.B);
			await Assert.That(channel3).IsEqualTo(Swizzle.A);
		}
	}

	[Test]
	public async Task SRGBTextureMatchesSourceColorSpaceForSupportedTextures()
	{
		TestExportContainer container = new(new UnityVersion(2022, 2));
		foreach ((ColorSpace colorSpace, int expectedSRGB) in new[]
		{
			(ColorSpace.Linear, 1),
			(ColorSpace.Gamma, 0),
		})
		{
			ITexture2D texture2D = container.Collection.CreateTexture2D();
			texture2D.ColorSpace_C28E = colorSpace;
			await AssertTextureImporterSRGB(container, texture2D, expectedSRGB);
			IIHVImageFormatImporter ihvImporter = ImporterFactory.GenerateIHVImporter(container, texture2D);
			await Assert.That(ihvImporter.SRGBTexture).IsEqualTo(expectedSRGB != 0);

			ITexture2DArray texture2DArray = container.Collection.CreateTexture2DArray();
			texture2DArray.ColorSpaceE = colorSpace;
			await AssertTextureImporterSRGB(container, texture2DArray, expectedSRGB);

			ICubemapArray cubemapArray = container.Collection.CreateCubemapArray();
			cubemapArray.ColorSpaceE = colorSpace;
			await AssertTextureImporterSRGB(container, cubemapArray, expectedSRGB);

			ITexture3D texture3D = container.Collection.CreateTexture3D();
			texture3D.ColorSpaceE = colorSpace;
			await AssertTextureImporterSRGB(container, texture3D, expectedSRGB);
		}
	}

	[Test]
	[MethodDataSource(nameof(GetRandomSwizzles))]
	public async Task GetSwizzleMatchesSetSwizzle(Swizzle s0, Swizzle s1, Swizzle s2, Swizzle s3)
	{

		{
			ITextureImporter importer = CreateImporterWithSwizzleField();
			importer.SetSwizzle(s0, s1, s2, s3);
			importer.GetSwizzle(out Swizzle channel0, out Swizzle channel1, out Swizzle channel2, out Swizzle channel3);
			await Assert.That(channel0).IsEqualTo(s0);
			await Assert.That(channel1).IsEqualTo(s1);
			await Assert.That(channel2).IsEqualTo(s2);
			await Assert.That(channel3).IsEqualTo(s3);
		}
	}

	public static IEnumerable<(Swizzle S0, Swizzle S1, Swizzle S2, Swizzle S3)> GetRandomSwizzles()
	{
		const int count = 100;
		Random random = new(42);
		for (int i = 0; i < count; i++)
		{
			yield return (NextSwizzle(random), NextSwizzle(random), NextSwizzle(random), NextSwizzle(random));
		}

		static Swizzle NextSwizzle(Random random)
		{
			Swizzle[] values = Enum.GetValues<Swizzle>();
			return values[random.Next(values.Length)];
		}
	}

	private static ITextureImporter CreateImporterWithSwizzleField()
	{
		return AssetCreator.CreateTextureImporter(new UnityVersion(2022, 2));
	}

	private static ITextureImporter CreateImporterWithoutSwizzleField()
	{
		return AssetCreator.CreateTextureImporter(new UnityVersion(2020, 1));
	}

	private static async Task AssertTextureImporterSRGB(IExportContainer container, IUnityObjectBase texture, int expectedSRGB)
	{
		ITextureImporter importer = ImporterFactory.GenerateTextureImporter(container, texture);
		await Assert.That(importer.MipMaps.SRGBTexture).IsEqualTo(expectedSRGB);
	}

	private sealed class TestExportContainer : IExportContainer
	{
		public TestExportContainer(UnityVersion version)
		{
			ExportVersion = version;
			Collection = AssetCreator.CreateCollection(version);
		}

		public ProcessedAssetCollection Collection { get; }
		public AssetCollection File => Collection;
		public UnityVersion ExportVersion { get; }

		public long GetExportID(IUnityObjectBase asset) => throw new NotSupportedException();
		public AssetRipper.IO.Files.AssetType ToExportType(Type type) => throw new NotSupportedException();
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
	}
}
