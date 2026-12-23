using AssetRipper.Assets;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader.SerializedShader;
using AssetRipper.SourceGenerated.Subclasses.SerializedProperties;
using AssetRipper.SourceGenerated.Subclasses.SerializedProperty;
using System.Globalization;

namespace AssetRipper.Export.UnityProjects.Shaders;

public sealed class DummyShaderTextExporter : ShaderExporterBase
{
	// This uses CGPROGRAM instead of HLSLPROGRAM because the latter was supposedly introduced in Unity 5.6.
	// https://github.com/UnityCommunity/UnityReleaseNotes/blob/7b417b8ff64415e1e509d8c345b829c7cc11b650/5.6-Beta/5.6.0b1.txt#L143
	private static string FallbackDummyShader { get; } = """

			SubShader{
				Tags { "RenderType" = "Opaque" }
				LOD 200
				CGPROGRAM
		#pragma surface surf Lambert
		#pragma target 3.0
				sampler2D _MainTex;
				struct Input
				{
					float2 uv_MainTex;
				};
				void surf(Input IN, inout SurfaceOutput o)
				{
					float4 c = tex2D(_MainTex, IN.uv_MainTex);
					o.Albedo = c.rgb;
				}
				ENDCG
			}

		""".Replace("\r", "");

	public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
	{
		return ExportShader((IShader)asset, path, fileSystem);
	}

	public static bool ExportShader(IShader shader, string path, FileSystem fileSystem)
	{
		if (!CanExportShader(shader))
		{
			return false;
		}

		using Stream fileStream = fileSystem.File.Create(path);
		using InvariantStreamWriter writer = new(fileStream);
		return ExportShader(shader, writer);
	}

	private static bool CanExportShader(IShader shader)
	{
		if (shader.Has_ParsedForm())
		{
			return true;
		}

		return shader.Script?.String.Contains("SubShader", StringComparison.Ordinal) is true;
	}

	public static bool ExportShader(IShader shader, TextWriter writer)
	{
		// Technically, this outputs invalid shader code for Unity 5.5 because HLSLPROGRAM was not introduced until Unity 5.6.
		if (shader.Has_ParsedForm())
		{
			writer.Write($"Shader \"{EscapeShaderLabString(shader.ParsedForm.Name.String)}\" {{\n");
			Export(shader.ParsedForm.PropInfo, writer, shader.Collection.Version);

			TemplateShader templateShader = TemplateList.GetBestTemplate(shader);
			writer.Write("\t//DummyShaderTextExporter\n");
			if (templateShader != null)
			{
				writer.Write(ParsedShaderRenderStateExporter.Apply(shader, templateShader.GetShaderText(shader)));
			}
			else
			{
				writer.WriteIndent(1);
				writer.Write(ParsedShaderRenderStateExporter.Apply(shader, FallbackDummyShader));
			}
			writer.Write('\n');

			if (shader.ParsedForm.FallbackName != string.Empty)
			{
				writer.WriteIndent(1);
				writer.Write($"Fallback \"{EscapeShaderLabString(shader.ParsedForm.FallbackName.String)}\"\n");
			}
			if (shader.ParsedForm.CustomEditorName != string.Empty)
			{
				writer.WriteIndent(1);
				writer.Write($"//CustomEditor \"{EscapeComment(shader.ParsedForm.CustomEditorName.String)}\"\n");
			}
			writer.Write('}');
		}
		else
		{
			string header = shader.Script.String;
			int subshaderIndex = header.IndexOf("SubShader");
			if (subshaderIndex < 0)
			{
				return false;
			}
			writer.WriteString(header, 0, subshaderIndex);

			writer.Write("\t//DummyShaderTextExporter\n");
			writer.WriteIndent(1);
			writer.Write(FallbackDummyShader);

			writer.Write('}');
		}
		return true;
	}

	private static void Export(ISerializedProperties _this, TextWriter writer, UnityVersion version)
	{
		writer.WriteIndent(1);
		writer.Write("Properties {\n");
		foreach (ISerializedProperty prop in _this.Props)
		{
			Export(prop, writer, version);
		}
		writer.WriteIndent(1);
		writer.Write("}\n");
	}

