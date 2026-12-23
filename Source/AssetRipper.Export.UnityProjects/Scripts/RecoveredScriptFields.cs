using AssetRipper.SerializationLogic;
using System.Security.Cryptography;
using System.Text;

namespace AssetRipper.Export.UnityProjects.Scripts;

internal readonly record struct RecoveredFieldLayout(SerializableType.Field[] Fields, string[] ConflictingFieldNames);

internal static class RecoveredScriptFields
{
	private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
	{
		"abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char",
		"checked", "class", "const", "continue", "decimal", "default", "delegate", "do",
		"double", "else", "enum", "event", "explicit", "extern", "false", "finally",
		"fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int",
		"interface", "internal", "is", "lock", "long", "namespace", "new", "null",
		"object", "operator", "out", "override", "params", "private", "protected",
		"public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof",
		"stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
		"try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
		"virtual", "void", "volatile", "while", "__arglist", "__makeref", "__reftype", "__refvalue",
	};

	private static readonly HashSet<string> UnityEngineObjectReferenceTypes = new(StringComparer.Ordinal)
	{
		"GameObject", "Component", "Transform", "RectTransform", "Behaviour", "MonoBehaviour", "ScriptableObject",
		"Material", "Shader", "Texture", "Texture2D", "Texture3D", "RenderTexture", "Cubemap", "Sprite", "Mesh",
		"MeshFilter", "Renderer", "MeshRenderer", "SkinnedMeshRenderer", "Camera", "Light", "AudioClip", "AudioSource",
		"AnimationClip", "Animator", "RuntimeAnimatorController", "Avatar", "TextAsset", "Font", "Canvas", "CanvasRenderer",
		"Collider", "BoxCollider", "SphereCollider", "CapsuleCollider", "MeshCollider", "Rigidbody", "ParticleSystem",
	};

	public static string Format(IEnumerable<SerializableType.Field> fields, string className)
	{
		return Format(fields, className, []);
	}

	public static string Format(RecoveredFieldLayout layout, string className)
	{
		return Format(layout.Fields, className, layout.ConflictingFieldNames);
	}

	private static string Format(
		IEnumerable<SerializableType.Field> fields,
		string className,
		IEnumerable<string> conflictingFieldNames)
	{
		SerializableType.Field[] fieldArray = fields.ToArray();
		string[] conflictArray = conflictingFieldNames.ToArray();
		FormatContext context = new(fieldArray, className);
		string result = context.FormatFields(fieldArray, className, conflictArray);
		foreach ((string typeName, string typeFields) in context.GeneratedTypes)
		{
			result += $"{Environment.NewLine}{Environment.NewLine}    [System.Serializable]{Environment.NewLine}    public class {typeName}{Environment.NewLine}    {{{Environment.NewLine}{typeFields}{Environment.NewLine}    }}";
		}
		return result;
	}

	public static RecoveredFieldLayout MergeLayouts(IEnumerable<IEnumerable<SerializableType.Field>> layouts)
	{
		return MergeFields(layouts, new MergeContext());
	}

	private static RecoveredFieldLayout MergeFields(
		IEnumerable<IEnumerable<SerializableType.Field>> layouts,
		MergeContext context)
	{
		Dictionary<string, List<SerializableType.Field>> fieldsByName = new(StringComparer.Ordinal);
		foreach (SerializableType.Field field in layouts.SelectMany(layout => layout))
		{
			if (string.IsNullOrWhiteSpace(field.Name))
			{
				continue;
			}
			if (!fieldsByName.TryGetValue(field.Name, out List<SerializableType.Field>? candidates))
			{
				candidates = new List<SerializableType.Field>();
				fieldsByName.Add(field.Name, candidates);
			}
			candidates.Add(field);
		}

		List<SerializableType.Field> mergedFields = new(fieldsByName.Count);
		List<string> conflicts = new();
		foreach ((string name, List<SerializableType.Field> candidates) in fieldsByName)
		{
			if (candidates.Select(field => field.ArrayDepth).Distinct().Skip(1).Any()
				|| !TryMergeTypes(candidates.Select(field => field.Type), context, out SerializableType? mergedType))
			{
				conflicts.Add(name);
			}
			else
			{
				mergedFields.Add(candidates[0] with { Type = mergedType! });
			}
		}

		return new RecoveredFieldLayout(mergedFields.ToArray(), conflicts.ToArray());
	}

