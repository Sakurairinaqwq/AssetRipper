using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader.SerializedShader;
using AssetRipper.SourceGenerated.Subclasses.SerializedPass;
using AssetRipper.SourceGenerated.Subclasses.SerializedShader;
using AssetRipper.SourceGenerated.Subclasses.SerializedShaderRTBlendState;
using AssetRipper.SourceGenerated.Subclasses.SerializedShaderState;
using AssetRipper.SourceGenerated.Subclasses.SerializedShaderFloatValue;
using AssetRipper.SourceGenerated.Subclasses.SerializedStencilOp;
using AssetRipper.SourceGenerated.Subclasses.SerializedSubShader;
using System.Globalization;
using System.Text;

namespace AssetRipper.Export.UnityProjects.Shaders;

/// <summary>
/// Copies SubShader and Pass structure, tags, LOD, and supported render state into fallback text.
/// HLSL-ignored fog and lighting settings are retained as comments. Shader programs are approximated by the selected template.
/// </summary>
internal static class ParsedShaderRenderStateExporter
{
	private const string SubShaderTagsToken = "{{ASSET_RIPPER_SUBSHADER_TAGS}}";
	private const string SubShaderLodToken = "{{ASSET_RIPPER_SUBSHADER_LOD}}";
	private const string PassNameToken = "{{ASSET_RIPPER_PASS_NAME}}";
	private const string PassTagsToken = "{{ASSET_RIPPER_PASS_TAGS}}";
	private const string PassStateToken = "{{ASSET_RIPPER_PASS_STATE}}";
	private const string SubShaderBeginToken = "{{ASSET_RIPPER_SUBSHADER_BEGIN}}";
	private const string SubShaderEndToken = "{{ASSET_RIPPER_SUBSHADER_END}}";
	private const string PassBeginToken = "{{ASSET_RIPPER_PASS_BEGIN}}";
	private const string PassEndToken = "{{ASSET_RIPPER_PASS_END}}";

