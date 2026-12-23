using AssetRipper.SourceGenerated.Classes.ClassID_115;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SerializationLogic;

namespace AssetRipper.Export.UnityProjects.Scripts;

public static class EmptyScript
{
	private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
	{
		"abstract", "add", "alias", "and", "as", "ascending", "async", "await", "base", "bool", "break", "by", "byte",
		"case", "catch", "char", "checked", "class", "const", "continue", "decimal", "default", "delegate", "descending",
		"do", "double", "dynamic", "else", "enum", "equals", "event", "explicit", "extern", "false", "field", "file",
		"finally", "fixed", "float", "for", "foreach", "from", "get", "global", "goto", "group", "if", "implicit", "in",
		"init", "int", "interface", "internal", "into", "is", "join", "let", "lock", "long", "managed", "nameof", "namespace",
		"new", "not", "notnull", "null", "object", "on", "operator", "or", "orderby", "out", "override", "params", "param",
		"partial", "private", "property", "protected", "public", "readonly", "record", "ref", "remove", "required", "return",
		"sbyte", "scoped", "sealed", "select", "set", "short", "sizeof", "stackalloc", "static", "string", "struct",
		"switch", "this", "throw", "true", "try", "type", "typeof", "uint", "ulong", "unchecked", "unmanaged", "unsafe",
		"ushort", "using", "value", "var", "virtual", "void", "volatile", "when", "where", "while", "with", "yield",
		"__arglist", "__makeref", "__reftype", "__refvalue",
	};

	public static string GetContent(IMonoScript script)
	{
		return GetContent(script.Namespace.String, script.ClassName_R.String);
	}

	internal static string GetContent(MonoScriptInfo script)
	{
		return GetContent(script.Namespace, script.Class);
	}

	internal static string GetContent(MonoScriptInfo script, RecoveredFieldLayout recoveredFields)
	{
		return GetContent(script.Namespace, script.Class, recoveredFields);
	}

	public static string GetContent(string? @namespace, string name)
	{
		return GetContent(@namespace, name, new RecoveredFieldLayout([], []));
	}

