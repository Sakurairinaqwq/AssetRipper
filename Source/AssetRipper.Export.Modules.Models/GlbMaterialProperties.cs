using AssetRipper.SourceGenerated.Classes.ClassID_21;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader.SerializedShader;
using AssetRipper.SourceGenerated.Subclasses.ColorRGBAf;
using AssetRipper.SourceGenerated.Subclasses.SerializedProperty;
using AssetRipper.Primitives;
using System.Numerics;

namespace AssetRipper.Export.Modules.Models;

internal static class GlbMaterialProperties
{
	private static readonly string[] MainTextureNames = ["_MainTex", "_BaseMap", "texture", "Texture", "_Texture"];
	private static readonly string[] NormalTextureNames = ["_BumpMap", "_NormalMap", "_Normal", "Normal", "normal"];

	public static void GetTextures(IMaterial material, out ITexture2D? mainTexture, out ITexture2D? normalTexture)
	{
		ISerializedProperty? mainProperty = FindProperty(material, SerializedPropertyType.Texture, SerializedPropertyFlag.MainTexture);
		ISerializedProperty? normalProperty = FindProperty(material, SerializedPropertyType.Texture, SerializedPropertyFlag.Normal);
		mainTexture = mainProperty is null ? FindTexture(material, MainTextureNames) : FindTexture(material, mainProperty.Name.String);
		normalTexture = normalProperty is null ? FindTexture(material, NormalTextureNames) : FindTexture(material, normalProperty.Name.String);

		if (mainTexture is not null)
		{
			return;
		}

		foreach ((Utf8String name, var textureParameter) in material.GetTextureProperties())
		{
			if (NormalTextureNames.Contains(name.String, StringComparer.Ordinal) || name == normalProperty?.Name)
			{
				continue;
			}
			if (textureParameter.Texture.TryGetAsset(material.Collection) is ITexture2D texture)
			{
				mainTexture = texture;
				return;
			}
		}
	}

	public static bool TryGetBaseColor(IMaterial material, out Vector4 color)
	{
		ISerializedProperty? mainProperty = FindProperty(material, SerializedPropertyType.Color, SerializedPropertyFlag.MainColor);
		if (mainProperty is not null)
		{
			if (TryGetColor(material, mainProperty.Name.String, out color) && IsFinite(color))
			{
				return true;
			}
			color = new(mainProperty.DefValue_0_, mainProperty.DefValue_1_, mainProperty.DefValue_2_, mainProperty.DefValue_3_);
			return IsFinite(color);
		}

		if (TryGetColor(material, "_Color", out color) && IsFinite(color))
		{
			return true;
		}
		if (TryGetColor(material, "_BaseColor", out color) && IsFinite(color))
		{
			return true;
		}
		color = default;
		return false;
	}

	private static bool IsFinite(Vector4 value) =>
		float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);

	private static ISerializedProperty? FindProperty(IMaterial material, SerializedPropertyType type, SerializedPropertyFlag flag)
	{
		if (material.Shader_C21P?.ParsedForm is { } parsedForm)
		{
			foreach (ISerializedProperty property in parsedForm.PropInfo.Props)
			{
				if (property.GetType_() == type && ((SerializedPropertyFlag)property.Flags & flag) != 0)
				{
					return property;
				}
			}
		}
		return null;
	}

	private static ITexture2D? FindTexture(IMaterial material, string name) =>
		material.TryGetTextureProperty(name, out var property) ? property.Texture.TryGetAsset(material.Collection) as ITexture2D : null;

	private static ITexture2D? FindTexture(IMaterial material, IEnumerable<string> names)
	{
		foreach (string name in names)
		{
			if (FindTexture(material, name) is { } texture)
			{
				return texture;
			}
		}
		return null;
	}

	private static bool TryGetColor(IMaterial material, string name, out Vector4 color)
	{
		if (material.SavedProperties_C21 is not { } properties)
		{
			color = default;
			return false;
		}
		IColorRGBAf? value = null;
		if (properties.Has_Colors_AssetDictionary_Utf8String_ColorRGBAf())
		{
			properties.Colors_AssetDictionary_Utf8String_ColorRGBAf.TryGetValue((Utf8String)name, out ColorRGBAf? modernValue);
			value = modernValue;
		}
		else if (properties.Has_Colors_AssetDictionary_FastPropertyName_ColorRGBAf())
		{
			properties.Colors_AssetDictionary_FastPropertyName_ColorRGBAf.TryGetValue(new() { Name = name }, out ColorRGBAf? legacyValue);
			value = legacyValue;
		}
		color = value is null ? default : new(value.R, value.G, value.B, value.A);
		return value is not null;
	}
}
