using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects.Shaders;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader.SerializedShader;

namespace AssetRipper.Tests;

internal sealed class ShaderExporterTests
{
	[Test]
	public async Task FailedDummyShaderExportDoesNotLeaveAnEmptyFile()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(5, 4, 0));
		IShader shader = collection.CreateShader();
		shader.Script = "This text has no shader subshader block";
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");

		bool result = DummyShaderTextExporter.ExportShader(shader, "/output/broken.shader", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.File.Exists("/output/broken.shader")).IsFalse();
	}

	[Test]
	public async Task UnsupportedShaderPropertyTypeDoesNotAbortExport()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_FutureProperty";
		property.Type = int.MaxValue;

		using StringWriter writer = new();
		bool result = DummyShaderTextExporter.ExportShader(shader, writer);

		await Assert.That(result).IsTrue();
		await Assert.That(writer.ToString().Contains("Unsupported serialized shader property type 2147483647 for property '_FutureProperty'.", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task UnsupportedShaderTextureDimensionDoesNotAbortExport()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_FutureTexture";
		property.Type = (int)SerializedPropertyType.Texture;
		property.DefTexture.TexDim = 7;

		using StringWriter writer = new();
		bool result = DummyShaderTextExporter.ExportShader(shader, writer);

		await Assert.That(result).IsTrue();
		await Assert.That(writer.ToString().Contains("Unsupported serialized shader texture dimension 7 for property '_FutureTexture'.", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task MalformedShaderPropertyNameAndAttributeAreCommentedWithoutBreakingOutput()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var malformedName = shader.ParsedForm!.PropInfo.Props.AddNew();
		malformedName.Name = "_Safe\nInjected";
		malformedName.Type = (int)SerializedPropertyType.Float;

		var malformedAttribute = shader.ParsedForm.PropInfo.Props.AddNew();
		malformedAttribute.Name = "_Value";
		malformedAttribute.Type = (int)SerializedPropertyType.Float;
		malformedAttribute.Attributes.Add("Toggle(\"_Enabled\")\nInjected");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized shader property name '_Safe\\nInjected'.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Unsupported serialized shader property attribute 'Toggle(\"_Enabled\")\\nInjected' for property '_Value'.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("_Safe\nInjected (", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("[Toggle(\"_Enabled\")\nInjected]", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task MalformedMainTextureNameCannotInjectShaderCodeThroughTemplateReplacement()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_MainTex\nZWrite Off\n// Injected";
		property.Description = "Main Texture";
		property.Type = (int)SerializedPropertyType.Texture;
		property.Flags = (uint)SerializedPropertyFlag.MainTexture;
		property.DefTexture.TexDim = 2;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized shader property name '_MainTex\\nZWrite Off\\n// Injected'.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Texture2D<float4> _MainTex;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\nZWrite Off\n", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("_MainTex\nZWrite Off", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task ShaderPropertyAttributeWithBracketInjectionIsCommented()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_Value";
		property.Type = (int)SerializedPropertyType.Float;
		property.Attributes.Add("Toggle(_Enabled)] [PerRendererData");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized shader property attribute 'Toggle(_Enabled)] [PerRendererData'", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("[Toggle(_Enabled)] [PerRendererData]", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task ShaderPropertyAttributeWithCommentInjectionIsCommented()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_Value";
		property.Type = (int)SerializedPropertyType.Float;
		property.Attributes.Add("Toggle(_Enabled) // injected");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized shader property attribute 'Toggle(_Enabled) // injected'", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("[Toggle(_Enabled) // injected]", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	[Arguments(-7)]
	[Arguments(42)]
	public async Task IntegerShaderPropertiesPreserveTheirIntegerStorageType(int defaultValue)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_Count";
		property.Description = "Count";
		property.Type = (int)SerializedPropertyType.Int;
		property.DefValue_0_ = defaultValue;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains($"_Count (\"Count\", Integer) = {defaultValue}", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains(", Int)", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task LegacyUnityShaderPropertiesUseTheIntTypeSpelling()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2020, 3, 48));
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_Count";
		property.Description = "Count";
		property.Type = (int)SerializedPropertyType.Int;
		property.DefValue_0_ = 7;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("_Count (\"Count\", Int) = 7", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains(", Integer)", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task Pre2019ShaderPropertiesDoNotUseMainPropertyAttributes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2018, 4, 36));
		IShader shader = collection.CreateShader();
		var texture = shader.ParsedForm!.PropInfo.Props.AddNew();
		texture.Name = "_BaseMap";
		texture.Type = (int)SerializedPropertyType.Texture;
		texture.Flags = (uint)SerializedPropertyFlag.MainTexture;
		texture.DefTexture.TexDim = 2;
		var color = shader.ParsedForm.PropInfo.Props.AddNew();
		color.Name = "_BaseColor";
		color.Type = (int)SerializedPropertyType.Color;
		color.Flags = (uint)SerializedPropertyFlag.MainColor;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("[MainTexture]", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("[MainColor]", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task ShaderPropertiesPreserveMainTextureAndMainColorMappings()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var texture = shader.ParsedForm!.PropInfo.Props.AddNew();
		texture.Name = "_Albedo";
		texture.Description = "Albedo";
		texture.Type = (int)SerializedPropertyType.Texture;
		texture.Flags = (uint)SerializedPropertyFlag.MainTexture;
		texture.DefTexture.TexDim = 2;
		texture.DefTexture.DefaultName = "white";
		var color = shader.ParsedForm.PropInfo.Props.AddNew();
		color.Name = "_Tint";
		color.Description = "Tint";
		color.Type = (int)SerializedPropertyType.Color;
		color.Flags = (uint)(SerializedPropertyFlag.MainColor | SerializedPropertyFlag.HDR);
		color.DefValue_0_ = 1.0f;
		color.DefValue_1_ = 1.0f;
		color.DefValue_2_ = 1.0f;
		color.DefValue_3_ = 1.0f;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("[MainTexture] _Albedo (\"Albedo\", 2D) = \"white\" {}", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("[HDR] [MainColor] _Tint (\"Tint\", Color) = (1,1,1,1)", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	[Arguments(1, false)]
	[Arguments(2, true)]
	[Arguments(3, false)]
	[Arguments(4, false)]
	[Arguments(5, false)]
	[Arguments(6, false)]
	public async Task TextureTemplatesAreSelectedOnlyForTwoDimensionalMainTextures(int textureDimension, bool usesTexture2DTemplate)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var property = shader.ParsedForm!.PropInfo.Props.AddNew();
		property.Name = "_MainTex";
		property.Description = "Main Texture";
		property.Type = (int)SerializedPropertyType.Texture;
		property.DefTexture.TexDim = textureDimension;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Texture2D<float4> _MainTex;", StringComparison.Ordinal)).IsEqualTo(usesTexture2DTemplate);
		await Assert.That(exportedShader.Contains($"_MainTex (\"Main Texture\", {GetTextureDimensionName(textureDimension)})", StringComparison.Ordinal)).IsTrue();
	}

	private static string GetTextureDimensionName(int textureDimension) => textureDimension switch
	{
		1 => "any",
		2 => "2D",
		3 => "3D",
		4 => "Cube",
		5 => "2DArray",
		6 => "CubeArray",
		_ => throw new ArgumentOutOfRangeException(nameof(textureDimension)),
	};

	[Test]
	public async Task ColorAndVectorShaderPropertiesPreserveTheirTypesAndDefaults()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		var color = shader.ParsedForm!.PropInfo.Props.AddNew();
		color.Name = "_Tint";
		color.Description = "Tint";
		color.Type = (int)SerializedPropertyType.Color;
		color.DefValue_0_ = 0.25f;
		color.DefValue_1_ = 0.5f;
		color.DefValue_2_ = 0.75f;
		color.DefValue_3_ = 1.0f;
		var vector = shader.ParsedForm.PropInfo.Props.AddNew();
		vector.Name = "_Direction";
		vector.Description = "Direction";
		vector.Type = (int)SerializedPropertyType.Vector;
		vector.DefValue_0_ = 1.0f;
		vector.DefValue_1_ = 2.0f;
		vector.DefValue_2_ = 3.0f;
		vector.DefValue_3_ = 4.0f;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("_Tint (\"Tint\", Color) = (0.25,0.5,0.75,1)", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("_Direction (\"Direction\", Vector) = (1,2,3,4)", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task ShaderLabStringValuesCannotBreakOutOfQuotedStringsOrComments()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader();
		shader.ParsedForm!.Name = "Custom/Bad\"Name\nInjected";
		shader.ParsedForm.FallbackName = "Hidden/Bad\"Fallback\nInjected";
		shader.ParsedForm.CustomEditorName = "Editor/Bad\"Name\nInjected";
		var property = shader.ParsedForm.PropInfo.Props.AddNew();
		property.Name = "_MainTex";
		property.Description = "Texture \"label\"\nInjected";
		property.Type = (int)SerializedPropertyType.Texture;
		property.DefTexture.TexDim = 2;
		property.DefTexture.DefaultName = "default\"texture\nInjected";
		var subShader = shader.ParsedForm.SubShaders.AddNew();
		subShader.Tags.Tags.Add("Queue\nInjected", "Transparent\nInjected");
		var usePass = subShader.Passes.AddNew();
		usePass.Type = (int)SerializedPassType.UsePass;
		usePass.UseName = "Hidden/Bad\"Path\nInjected";

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Shader \"Custom/Bad\\\"Name\\nInjected\" {", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("_MainTex (\"Texture \\\"label\\\"\\nInjected\", 2D) = \"default\\\"texture\\nInjected\" {}", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Fallback \"Hidden/Bad\\\"Fallback\\nInjected\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("//CustomEditor \"Editor/Bad\"Name\\nInjected\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"Queue\\nInjected\" = \"Transparent\\nInjected\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("UsePass \"Hidden/Bad\\\"Path\\nInjected\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("//CustomEditor \"Editor/Bad\"Name\nInjected\"", StringComparison.Ordinal)).IsFalse();
	}
}