	internal static string GetContent(string? @namespace, string name, RecoveredFieldLayout recoveredFields)
	{
		string originalName = name;
		if (MonoScriptExtensions.IsGeneric(name, out string genericName, out int genericCount))
		{
			string genericParams = string.Join(", ", Enumerable.Range(1, genericCount).Select(i => $"T{i}"));
			name = $"{EscapeIdentifier(genericName)}<{genericParams}>";
		}
		else
		{
			name = EscapeIdentifier(name);
		}
		string escapedNamespace = string.IsNullOrEmpty(@namespace) ? string.Empty : EscapeNamespace(@namespace);
		if (string.IsNullOrEmpty(@namespace))
		{
			//Indented so that the numerical section can be easily copy-pasted when needed.
			{
				return AddRecoveredFields($$"""
					using UnityEngine;

					public class {{name}} : MonoBehaviour
					{
						/*
						Dummy class. This could have happened for several reasons:
					
						1. No dll files were provided to AssetRipper.
					
							Unity asset bundles and serialized files do not contain script information to decompile.
								* For Mono games, that information is contained in .NET dll files.
								* For Il2Cpp games, that information is contained in compiled C++ assemblies and the global metadata.
								
							AssetRipper usually expects games to conform to a normal file structure for Unity games of that platform.
							A unexpected file structure could cause AssetRipper to not find the required files.
					
						2. Incorrect dll files were provided to AssetRipper.
					
							Any of the following could cause this:
								* Il2CppInterop assemblies
								* Deobfuscated assemblies
								* Older assemblies (compared to when the bundle was built)
								* Newer assemblies (compared to when the bundle was built)
					
							Note: Although assembly publicizing is bad, it alone cannot cause empty scripts. See: https://github.com/AssetRipper/AssetRipper/issues/653
					
						3. Assembly Reconstruction has not been implemented.
					
							Asset bundles contain a small amount of information about the script content.
							This information can be used to recover the serializable fields of a script.
					
							See: https://github.com/AssetRipper/AssetRipper/issues/655
					
						4. This script is unnecessary.
					
							If this script has no asset or script references, it can be deleted.
							Be sure to resolve any compile errors before deleting because they can hide references.
					
						5. Script Content Level 0
					
							AssetRipper was set to not load any script information.
					
						6. Cpp2IL failed to decompile Il2Cpp data
					
							If this happened, there will be errors in the AssetRipper.log indicating that it happened.
							This is an upstream problem, and the AssetRipper developer has very little control over it.
							Please post a GitHub issue at: https://github.com/SamboyCoding/Cpp2IL/issues
				
						7. An incorrect path was provided to AssetRipper.
				
							This is characterized by "Mixed game structure has been found at" in the AssetRipper.log file.
							AssetRipper expects games to conform to a normal file structure for Unity games of that platform.
							An unexpected file structure could cause AssetRipper to not find the required files for script decompilation.
							Generally, AssetRipper expects users to provide the root folder of the game. For example:
								* Windows: the folder containing the game's .exe file
								* Mac: the .app file/folder
								* Linux: the folder containing the game's executable file
								* Android: the apk file
								* iOS: the ipa file
								* Switch: the folder containing exefs and romfs
					
						*/
					}
					""", recoveredFields, originalName);
			}
		}
		else
		{
			return AddRecoveredFields($$"""
				using UnityEngine;

				namespace {{escapedNamespace}}
				{
					public class {{name}} : MonoBehaviour
					{
						/*
						Dummy class. This could have happened for several reasons:

						1. No dll files were provided to AssetRipper.

							Unity asset bundles and serialized files do not contain script information to decompile.
								* For Mono games, that information is contained in .NET dll files.
								* For Il2Cpp games, that information is contained in compiled C++ assemblies and the global metadata.
								
							AssetRipper usually expects games to conform to a normal file structure for Unity games of that platform.
							A unexpected file structure could cause AssetRipper to not find the required files.

						2. Incorrect dll files were provided to AssetRipper.

							Any of the following could cause this:
								* Il2CppInterop assemblies
								* Deobfuscated assemblies
								* Older assemblies (compared to when the bundle was built)
								* Newer assemblies (compared to when the bundle was built)

							Note: Although assembly publicizing is bad, it alone cannot cause empty scripts. See: https://github.com/AssetRipper/AssetRipper/issues/653

						3. Assembly Reconstruction has not been implemented.

							Asset bundles contain a small amount of information about the script content.
							This information can be used to recover the serializable fields of a script.

							See: https://github.com/AssetRipper/AssetRipper/issues/655
					
						4. This script is unnecessary.

							If this script has no asset or script references, it can be deleted.
							Be sure to resolve any compile errors before deleting because they can hide references.

						5. Script Content Level 0

							AssetRipper was set to not load any script information.

						6. Cpp2IL failed to decompile Il2Cpp data

							If this happened, there will be errors in the AssetRipper.log indicating that it happened.
							This is an upstream problem, and the AssetRipper developer has very little control over it.
							Please post a GitHub issue at: https://github.com/SamboyCoding/Cpp2IL/issues

						7. An incorrect path was provided to AssetRipper.

							This is characterized by "Mixed game structure has been found at" in the AssetRipper.log file.
							AssetRipper expects games to conform to a normal file structure for Unity games of that platform.
							An unexpected file structure could cause AssetRipper to not find the required files for script decompilation.
							Generally, AssetRipper expects users to provide the root folder of the game. For example:
								* Windows: the folder containing the game's .exe file
								* Mac: the .app file/folder
								* Linux: the folder containing the game's executable file
								* Android: the apk file
								* iOS: the ipa file
								* Switch: the folder containing exefs and romfs

						*/
					}
				}
				""", recoveredFields, originalName);
		}
	}

	private static string EscapeNamespace(string @namespace)
	{
		return string.Join(".", @namespace.Split('.').Select(EscapeIdentifier));
	}

	private static string EscapeIdentifier(string identifier)
	{
		return CSharpKeywords.Contains(identifier) ? $"@{identifier}" : identifier;
	}

	private static string AddRecoveredFields(string content, RecoveredFieldLayout recoveredFields, string className)
	{
		string fields = RecoveredScriptFields.Format(recoveredFields, className);
		if (fields.Length == 0)
		{
			return content;
		}

		int classIndex = content.IndexOf("public class ", StringComparison.Ordinal);
		int bodyStart = classIndex >= 0 ? content.IndexOf('{', classIndex) : -1;
		if (bodyStart < 0)
		{
			return content;
		}

		return content.Insert(bodyStart + 1, $"{Environment.NewLine}{fields}{Environment.NewLine}");
	}
}