	private static bool TryMergeTypes(
		IEnumerable<SerializableType> types,
		MergeContext context,
		[NotNullWhen(true)] out SerializableType? mergedType)
	{
		SerializableType[] candidates = types.Distinct<SerializableType>(ReferenceEqualityComparer.Instance).ToArray();
		SerializableType first = candidates[0];
		if (candidates.All(IsManagedReferenceType)
			|| candidates.All(candidate => candidate == ManagedReferenceTypes.Registry))
		{
			// Keep the normalized registry types. Their identity distinguishes reference IDs
			// from ordinary inline user data when recovered declarations are generated.
			mergedType = first;
			return true;
		}
		if (candidates.All(candidate => candidate is SerializablePointerType))
		{
			SerializablePointerType[] pointerTypes = candidates.Cast<SerializablePointerType>().ToArray();
			string? targetTypeName = pointerTypes[0].TypeTreeTargetTypeName;
			mergedType = pointerTypes.All(pointerType => string.Equals(pointerType.TypeTreeTargetTypeName, targetTypeName, StringComparison.Ordinal))
				? pointerTypes[0]
				: SerializablePointerType.Shared;
			return true;
		}
		if (candidates.Any(candidate => IsManagedReferenceType(candidate) || candidate == ManagedReferenceTypes.Registry))
		{
			mergedType = null;
			return false;
		}
		if (candidates.Any(candidate => candidate.Type != first.Type
			|| !string.Equals(candidate.FullName, first.FullName, StringComparison.Ordinal)))
		{
			mergedType = null;
			return false;
		}

		if (first.Type != PrimitiveType.Complex)
		{
			mergedType = first;
			return true;
		}

		TypeSetKey key = new(candidates);
		if (context.MergedTypes.TryGetValue(key, out RecoveredSerializableType? cachedType))
		{
			mergedType = cachedType;
			return true;
		}

		// Register the placeholder before merging children. Recursive serialized layouts can then
		// point back to this merged union instead of falling back to the first observed instance.
		RecoveredSerializableType merged = new(first, [], []);
		context.MergedTypes.Add(key, merged);
		RecoveredFieldLayout nestedLayout = MergeFields(candidates.Select(candidate => candidate.Fields), context);
		merged.SetLayout(nestedLayout.Fields, nestedLayout.ConflictingFieldNames);
		mergedType = merged;
		return true;
	}

	private static bool IsManagedReferenceType(SerializableType type) =>
		type == ManagedReferenceTypes.ManagedReference || type == ManagedReferenceTypes.IndexedManagedReference;

	private sealed class RecoveredSerializableType : SerializableType
	{
		private readonly List<Field> mutableFields;

		public RecoveredSerializableType(SerializableType source, Field[] fields, string[] conflictingFieldNames)
			: base(source.Namespace, source.Type, source.Name)
		{
			mutableFields = new List<Field>(fields);
			Fields = mutableFields;
			ConflictingFieldNames = conflictingFieldNames;
		}

		public string[] ConflictingFieldNames { get; set; }

		public void SetLayout(Field[] fields, string[] conflictingFieldNames)
		{
			mutableFields.Clear();
			mutableFields.AddRange(fields);
			ConflictingFieldNames = conflictingFieldNames;
		}
	}

	private sealed class MergeContext
	{
		public Dictionary<TypeSetKey, RecoveredSerializableType> MergedTypes { get; } = new();
	}

	private sealed class TypeSetKey : IEquatable<TypeSetKey>
	{
		private readonly HashSet<SerializableType> types;
		private readonly int hashCode;

		public TypeSetKey(IEnumerable<SerializableType> types)
		{
			this.types = new HashSet<SerializableType>(types, ReferenceEqualityComparer.Instance);
			int hash = this.types.Count;
			foreach (SerializableType type in this.types)
			{
				hash ^= System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(type);
			}
			hashCode = hash;
		}

		public bool Equals(TypeSetKey? other) => other is not null && types.SetEquals(other.types);
		public override bool Equals(object? obj) => obj is TypeSetKey other && Equals(other);
		public override int GetHashCode() => hashCode;
	}