	private static void Export(ISerializedProperty _this, TextWriter writer, UnityVersion version)
	{
		SerializedPropertyType propertyType = _this.GetType_();
		if (!IsSafePropertyName(_this.Name.String))
		{
			writer.WriteIndent(2);
			writer.WriteLine($"// Unsupported serialized shader property name '{EscapeComment(_this.Name.String)}'.");
			return;
		}
		foreach (Utf8String attribute in _this.Attributes)
		{
			if (!IsSafePropertyAttribute(attribute.String))
			{
				writer.WriteIndent(2);
				writer.WriteLine($"// Unsupported serialized shader property attribute '{EscapeComment(attribute.String)}' for property '{EscapeComment(_this.Name.String)}'.");
				return;
			}
		}
		if (propertyType == SerializedPropertyType.Texture && _this.DefTexture.TexDim is < 1 or > 6)
		{
			writer.WriteIndent(2);
			writer.WriteLine($"// Unsupported serialized shader texture dimension {_this.DefTexture.TexDim.ToString(CultureInfo.InvariantCulture)} for property '{EscapeComment(_this.Name.String)}'.");
			return;
		}
		if ((int)propertyType < (int)SerializedPropertyType.Color || (int)propertyType > (int)SerializedPropertyType.Int)
		{
			writer.WriteIndent(2);
			writer.WriteLine($"// Unsupported serialized shader property type {_this.Type.ToString(CultureInfo.InvariantCulture)} for property '{EscapeComment(_this.Name.String)}'.");
			return;
		}

		writer.WriteIndent(2);
		foreach (Utf8String attribute in _this.Attributes)
		{
			writer.Write($"[{attribute}] ");
		}
		SerializedPropertyFlag flags = (SerializedPropertyFlag)_this.Flags;
		if (flags.IsHideInInspector())
		{
			writer.Write("[HideInInspector] ");
		}
		if (flags.IsPerRendererData())
		{
			writer.Write("[PerRendererData] ");
		}
		if (flags.IsNoScaleOffset())
		{
			writer.Write("[NoScaleOffset] ");
		}
		if (flags.IsNormal())
		{
			writer.Write("[Normal] ");
		}
		if (flags.IsHDR())
		{
			writer.Write("[HDR] ");
		}
		if (flags.IsGamma())
		{
			writer.Write("[Gamma] ");
		}
		if (version.GreaterThanOrEquals(2019, 3) && (flags & SerializedPropertyFlag.MainTexture) != 0)
		{
			writer.Write("[MainTexture] ");
		}
		if (version.GreaterThanOrEquals(2019, 3) && (flags & SerializedPropertyFlag.MainColor) != 0)
		{
			writer.Write("[MainColor] ");
		}

		writer.Write($"{_this.Name} (\"{EscapeShaderLabString(_this.Description.String)}\", ");

		switch (propertyType)
		{
			case SerializedPropertyType.Color:
				writer.Write("Color");
				break;

			case SerializedPropertyType.Vector:
				writer.Write("Vector");
				break;

			case SerializedPropertyType.Float:
				writer.Write("Float");
				break;

			case SerializedPropertyType.Range:
				writer.Write($"Range({_this.DefValue_1_.ToStringInvariant()}, {_this.DefValue_2_.ToStringInvariant()})");
				break;

			case SerializedPropertyType.Texture:
				switch (_this.DefTexture.TexDim)
				{
					case 1:
						writer.Write("any");
						break;
					case 2:
						writer.Write("2D");
						break;
					case 3:
						writer.Write("3D");
						break;
					case 4:
						writer.Write("Cube");
						break;
					case 5:
						writer.Write("2DArray");
						break;
					case 6:
						writer.Write("CubeArray");
						break;
					default:
						writer.Write("any");
						break;

				}
				break;

			case SerializedPropertyType.Int:
				// ShaderLab added the Integer spelling in 2021.2. Earlier editors accept the legacy Int spelling.
				writer.Write(version.GreaterThanOrEquals(2021, 2) ? "Integer" : "Int");
				break;

			default:
				throw new NotSupportedException($"Serialized property type {_this.Type} isn't supported");
		}
		writer.Write(") = ");

		switch (propertyType)
		{
			case SerializedPropertyType.Color:
			case SerializedPropertyType.Vector:
				writer.Write($"({_this.DefValue_0_.ToStringInvariant()},{_this.DefValue_1_.ToStringInvariant()},{_this.DefValue_2_.ToStringInvariant()},{_this.DefValue_3_.ToStringInvariant()})");
				break;

			case SerializedPropertyType.Float:
			case SerializedPropertyType.Range:
			case SerializedPropertyType.Int:
				writer.Write(_this.DefValue_0_.ToStringInvariant());
				break;

			case SerializedPropertyType.Texture:
				writer.Write($"\"{EscapeShaderLabString(_this.DefTexture.DefaultName.String)}\" {{}}");
				break;

			default:
				break;
		}
		writer.Write('\n');
	}

	private static bool IsSafePropertyName(string value)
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

	private static bool IsSafePropertyAttribute(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return false;
		}

		foreach (char character in value)
		{
			if (character is '\r' or '\n' or '\0' or '[' or ']' or '/' or '\\' or '{' or '}' or ';')
			{
				return false;
			}
		}
		return true;
	}

	private static string EscapeComment(string value)
	{
		return value.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
	}

	private static string EscapeShaderLabString(string value)
	{
		return value
			.Replace("\\", "\\\\", StringComparison.Ordinal)
			.Replace("\"", "\\\"", StringComparison.Ordinal)
			.Replace("\r", "\\r", StringComparison.Ordinal)
			.Replace("\n", "\\n", StringComparison.Ordinal);
	}
}
