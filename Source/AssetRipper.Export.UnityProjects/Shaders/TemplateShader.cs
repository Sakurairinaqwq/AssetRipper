using AssetRipper.Assets.Generics;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions.Enums.Shader.SerializedShader;
using AssetRipper.SourceGenerated.Subclasses.SerializedProperty;

namespace AssetRipper.Export.UnityProjects.Shaders;

public sealed class TemplateShader
{
	public string TemplateName { get; set; } = string.Empty;
	public List<RequiredProperty> RequiredProperties { get; set; } = new();
	public string ShaderText { get; set; } = string.Empty;


	public bool IsMatch(IShader shader)
	{
		if (RequiredProperties == null)
		{
			throw new NullReferenceException("requiredProperties cannot be null");
		}

		if (RequiredProperties.Count == 0)
		{
			return true;
		}

		AccessListBase<ISerializedProperty>? properties = shader.ParsedForm?.PropInfo.Props;
		if (properties is null || properties.Count == 0)
		{
			return false;
		}

		foreach (RequiredProperty? reqProp in RequiredProperties)
		{
			if (!properties.Any(property => reqProp.IsMatch(property) || IsSemanticMatch(reqProp, property)))
			{
				return false;
			}
		}
		return true;
	}

	public string GetShaderText(IShader shader)
	{
		if (shader.ParsedForm is null || RequiredProperties is null)
		{
			return ShaderText;
		}

		string result = ShaderText;
		result = ReplacePropertyName(result, shader, "_MainTex");
		result = ReplacePropertyName(result, shader, "_Color");
		return result;
	}

	private static bool IsSemanticMatch(RequiredProperty requiredProperty, ISerializedProperty property)
	{
		if (!requiredProperty.PropertyType.IsMatch(property.Type)
			|| (requiredProperty.TextureDimension.HasValue
				&& (requiredProperty.PropertyType != PropertyType.Texture || property.DefTexture.TexDim != requiredProperty.TextureDimension.Value)))
		{
			return false;
		}

		SerializedPropertyFlag requiredFlag = requiredProperty.PropertyName switch
		{
			"_MainTex" when requiredProperty.PropertyType == PropertyType.Texture => SerializedPropertyFlag.MainTexture,
			"_Color" when requiredProperty.PropertyType == PropertyType.Color => SerializedPropertyFlag.MainColor,
			_ => SerializedPropertyFlag.None,
		};
		return requiredFlag != SerializedPropertyFlag.None && ((SerializedPropertyFlag)property.Flags & requiredFlag) != 0;
	}

	private string ReplacePropertyName(string template, IShader shader, string templateName)
	{
		RequiredProperty? requiredProperty = RequiredProperties.FirstOrDefault(property => property.PropertyName == templateName);
		if (requiredProperty is null)
		{
			return template;
		}

		AccessListBase<ISerializedProperty> properties = shader.ParsedForm!.PropInfo.Props;
		ISerializedProperty? selectedProperty = properties.FirstOrDefault(property => IsSemanticMatch(requiredProperty, property));
		selectedProperty ??= properties.FirstOrDefault(requiredProperty.IsMatch);
		if (selectedProperty is null || !IsSafePropertyIdentifier(selectedProperty.Name.String))
		{
			return template;
		}
		return template.Replace(templateName, selectedProperty.Name.String, StringComparison.Ordinal);
	}

	private static bool IsSafePropertyIdentifier(string value)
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
}