	private sealed class FormatContext
	{
		public FormatContext(IEnumerable<SerializableType.Field> rootFields, string rootClassName)
		{
			HashSet<string> usedRootIdentifiers = new(StringComparer.Ordinal);
			string safeClassName = EscapeKeyword(GetIdentifier(rootClassName));
			usedRootIdentifiers.Add(safeClassName);
			foreach (SerializableType.Field field in rootFields)
			{
				if (string.IsNullOrWhiteSpace(field.Name))
				{
					continue;
				}
				string identifier = GetIdentifier(field.Name);
				if (identifier == GetIdentifier(rootClassName))
				{
					identifier = $"_{identifier}";
				}
				identifier = EscapeKeyword(identifier);
				usedRootIdentifiers.Add(MakeUnique(identifier, usedRootIdentifiers));
			}
			foreach (string identifier in usedRootIdentifiers)
			{
				generatedIdentifiers.Add(identifier);
			}
		}

		public List<(string Name, string Fields)> GeneratedTypes { get; } = new();
		private readonly Dictionary<string, string> generatedTypeNames = new(StringComparer.Ordinal);
		private readonly Dictionary<SerializableType, string> layoutKeys = new(ReferenceEqualityComparer.Instance);
		private readonly HashSet<string> generatedIdentifiers = new(StringComparer.Ordinal);

		public string FormatFields(IEnumerable<SerializableType.Field> fields, string className, IEnumerable<string> conflictingFieldNames)
		{
			StringBuilder builder = new();
			HashSet<string> visitedFields = new(StringComparer.Ordinal);
			HashSet<string> emittedIdentifiers = new(StringComparer.Ordinal);
			HashSet<string> conflicts = conflictingFieldNames is null
				? new(StringComparer.Ordinal)
				: new(conflictingFieldNames, StringComparer.Ordinal);
			string safeClassName = GetIdentifier(className);

			foreach (string conflictingFieldName in conflicts)
			{
				if (string.IsNullOrWhiteSpace(conflictingFieldName) || !visitedFields.Add(conflictingFieldName))
				{
					continue;
				}

				builder.Append("    // Skipped recovered field \"");
				builder.Append(SanitizeComment(conflictingFieldName));
				builder.AppendLine("\" (conflicting serialized layouts have different field types or array depths)");
			}

			foreach (SerializableType.Field field in fields)
			{
				if (string.IsNullOrWhiteSpace(field.Name) || !visitedFields.Add(field.Name))
				{
					continue;
				}

				string identifier = GetIdentifier(field.Name);
				if (identifier == safeClassName)
				{
					identifier = $"_{identifier}";
				}
				identifier = EscapeKeyword(identifier);

				if (!TryGetFieldType(field, out string? fieldType, out string reason))
				{
					builder.Append("    // Skipped recovered field \"");
					builder.Append(SanitizeComment(field.Name));
					builder.Append("\" (");
					builder.Append(SanitizeComment(field.Type.FullName));
					builder.Append("): ");
					builder.AppendLine(reason);
					continue;
				}

				identifier = MakeUnique(identifier, emittedIdentifiers);
				if (!string.Equals(RemoveVerbatimIdentifierPrefix(identifier), field.Name, StringComparison.Ordinal))
				{
					builder.Append("    [UnityEngine.Serialization.FormerlySerializedAs(");
					builder.Append(FormatCSharpStringLiteral(field.Name));
					builder.AppendLine(")]");
				}
				if (IsManagedReferenceType(field.Type))
				{
					builder.AppendLine("    [UnityEngine.SerializeReference]");
				}
				builder.Append("    public ");
				builder.Append(fieldType);
				builder.Append(' ');
				builder.Append(identifier);
				builder.AppendLine(";");
			}

			return builder.ToString().TrimEnd('\r', '\n');
		}

		private bool TryGetFieldType(SerializableType.Field field, out string? fieldType, out string reason)
		{
			if (IsManagedReferenceType(field.Type))
			{
				if (field.ArrayDepth is < 0 or > 1)
				{
					fieldType = null;
					reason = $"array depth {field.ArrayDepth} is not supported by Unity script serialization";
					return false;
				}

				fieldType = "object" + string.Concat(Enumerable.Repeat("[]", field.ArrayDepth));
				reason = string.Empty;
				return true;
			}

			if (field.Type == ManagedReferenceTypes.Registry)
			{
				fieldType = null;
				reason = "Unity's managed-reference registry is synthetic serialization data, not a user script field";
				return false;
			}

			if (field.ArrayDepth is < 0 or > 1)
			{
				fieldType = null;
				reason = $"array depth {field.ArrayDepth} is not supported by Unity script serialization";
				return false;
			}

			if (!TryGetElementType(field.Type, out string elementType))
			{
				fieldType = null;
				reason = "the field type cannot be represented safely in a Unity script";
				return false;
			}

			fieldType = elementType + string.Concat(Enumerable.Repeat("[]", field.ArrayDepth));
			reason = string.Empty;
			return true;
		}

