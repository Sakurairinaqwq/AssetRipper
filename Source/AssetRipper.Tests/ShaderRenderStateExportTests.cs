using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects.Shaders;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Subclasses.SerializedShader;
using AssetRipper.SourceGenerated.Subclasses.SerializedSubShader;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader.SerializedShader;

namespace AssetRipper.Tests;

internal sealed class ShaderRenderStateExportTests
{
	[Test]
	public async Task DummyShaderPreservesNamedOrdinaryPassAndOmitsEmptyName()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 3, 0));
		IShader shader = collection.CreateShader()!;
		ISerializedSubShader subShader = shader.ParsedForm!.SubShaders.AddNew();
		var namedPass = subShader.Passes.AddNew();
		namedPass.Name_R = "FORWARD\"PASS";
		subShader.Passes.AddNew().Name_R = "";

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Name \"FORWARD\\\"PASS\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(CountOccurrences(exportedShader, "Name \"")).IsEqualTo(1);
	}

	[Test]
	public async Task DummyShaderPreservesLegacyPassStateNameTagsAndLod()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(5, 5, 0));
		IShader shader = collection.CreateShader()!;
		ISerializedSubShader subShader = shader.ParsedForm!.SubShaders.AddNew();
		var pass = subShader.Passes.AddNew();
		pass.State.Name_R = "LegacyForward";
		pass.State.Tags.Tags.Add("LightMode", "ForwardBase");
		pass.State.LOD = 321;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Name \"LegacyForward\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(CountOccurrences(exportedShader, "Name \"")).IsEqualTo(1);
		await Assert.That(exportedShader.Contains("Tags { \"LightMode\" = \"ForwardBase\" }", StringComparison.Ordinal)).IsTrue();
		int lodIndex = exportedShader.IndexOf("LOD 321", StringComparison.Ordinal);
		int passIndex = exportedShader.IndexOf("\n\t\tPass", StringComparison.Ordinal);
		await Assert.That(lodIndex).IsGreaterThanOrEqualTo(0);
		await Assert.That(passIndex).IsGreaterThan(lodIndex);
	}

	[Test]
	public async Task DummyShaderMergesPassAndStateTagsAndAvoidsDuplicateNames()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		ISerializedSubShader subShader = shader.ParsedForm!.SubShaders.AddNew();
		subShader.LOD = 100;
		var pass = subShader.Passes.AddNew();
		pass.Name_R = "CurrentForward";
		pass.State.Name_R = "LegacyForward";
		pass.State.LOD = 321;
		pass.State.Tags.Tags.Add("StateTag", "Retained");
		pass.State.Tags.Tags.Add("Conflict", "StateValue");
		pass.Tags.Tags.Add("Conflict", "PassValue");
		pass.Tags.Tags.Add("PassTag", "Retained");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Name \"CurrentForward\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("LegacyForward", StringComparison.Ordinal)).IsFalse();
		await Assert.That(CountOccurrences(exportedShader, "Name \"")).IsEqualTo(1);
		await Assert.That(exportedShader.Contains("Tags { \"StateTag\" = \"Retained\" \"Conflict\" = \"PassValue\" \"PassTag\" = \"Retained\" }", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("LOD 100", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Serialized pass state LOD 321 cannot be represented separately because ShaderLab LOD is SubShader-scoped.", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task DummyShaderPreservesParsedTagsAndBlendState()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		ISerializedShader parsedForm = shader.ParsedForm!;
		ISerializedSubShader subShader = parsedForm.SubShaders.AddNew();
		subShader.LOD = 321;
		subShader.Tags.Tags.Add("Queue", "Transparent");
		subShader.Tags.Tags.Add("RenderType", "Transparent");

		var pass = subShader.Passes.AddNew();
		pass.Tags.Tags.Add("LightMode", "ForwardBase");
		pass.State.RtBlend0.SourceBlend.Value = 5;
		pass.State.RtBlend0.DestinationBlend.Value = 10;
		pass.State.RtBlend0.SourceBlendAlpha.Value = 1;
		pass.State.RtBlend0.DestinationBlendAlpha.Value = 10;
		pass.State.RtBlend0.BlendOp.Value = 1;
		pass.State.ZWrite.Value = 0;
		pass.State.Culling.Value = 0;
		pass.State.AlphaToMask.Value = 1;
		pass.State.StencilOp.Pass.Value = 3;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("ASSET_RIPPER_", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("\"Queue\" = \"Transparent\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"RenderType\" = \"Transparent\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"RenderType\" = \"Opaque\"", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("LOD 321", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"LightMode\" = \"ForwardBase\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("ZWrite Off", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Cull Off", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("BlendOp Sub", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("AlphaToMask On", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Pass IncrSat", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task DummyShaderBindsFlaggedMainTextureAndColorPropertiesByTheirSerializedNames()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var properties = shader.ParsedForm!.PropInfo.Props;

		var mainTexture = properties.AddNew();
		mainTexture.Name = "_BaseMap";
		mainTexture.Type = (int)SerializedPropertyType.Texture;
		mainTexture.Flags = (uint)SerializedPropertyFlag.MainTexture;
		mainTexture.DefTexture.TexDim = 2;
		var legacyTexture = properties.AddNew();
		legacyTexture.Name = "_MainTex";
		legacyTexture.Type = (int)SerializedPropertyType.Texture;
		legacyTexture.DefTexture.TexDim = 3;

		var mainColor = properties.AddNew();
		mainColor.Name = "_BaseColor";
		mainColor.Type = (int)SerializedPropertyType.Color;
		mainColor.Flags = (uint)SerializedPropertyFlag.MainColor;
		var legacyColor = properties.AddNew();
		legacyColor.Name = "_Color";
		legacyColor.Type = (int)SerializedPropertyType.Color;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Texture2D<float4> _BaseMap;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("SamplerState sampler_BaseMap;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("_BaseMap.Sample(sampler_BaseMap", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("float4 _BaseColor;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("return _BaseMap.Sample(sampler_BaseMap, input.uv.xy) * _BaseColor;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Texture2D<float4> _MainTex;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("float4 _Color;", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderPreservesAllParsedSubShadersAndPasses()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		ISerializedShader parsedForm = shader.ParsedForm!;

		ISerializedSubShader firstSubShader = parsedForm.SubShaders.AddNew();
		firstSubShader.LOD = 111;
		firstSubShader.Tags.Tags.Add("RenderType", "Opaque");
		var firstPass = firstSubShader.Passes.AddNew();
		firstPass.Tags.Tags.Add("LightMode", "ForwardBase");
		firstPass.State.Culling.Value = 0;
		var secondPass = firstSubShader.Passes.AddNew();
		secondPass.Tags.Tags.Add("LightMode", "ShadowCaster");
		secondPass.State.ZWrite.Value = 0;

		ISerializedSubShader secondSubShader = parsedForm.SubShaders.AddNew();
		secondSubShader.LOD = 456;
		secondSubShader.Tags.Tags.Add("Queue", "Transparent");
		var thirdPass = secondSubShader.Passes.AddNew();
		thirdPass.Tags.Tags.Add("LightMode", "UniversalForward");
		thirdPass.State.Culling.Value = 1;

		ISerializedSubShader emptySubShader = parsedForm.SubShaders.AddNew();
		emptySubShader.LOD = 789;
		emptySubShader.Tags.Tags.Add("Queue", "Geometry");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(CountOccurrences(exportedShader, "SubShader{")).IsEqualTo(3);
		await Assert.That(CountOccurrences(exportedShader, "\n\t\tPass")).IsEqualTo(3);
		await Assert.That(exportedShader.Contains("LOD 111", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("LOD 456", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("LOD 789", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"RenderType\" = \"Opaque\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"Queue\" = \"Transparent\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"Queue\" = \"Geometry\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"LightMode\" = \"ForwardBase\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"LightMode\" = \"ShadowCaster\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\"LightMode\" = \"UniversalForward\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Cull Off", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("ZWrite Off", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Cull Front", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("ASSET_RIPPER_", StringComparison.Ordinal)).IsFalse();

		int emptySubShaderIndex = exportedShader.LastIndexOf("SubShader{", StringComparison.Ordinal);
		string exportedEmptySubShader = exportedShader[emptySubShaderIndex..];
		await Assert.That(CountOccurrences(exportedEmptySubShader, "\n\t\tPass")).IsEqualTo(0);
	}

	[Test]
	[Arguments("Hidden/Original/FORWARD", "Hidden/Original/FORWARD")]
	[Arguments("Hidden/\"Original\"/FORWARD", "Hidden/\\\"Original\\\"/FORWARD")]
	public async Task DummyShaderPreservesUsePassReference(string useName, string escapedUseName)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var pass = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew();
		pass.Type = (int)SerializedPassType.UsePass;
		pass.UseName = useName;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains($"UsePass \"{escapedUseName}\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(CountOccurrences(exportedShader, "\n\t\tPass")).IsEqualTo(0);
		await Assert.That(exportedShader.Contains("HLSLPROGRAM", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("ASSET_RIPPER_", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	[Arguments("", "")]
	[Arguments("_GrabTexture", "_GrabTexture")]
	[Arguments("_Grab\\\"Texture", "_Grab\\\\\\\"Texture")]
	public async Task DummyShaderPreservesGrabPassTextureAndTags(string textureName, string escapedTextureName)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var pass = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew();
		pass.Type = (int)SerializedPassType.GrabPass;
		pass.TextureName = textureName;
		pass.Tags.Tags.Add("LightMode", "Always");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();
		string textureDeclaration = textureName.Length == 0
			? string.Empty
			: $"\t\t\t\"{escapedTextureName}\"\n";

		await Assert.That(exportedShader.Contains($"GrabPass\n\t\t{{\n{textureDeclaration}\t\t\tTags {{ \"LightMode\" = \"Always\" }}\n\t\t}}", StringComparison.Ordinal)).IsTrue();
		await Assert.That(CountOccurrences(exportedShader, "\n\t\tPass")).IsEqualTo(0);
		await Assert.That(exportedShader.Contains("HLSLPROGRAM", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("ASSET_RIPPER_", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderPreservesMixedPassOrder()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		ISerializedSubShader subShader = shader.ParsedForm!.SubShaders.AddNew();
		subShader.Passes.AddNew().Tags.Tags.Add("LightMode", "ForwardBase");
		var usePass = subShader.Passes.AddNew();
		usePass.Type = (int)SerializedPassType.UsePass;
		usePass.UseName = "Hidden/Original/SHADOWCASTER";
		var grabPass = subShader.Passes.AddNew();
		grabPass.Type = (int)SerializedPassType.GrabPass;
		grabPass.TextureName = "_SceneColor";
		subShader.Passes.AddNew().Tags.Tags.Add("LightMode", "ForwardAdd");

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();
		int forwardBaseIndex = exportedShader.IndexOf("\"LightMode\" = \"ForwardBase\"", StringComparison.Ordinal);
		int usePassIndex = exportedShader.IndexOf("UsePass \"Hidden/Original/SHADOWCASTER\"", StringComparison.Ordinal);
		int grabPassIndex = exportedShader.IndexOf("GrabPass", StringComparison.Ordinal);
		int forwardAddIndex = exportedShader.IndexOf("\"LightMode\" = \"ForwardAdd\"", StringComparison.Ordinal);

		await Assert.That(forwardBaseIndex).IsGreaterThanOrEqualTo(0);
		await Assert.That(usePassIndex).IsGreaterThan(forwardBaseIndex);
		await Assert.That(grabPassIndex).IsGreaterThan(usePassIndex);
		await Assert.That(forwardAddIndex).IsGreaterThan(grabPassIndex);
		await Assert.That(CountOccurrences(exportedShader, "\n\t\tPass")).IsEqualTo(2);
	}

	[Test]
	public async Task DummyShaderDocumentsUnsupportedPassWithoutInventingAProgram()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().Type = int.MaxValue;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized pass type 2147483647 was omitted.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(CountOccurrences(exportedShader, "\n\t\tPass")).IsEqualTo(0);
		await Assert.That(exportedShader.Contains("HLSLPROGRAM", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderWithoutParsedSubShadersUsesOneFallbackPass()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(CountOccurrences(exportedShader, "SubShader{")).IsEqualTo(1);
		await Assert.That(CountOccurrences(exportedShader, "\n\t\tPass")).IsEqualTo(1);
		await Assert.That(exportedShader.Contains("LOD 200", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("ASSET_RIPPER_", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderDocumentsFogAndLightingForProgrammablePasses()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.Lighting = true;
		state.FogMode = (int)FogMode.Linear;
		state.FogColor.X.Value = 0.25f;
		state.FogColor.Y.Value = 0.5f;
		state.FogColor.Z.Value = 0.75f;
		state.FogColor.W.Value = 1.0f;
		state.FogStart.Value = 2.5f;
		state.FogEnd.Value = 100.0f;
		state.Conservative!.Value = 1.0f;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("// Serialized Lighting On is retained as a comment because this pass uses HLSLPROGRAM.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("// Serialized Fog Linear, Color (0.25, 0.5, 0.75, 1), Range 2.5, 100 is retained as a comment because HLSLPROGRAM passes do not apply ShaderLab Fog state.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\n\t\t\tFog {", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("Conservative True", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task DummyShaderPreservesExponentialFogDensityAndPropertyReference()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.FogMode = (int)FogMode.Exp2;
		state.FogColor.Name = "_FogTint";
		state.FogDensity.Value = 0.125f;
		state.Conservative!.Name = "_UseConservativeRaster";

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("// Serialized Fog Exp2, Color [_FogTint], Density 0.125 is retained as a comment because HLSLPROGRAM passes do not apply ShaderLab Fog state.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\n\t\t\tFog {", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("Conservative property [_UseConservativeRaster] is retained as a comment.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Conservative False", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task DummyShaderPreservesDisabledFogAndConservativeState()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.FogMode = (int)FogMode.Off;
		state.Conservative!.Value = 0.0f;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("// Serialized Fog Off is retained as a comment because HLSLPROGRAM passes do not apply ShaderLab Fog state.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\n\t\t\tFog Off", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("Conservative False", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Color (", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderPreservesNamedStencilOperationsWithDefaultNumericValues()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.StencilOp.Comp.Name = "_StencilComp";
		state.StencilOpFront.Pass.Name = "_FrontStencilPass";

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Stencil {", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Comp [_StencilComp]", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("PassFront [_FrontStencilPass]", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task DummyShaderRejectsUnsafeNamedRenderStateReferences()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.StencilOp.Comp.Name = "_Bad] ZWrite Off\nInjected";

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("[_Bad] ZWrite Off", StringComparison.Ordinal)).IsFalse();
		await Assert.That(exportedShader.Contains("Unsupported serialized Comp value", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\nInjected", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderDoesNotInventFogSyntaxForUnknownFogMode()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State.FogMode = (int)FogMode.Count;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized fog mode 4 was omitted.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Mode Count", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderDocumentsUnsupportedFixedFunctionEnumValues()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.Culling.Value = 123;
		state.RtBlend0.SourceBlend.Value = 123;
		state.StencilOp.Comp.Value = 123;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("Unsupported serialized Cull value 123 was omitted.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Unsupported serialized Blend factors were omitted", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("Unsupported serialized Comp value 123 was omitted.", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task DummyShaderDocumentsModernFogStateWithoutEmittingIgnoredCommands()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 3, 0));
		IShader shader = collection.CreateShader()!;
		var state = shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State;
		state.FogMode = (int)FogMode.Linear;
		state.FogStart.Value = 5.0f;
		state.FogEnd.Value = 80.0f;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("// Serialized Fog Linear, Color (0, 0, 0, 0), Range 5, 80 is retained as a comment because HLSLPROGRAM passes do not apply ShaderLab Fog state.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\n\t\t\tFog Global", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task DummyShaderDocumentsModernFogOffWithoutEmittingIgnoredCommands()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2022, 3, 0));
		IShader shader = collection.CreateShader()!;
		shader.ParsedForm!.SubShaders.AddNew().Passes.AddNew().State.FogMode = (int)FogMode.Off;

		using StringWriter writer = new();
		await Assert.That(DummyShaderTextExporter.ExportShader(shader, writer)).IsTrue();
		string exportedShader = writer.ToString();

		await Assert.That(exportedShader.Contains("// Serialized Fog Off is retained as a comment because HLSLPROGRAM passes do not apply ShaderLab Fog state.", StringComparison.Ordinal)).IsTrue();
		await Assert.That(exportedShader.Contains("\n\t\t\tFog Off", StringComparison.Ordinal)).IsFalse();
	}

	private static int CountOccurrences(string text, string value) => text.Split(value, StringSplitOptions.None).Length - 1;
}