	public static string Apply(IShader shader, string template)
	{
		ISerializedShader? parsedForm = shader.Has_ParsedForm() ? shader.ParsedForm : null;
		if (!TryExtractBlock(template, SubShaderBeginToken, SubShaderEndToken, out string subShaderTemplate, out string templateWithoutSubShaderBlock)
			|| !TryExtractBlock(subShaderTemplate, PassBeginToken, PassEndToken, out string passTemplate, out string subShaderTemplateWithoutPassBlock))
		{
			return template;
		}

		StringBuilder subShaders = new();
		int subShaderCount = parsedForm?.SubShaders.Count ?? 0;
		for (int subShaderIndex = 0; subShaderIndex < Math.Max(subShaderCount, 1); subShaderIndex++)
		{
			ISerializedSubShader? subShader = subShaderCount > 0 ? parsedForm!.SubShaders[subShaderIndex] : null;
			int subShaderLod = GetSubShaderLod(subShader);
			StringBuilder passes = new();
			int passCount = subShader is null ? 1 : subShader.Passes.Count;
			for (int passIndex = 0; passIndex < passCount; passIndex++)
			{
				ISerializedPass? pass = subShader is null ? null : subShader.Passes[passIndex];
				passes.Append(FormatPass(pass, passTemplate, subShaderLod));
			}

			string renderedSubShader = subShaderTemplateWithoutPassBlock
				.Replace(SubShaderTagsToken, subShader is null ? string.Empty : FormatTags(subShader.Tags.Tags), StringComparison.Ordinal)
				.Replace(SubShaderLodToken, subShaderLod.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
			subShaders.Append(ReplaceBlockContents(renderedSubShader, PassBeginToken, PassEndToken, passes.ToString()));
		}

		return ReplaceBlockContents(templateWithoutSubShaderBlock, SubShaderBeginToken, SubShaderEndToken, subShaders.ToString());
	}

	private static int GetSubShaderLod(ISerializedSubShader? subShader)
	{
		if (subShader is null)
		{
			return 200;
		}
		if (subShader.LOD != 0)
		{
			return subShader.LOD;
		}

		int stateLod = 0;
		foreach (ISerializedPass pass in subShader.Passes)
		{
			if (pass.GetType_() != SerializedPassType.Pass || pass.State.LOD == 0)
			{
				continue;
			}

			if (stateLod == 0)
			{
				stateLod = pass.State.LOD;
			}
			else if (stateLod != pass.State.LOD)
			{
				return 0;
			}
		}

		return stateLod;
	}

	private static string FormatPass(ISerializedPass? pass, string passTemplate, int subShaderLod)
	{
		return (pass?.GetType_() ?? SerializedPassType.Pass) switch
		{
			SerializedPassType.Pass => passTemplate
				.Replace(PassNameToken, FormatPassName(pass), StringComparison.Ordinal)
				.Replace(PassTagsToken, pass is null ? string.Empty : FormatPassTags(pass), StringComparison.Ordinal)
				.Replace(PassStateToken, pass is null ? string.Empty : FormatState(pass.State, subShaderLod), StringComparison.Ordinal),
			SerializedPassType.UsePass => $"\n\t\tUsePass \"{Escape(pass!.UseName.String)}\"\n\t\t",
			SerializedPassType.GrabPass => FormatGrabPass(pass!),
			_ => $"\n\t\t// Unsupported serialized pass type {pass!.Type.ToString(CultureInfo.InvariantCulture)} was omitted.\n\t\t",
		};
	}

	private static string FormatPassName(ISerializedPass? pass)
	{
		if (pass is null)
		{
			return string.Empty;
		}

		string passName = pass.Name_R.String;
		string stateName = pass.State.Name_R.String;
		string name = IsSerializedName(passName) ? passName : stateName;
		return IsSerializedName(name) ? $"Name \"{Escape(name)}\"" : string.Empty;
	}

	private static bool IsSerializedName(string name) => name is not "" and not "<noninit>";

	private static string FormatPassTags(ISerializedPass pass)
	{
		List<KeyValuePair<Utf8String, Utf8String>> tags = [];
		foreach (KeyValuePair<Utf8String, Utf8String> stateTag in pass.State.Tags.Tags)
		{
			tags.Add(stateTag);
		}

		foreach (KeyValuePair<Utf8String, Utf8String> passTag in pass.Tags.Tags)
		{
			int existingIndex = tags.FindIndex(tag => tag.Key.String == passTag.Key.String);
			if (existingIndex >= 0)
			{
				// The SerializedPass tag map is the newer source when both fields contain the same key.
				tags[existingIndex] = passTag;
			}
			else
			{
				tags.Add(passTag);
			}
		}

		return FormatTags(tags);
	}

	private static string FormatGrabPass(ISerializedPass pass)
	{
		StringBuilder builder = new("\n\t\tGrabPass\n\t\t{\n");
		if (pass.TextureName != string.Empty)
		{
			builder.Append("\t\t\t\"").Append(Escape(pass.TextureName.String)).Append("\"\n");
		}
		if (pass.Tags.Tags.Count > 0)
		{
			builder.Append("\t\t\t").Append(FormatTags(pass.Tags.Tags)).Append('\n');
		}
		return builder.Append("\t\t}\n\t\t").ToString();
	}

	private static bool TryExtractBlock(string text, string beginToken, string endToken, out string block, out string textWithoutBlock)
	{
		int beginIndex = text.IndexOf(beginToken, StringComparison.Ordinal);
		if (beginIndex < 0)
		{
			block = string.Empty;
			textWithoutBlock = text;
			return false;
		}

		int contentStart = beginIndex + beginToken.Length;
		int endIndex = text.IndexOf(endToken, contentStart, StringComparison.Ordinal);
		if (endIndex < 0)
		{
			block = string.Empty;
			textWithoutBlock = text;
			return false;
		}

		block = text[contentStart..endIndex];
		textWithoutBlock = text.Remove(contentStart, endIndex - contentStart);
		return true;
	}

	private static string ReplaceBlockContents(string text, string beginToken, string endToken, string replacement)
	{
		int beginIndex = text.IndexOf(beginToken, StringComparison.Ordinal);
		int endIndex = text.IndexOf(endToken, beginIndex + beginToken.Length, StringComparison.Ordinal);
		if (beginIndex < 0 || endIndex < 0)
		{
			return text;
		}

		int afterEnd = endIndex + endToken.Length;
		return string.Concat(text[..beginIndex], replacement, text[afterEnd..]);
	}

	private static string FormatTags(IEnumerable<KeyValuePair<Utf8String, Utf8String>> tags)
	{
		StringBuilder builder = new("Tags {");
		foreach (KeyValuePair<Utf8String, Utf8String> tag in tags)
		{
			builder.Append(" \"").Append(Escape(tag.Key.String)).Append("\" = \"").Append(Escape(tag.Value.String)).Append('\"');
		}
		return builder.Append(" }").ToString();
	}

	private static string FormatState(ISerializedShaderState state, int subShaderLod)
	{
		List<string> lines = [];
		lines.Add($"// Serialized Lighting {state.LightingValue} is retained as a comment because this pass uses HLSLPROGRAM.");
		if (state.LOD != 0 && state.LOD != subShaderLod)
		{
			lines.Add($"// Serialized pass state LOD {state.LOD.ToString(CultureInfo.InvariantCulture)} cannot be represented separately because ShaderLab LOD is SubShader-scoped.");
		}
		AddEnumStateCommand<CullMode>(lines, "Cull", state.Culling, FormatCullMode);
		AddEnumStateCommand<ZWrite>(lines, "ZWrite", state.ZWrite, FormatZWrite);
		AddEnumStateCommand<ZTest>(lines, "ZTest", state.ZTest, FormatZTest);
		AddFogState(lines, state);

		if (state.Conservative is { } conservative)
		{
			string value = conservative.Value == 0 ? "False" : "True";
			if (conservative.HasName)
			{
				lines.Add($"// Conservative property [{EscapeComment(conservative.Name.String)}] is retained as a comment.");
			}
			lines.Add($"Conservative {value}");
		}

		if (state.Has_ZClip() && state.ZClip is not null)
		{
			AddEnumStateCommand<ZClip>(lines, "ZClip", state.ZClip, FormatZClip);
		}

		if (state.AlphaToMask.Value != 0 || state.AlphaToMask.HasName)
		{
			string value = state.AlphaToMask.HasName
				? state.AlphaToMask.GetNameOrFloatString()
				: state.AlphaToMask.Value == 0 ? "Off" : "On";
			lines.Add($"AlphaToMask {value}");
		}

		AddBlendState(lines, state.RtBlend0, null);
		if (state.RtSeparateBlend)
		{
			AddBlendState(lines, state.RtBlend1, 1);
			AddBlendState(lines, state.RtBlend2, 2);
			AddBlendState(lines, state.RtBlend3, 3);
			AddBlendState(lines, state.RtBlend4, 4);
			AddBlendState(lines, state.RtBlend5, 5);
			AddBlendState(lines, state.RtBlend6, 6);
			AddBlendState(lines, state.RtBlend7, 7);
		}

		if (state.OffsetFactor.Value != 0 || state.OffsetUnits.Value != 0 || state.OffsetFactor.HasName || state.OffsetUnits.HasName)
		{
			lines.Add($"Offset {state.OffsetFactor.GetNameOrFloatString()}, {state.OffsetUnits.GetNameOrFloatString()}");
		}

		if (!state.StencilIsDefault || !state.StencilRefIsDefault || !state.StencilReadMaskIsDefault || !state.StencilWriteMaskIsDefault
			|| HasNamedStencilValues(state))
		{
			lines.Add("Stencil {");
			lines.Add($"\tRef {state.StencilRef.GetNameOrFloatString()}");
			lines.Add($"\tReadMask {state.StencilReadMask.GetNameOrFloatString()}");
			lines.Add($"\tWriteMask {state.StencilWriteMask.GetNameOrFloatString()}");
			AddStencilOp(lines, state.StencilOp, string.Empty);
			AddStencilOp(lines, state.StencilOpFront, "Front");
			AddStencilOp(lines, state.StencilOpBack, "Back");
			lines.Add("}");
		}

		return string.Join(Environment.NewLine + "\t\t\t", lines);
	}

	private static bool HasNamedStencilValues(ISerializedShaderState state)
	{
		return ContainsNamedStencilValue(state.StencilOp)
			|| ContainsNamedStencilValue(state.StencilOpFront)
			|| ContainsNamedStencilValue(state.StencilOpBack);

		static bool ContainsNamedStencilValue(ISerializedStencilOp stencilOp) =>
			stencilOp.Pass.HasName || stencilOp.Fail.HasName || stencilOp.ZFail.HasName || stencilOp.Comp.HasName;
	}

	private static void AddFogState(List<string> lines, ISerializedShaderState state)
	{
		FogMode mode = state.FogModeValue;
		string? modeName = mode switch
		{
			FogMode.Off or FogMode.Linear or FogMode.Exp or FogMode.Exp2 => mode.ToString(),
			_ => null,
		};
		if (modeName is null)
		{
			lines.Add($"// Unsupported serialized fog mode {state.FogMode.ToString(CultureInfo.InvariantCulture)} was omitted.");
			return;
		}

		string details = mode switch
		{
			FogMode.Linear => $"Color {state.FogColor.GetNameOrVectorString()}, Range {state.FogStart.GetNameOrFloatString()}, {state.FogEnd.GetNameOrFloatString()}",
			FogMode.Exp or FogMode.Exp2 => $"Color {state.FogColor.GetNameOrVectorString()}, Density {state.FogDensity.GetNameOrFloatString()}",
			_ => string.Empty,
		};
		string stateDescription = details.Length == 0 ? modeName : $"{modeName}, {EscapeComment(details)}";
		lines.Add($"// Serialized Fog {stateDescription} is retained as a comment because HLSLPROGRAM passes do not apply ShaderLab Fog state.");
	}

	private static string EscapeComment(string value)
	{
		return value.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
	}

	private static void AddBlendState(List<string> lines, ISerializedShaderRTBlendState state, int? renderTarget)
	{
		string target = renderTarget is int index ? $" {index}" : string.Empty;
		string? sourceBlend = FormatEnum<BlendMode>(state.SourceBlend, FormatBlendMode);
		string? destinationBlend = FormatEnum<BlendMode>(state.DestinationBlend, FormatBlendMode);
		string? sourceBlendAlpha = FormatEnum<BlendMode>(state.SourceBlendAlpha, FormatBlendMode);
		string? destinationBlendAlpha = FormatEnum<BlendMode>(state.DestinationBlendAlpha, FormatBlendMode);
		bool hasBlend = state.SrcBlendValue != BlendMode.One
			|| state.DestBlendValue != BlendMode.Zero
			|| state.SrcBlendAlphaValue != BlendMode.One
			|| state.DestBlendAlphaValue != BlendMode.Zero
			|| state.SourceBlend.HasName
			|| state.DestinationBlend.HasName
			|| state.SourceBlendAlpha.HasName
			|| state.DestinationBlendAlpha.HasName;
		if (hasBlend && sourceBlend is not null && destinationBlend is not null && sourceBlendAlpha is not null && destinationBlendAlpha is not null)
		{
			string alphaFactors = sourceBlend == sourceBlendAlpha && destinationBlend == destinationBlendAlpha
				? string.Empty
				: $", {sourceBlendAlpha} {destinationBlendAlpha}";
			lines.Add($"Blend{target} {sourceBlend} {destinationBlend}{alphaFactors}");
		}
		else if (hasBlend)
		{
			lines.Add($"// Unsupported serialized Blend{target} factors were omitted (source {state.SourceBlend.Value.ToStringInvariant()}, destination {state.DestinationBlend.Value.ToStringInvariant()}, source alpha {state.SourceBlendAlpha.Value.ToStringInvariant()}, destination alpha {state.DestinationBlendAlpha.Value.ToStringInvariant()}).");
		}

		string? blendOp = FormatEnum<BlendOp>(state.BlendOp, FormatBlendOp);
		string? blendOpAlpha = FormatEnum<BlendOp>(state.BlendOpAlpha, FormatBlendOp);
		if (state.BlendOpValue != BlendOp.Add || state.BlendOpAlphaValue != BlendOp.Add || state.BlendOp.HasName || state.BlendOpAlpha.HasName)
		{
			if (blendOp is not null && blendOpAlpha is not null)
			{
				string alphaOperation = blendOp == blendOpAlpha ? string.Empty : $", {blendOpAlpha}";
				lines.Add($"BlendOp{target} {blendOp}{alphaOperation}");
			}
			else
			{
				lines.Add($"// Unsupported serialized BlendOp{target} values were omitted (color {state.BlendOp.Value.ToStringInvariant()}, alpha {state.BlendOpAlpha.Value.ToStringInvariant()}).");
			}
		}

		if (state.ColMaskValue != ColorWriteMask.All || state.ColMask.HasName)
		{
			string? mask = state.ColMask.HasName ? $"[{state.ColMask.Name}]" : FormatColorMask(state.ColMaskValue);
			if (mask is not null)
			{
				lines.Add($"ColorMask {mask}{target}");
			}
		}
	}

	private static void AddStencilOp(List<string> lines, ISerializedStencilOp stencilOp, string face)
	{
		AddEnumStateCommand<StencilComp>(lines, $"\tComp{face}", stencilOp.Comp, FormatStencilComp);
		AddEnumStateCommand<StencilOp>(lines, $"\tPass{face}", stencilOp.Pass, FormatStencilOp);
		AddEnumStateCommand<StencilOp>(lines, $"\tFail{face}", stencilOp.Fail, FormatStencilOp);
		AddEnumStateCommand<StencilOp>(lines, $"\tZFail{face}", stencilOp.ZFail, FormatStencilOp);
	}

	private static string? FormatColorMask(ColorWriteMask mask)
	{
		if (mask == ColorWriteMask.None)
		{
			return "0";
		}

		StringBuilder builder = new(4);
		if ((mask & ColorWriteMask.Red) != 0) builder.Append('R');
		if ((mask & ColorWriteMask.Green) != 0) builder.Append('G');
		if ((mask & ColorWriteMask.Blue) != 0) builder.Append('B');
		if ((mask & ColorWriteMask.Alpha) != 0) builder.Append('A');
		return builder.Length == 0 ? null : builder.ToString();
	}

	private static string? FormatEnum<T>(ISerializedShaderFloatValue value, Func<T, string?> formatter) where T : unmanaged, Enum
	{
		if (value.HasName)
		{
			return IsSafeShaderLabReference(value.Name.String) ? $"[{value.Name}]" : null;
		}
		return formatter(value.GetValue<T>());
	}

	private static bool IsSafeShaderLabReference(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return false;
		}

		foreach (char character in value)
		{
			if (!(char.IsLetterOrDigit(character) || character is '_' or '$'))
			{
				return false;
			}
		}
		return true;
	}