		private bool TryGetElementType(SerializableType type, out string elementType)
		{
			elementType = type.Type switch
			{
				PrimitiveType.Bool => "bool",
				PrimitiveType.Char => "char",
				PrimitiveType.SByte => "sbyte",
				PrimitiveType.Byte => "byte",
				PrimitiveType.Short => "short",
				PrimitiveType.UShort => "ushort",
				PrimitiveType.Int => "int",
				PrimitiveType.UInt => "uint",
				PrimitiveType.Long => "long",
				PrimitiveType.ULong => "ulong",
				PrimitiveType.Single => "float",
				PrimitiveType.Double => "double",
				PrimitiveType.String => "string",
				_ => string.Empty,
			};

			if (elementType.Length > 0)
			{
				return true;
			}

			if (type.IsEnginePointer())
			{
				elementType = type is SerializablePointerType pointerType
					&& pointerType.TypeTreeTargetTypeName is { } targetTypeName
					&& UnityEngineObjectReferenceTypes.Contains(targetTypeName)
					? $"UnityEngine.{targetTypeName}"
					: "UnityEngine.Object";
				return true;
			}

			if (TryGetUnityEngineTypeName(type, out elementType))
			{
				return true;
			}

			if (type.Type == PrimitiveType.Complex && type.Fields.Count > 0 && TryGetCustomTypeName(type, out elementType))
			{
				return true;
			}

			elementType = string.Empty;
			return false;
		}

		private bool TryGetCustomTypeName(SerializableType type, out string typeName)
		{
			string layoutKey = GetLayoutKey(type);
			if (generatedTypeNames.TryGetValue(layoutKey, out typeName!))
			{
				return true;
			}

			string suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(layoutKey)))[..12].ToLowerInvariant();
			string generatedName = MakeUnique($"Recovered_{GetIdentifier(type.Name)}_{suffix}", generatedIdentifiers);
			// Register the name before formatting fields so recursive references reuse the declaration.
			generatedTypeNames.Add(layoutKey, generatedName);
			string[] conflicts = type is RecoveredSerializableType recoveredType ? recoveredType.ConflictingFieldNames : [];
			string fields = FormatFields(type.Fields, generatedName, conflicts);
			GeneratedTypes.Add((generatedName, fields));
			typeName = generatedName;
			return true;
		}

		private string GetLayoutKey(SerializableType type)
		{
			if (layoutKeys.TryGetValue(type, out string? key))
			{
				return key;
			}

			StringBuilder builder = new();
			AppendType(type, new Dictionary<SerializableType, int>(ReferenceEqualityComparer.Instance));
			key = builder.ToString();
			layoutKeys.Add(type, key);
			return key;

			void AppendType(SerializableType current, Dictionary<SerializableType, int> activeTypes)
			{
				if (activeTypes.TryGetValue(current, out int depth))
				{
					builder.Append('R').Append(depth).Append(';');
					return;
				}

				activeTypes.Add(current, activeTypes.Count);
				builder.Append('T').Append((int)current.Type).Append(';');
				AppendString(current.FullName);
				if (current is SerializablePointerType pointerType)
				{
					builder.Append('P');
					AppendString(pointerType.TypeTreeTargetTypeName ?? string.Empty);
				}
				builder.Append(current.Fields.Count).Append(';');
				foreach (SerializableType.Field field in current.Fields)
				{
					AppendString(field.Name);
					builder.Append(field.ArrayDepth).Append(';').Append(field.Align ? '1' : '0');
					AppendType(field.Type, activeTypes);
				}

				string[] conflicts = current is RecoveredSerializableType recoveredType ? recoveredType.ConflictingFieldNames : [];
				builder.Append('C').Append(conflicts.Length).Append(';');
				foreach (string conflict in conflicts.Order(StringComparer.Ordinal))
				{
					AppendString(conflict);
				}
				activeTypes.Remove(current);
			}

			void AppendString(string value)
			{
				builder.Append(value.Length).Append(':').Append(value);
			}
		}
	}

	private static bool TryGetUnityEngineTypeName(SerializableType type, out string typeName)
	{
		string? name = type.Name switch
		{
			"Vector2f" => "Vector2",
			"Vector3f" => "Vector3",
			"Vector4f" => "Vector4",
			"Vector2i" => "Vector2Int",
			"Vector3i" => "Vector3Int",
			"Rectf" => "Rect",
			"AABB" => "Bounds",
			"AABBInt" => "BoundsInt",
			"Quaternionf" => "Quaternion",
			"Matrix4x4f" => "Matrix4x4",
			"ColorRGBAf" => "Color",
			"ColorRGBA32" => "Color32",
			_ => type.Name,
		};

		string? @namespace = type.Namespace;
		if (string.IsNullOrEmpty(@namespace) && IsKnownUnityEngineType(name))
		{
			@namespace = name == MonoUtils.SphericalHarmonicsL2Name
				? MonoUtils.UnityEngineRenderingNamespace
				: MonoUtils.UnityEngineNamespace;
		}

		if (IsKnownUnityEngineType(name) && @namespace is MonoUtils.UnityEngineNamespace or MonoUtils.UnityEngineRenderingNamespace)
		{
			typeName = $"{@namespace}.{name}";
			return true;
		}

		typeName = string.Empty;
		return false;
	}

	private static bool IsKnownUnityEngineType(string name)
	{
		return name is MonoUtils.GuidName
			or MonoUtils.Hash128Name
			or MonoUtils.Vector2Name
			or MonoUtils.Vector2IntName
			or MonoUtils.Vector3Name
			or MonoUtils.Vector3IntName
			or MonoUtils.Vector4Name
			or MonoUtils.RectName
			or MonoUtils.BoundsName
			or MonoUtils.BoundsIntName
			or MonoUtils.QuaternionName
			or MonoUtils.Matrix4x4Name
			or MonoUtils.ColorName
			or MonoUtils.Color32Name
			or MonoUtils.LayerMaskName
			or MonoUtils.AnimationCurveName
			or MonoUtils.GradientName
			or MonoUtils.RectOffsetName
			or MonoUtils.GUIStyleName
			or MonoUtils.PropertyNameName
			or MonoUtils.SphericalHarmonicsL2Name;
	}

	private static string GetIdentifier(string name)
	{
		StringBuilder builder = new(name.Length + 1);
		for (int i = 0; i < name.Length; i++)
		{
			char character = name[i];
			if (i == 0 && !char.IsLetter(character) && character != '_')
			{
				builder.Append('_');
			}
			builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
		}

		if (builder.Length == 0)
		{
			builder.Append("_field");
		}

		return builder.ToString();
	}

	private static string EscapeKeyword(string identifier) => CSharpKeywords.Contains(identifier) ? $"@{identifier}" : identifier;

	private static string RemoveVerbatimIdentifierPrefix(string identifier) => identifier.StartsWith('@') ? identifier[1..] : identifier;

	private static string FormatCSharpStringLiteral(string value)
	{
		StringBuilder builder = new(value.Length + 2);
		builder.Append('"');
		foreach (char character in value)
		{
			switch (character)
			{
				case '\\':
					builder.Append("\\\\");
					break;
				case '"':
					builder.Append("\\\"");
					break;
				case '\0':
					builder.Append("\\0");
					break;
				case '\a':
					builder.Append("\\a");
					break;
				case '\b':
					builder.Append("\\b");
					break;
				case '\f':
					builder.Append("\\f");
					break;
				case '\n':
					builder.Append("\\n");
					break;
				case '\r':
					builder.Append("\\r");
					break;
				case '\t':
					builder.Append("\\t");
					break;
				case '\v':
					builder.Append("\\v");
					break;
				default:
					if (char.IsControl(character) || char.IsSurrogate(character) || character is '\u2028' or '\u2029')
					{
						builder.Append("\\u");
						builder.Append(((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
					}
					else
					{
						builder.Append(character);
					}
					break;
			}
		}
		builder.Append('"');
		return builder.ToString();
	}

	private static string MakeUnique(string identifier, HashSet<string> usedIdentifiers)
	{
		if (usedIdentifiers.Add(identifier))
		{
			return identifier;
		}

		for (int suffix = 2; ; suffix++)
		{
			string candidate = $"{identifier}_{suffix}";
			if (usedIdentifiers.Add(candidate))
			{
				return candidate;
			}
		}
	}

	private static string SanitizeComment(string value) => value.Replace('\r', ' ').Replace('\n', ' ');
}