	private static string? FormatBlendMode(BlendMode value) => value switch
	{
		BlendMode.Zero or BlendMode.One or BlendMode.DstColor or BlendMode.SrcColor or BlendMode.OneMinusDstColor
			or BlendMode.SrcAlpha or BlendMode.OneMinusSrcColor or BlendMode.DstAlpha or BlendMode.OneMinusDstAlpha
			or BlendMode.SrcAlphaSaturate or BlendMode.OneMinusSrcAlpha => value.ToString(),
		_ => null,
	};

	private static string? FormatBlendOp(BlendOp value) => value switch
	{
		BlendOp.Add or BlendOp.Sub or BlendOp.RevSub or BlendOp.Min or BlendOp.Max or BlendOp.LogicalClear
			or BlendOp.LogicalSet or BlendOp.LogicalCopy or BlendOp.LogicalCopyInverted or BlendOp.LogicalNoop
			or BlendOp.LogicalInvert or BlendOp.LogicalAnd or BlendOp.LogicalNand or BlendOp.LogicalOr or BlendOp.LogicalNor
			or BlendOp.LogicalXor or BlendOp.LogicalAndReverse or BlendOp.LogicalAndInverted or BlendOp.LogicalOrReverse
			or BlendOp.LogicalOrInverted or BlendOp.LogicalEquivalence or BlendOp.Multiply or BlendOp.Screen or BlendOp.Overlay or BlendOp.Darken
			or BlendOp.Lighten or BlendOp.ColorDodge or BlendOp.ColorBurn or BlendOp.HardLight or BlendOp.SoftLight
			or BlendOp.Difference or BlendOp.Exclusion or BlendOp.HSLHue or BlendOp.HSLSaturation or BlendOp.HSLColor
			or BlendOp.HSLLuminosity => value == BlendOp.LogicalEquivalence ? "LogicalEquiv" : value.ToString(),
		_ => null,
	};

	private static string? FormatCullMode(CullMode value) => value is CullMode.Off or CullMode.Front or CullMode.Back ? value.ToString() : null;

	private static string? FormatZWrite(ZWrite value) => value is ZWrite.Off or ZWrite.On ? value.ToString() : null;

	private static string? FormatZClip(ZClip value) => value is ZClip.Off or ZClip.On ? value.ToString() : null;

	private static string? FormatZTest(ZTest value) => value switch
	{
		ZTest.Disabled => "Off",
		ZTest.Never or ZTest.Less or ZTest.Equal or ZTest.LEqual or ZTest.Greater or ZTest.NotEqual or ZTest.GEqual or ZTest.Always => value.ToString(),
		_ => null,
	};

	private static string? FormatStencilComp(StencilComp value) => value switch
	{
		StencilComp.Disabled or StencilComp.Always => "Always",
		StencilComp.Never or StencilComp.Less or StencilComp.Equal or StencilComp.LEqual or StencilComp.Greater or StencilComp.NotEqual or StencilComp.GEqual => value.ToString(),
		_ => null,
	};

	private static string? FormatStencilOp(StencilOp value) => value switch
	{
		StencilOp.Keep or StencilOp.Zero or StencilOp.Replace or StencilOp.Invert => value.ToString(),
		StencilOp.IncrementSaturate => "IncrSat",
		StencilOp.DecrementSaturate => "DecrSat",
		StencilOp.IncrementWrap => "IncrWrap",
		StencilOp.DecrementWrap => "DecrWrap",
		_ => null,
	};

	private static void AddEnumStateCommand<T>(List<string> lines, string command, ISerializedShaderFloatValue value, Func<T, string?> formatter) where T : unmanaged, Enum
	{
		string? formattedValue = FormatEnum(value, formatter);
		if (formattedValue is not null)
		{
			lines.Add($"{command} {formattedValue}");
		}
		else
		{
			lines.Add($"// Unsupported serialized {command.Trim()} value {value.Value.ToStringInvariant()} was omitted.");
		}
	}

	private static string Escape(string value) => value
		.Replace("\\", "\\\\", StringComparison.Ordinal)
		.Replace("\"", "\\\"", StringComparison.Ordinal)
		.Replace("\r", "\\r", StringComparison.Ordinal)
		.Replace("\n", "\\n", StringComparison.Ordinal);
}
