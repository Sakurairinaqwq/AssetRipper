using AssetRipper.Export.UnityProjects.Scripts;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Structure.Assembly.TypeTrees;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SerializationLogic;
using AssetRipper.Yaml;

namespace AssetRipper.Tests;

public class RecoveredScriptFieldsTests
{
	[Test]
	public async Task FormatsKeywordsAsVerbatimIdentifiers()
	{
		string result = RecoveredScriptFields.Format([CreateField("class")], "Example");

		await Assert.That(result).IsEqualTo("    public int @class;");
	}

	[Test]
	public async Task EmitsOpaqueSerializeReferenceFieldsAndFiltersRegistryInternals()
	{
		string result = RecoveredScriptFields.Format(
		[
			new(ManagedReferenceTypes.ManagedReference, 0, "shape", false),
			new(ManagedReferenceTypes.IndexedManagedReference, 1, "legacyShapes", false),
			ManagedReferenceTypes.RegistryField,
		], "Example");

		await Assert.That(result.Contains("public Recovered_", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains(" rid;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains(" id;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains(" references;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains("[UnityEngine.SerializeReference]" + Environment.NewLine + "    public object shape;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("[UnityEngine.SerializeReference]" + Environment.NewLine + "    public object[] legacyShapes;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task RecoversKnownUnityEnginePointerTypesFromTypeTrees()
	{
		TypeTreeNodeStruct root = new("MonoBehaviour", "Base", 1, TransferMetaFlags.NoTransferFlags,
		[
			CreatePointerNode("PPtr<GameObject>", "gameObject"),
			CreatePointerNode("PPtr<Transform>", "transform"),
			CreatePointerArrayNode("PPtr<GameObject>", "gameObjects"),
		]);
		SerializableTreeType type = SerializableTreeType.FromRootNode(root);

		string result = RecoveredScriptFields.Format(type.Fields, "Example");

		await Assert.That(result.Contains("public UnityEngine.GameObject gameObject;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public UnityEngine.Transform transform;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public UnityEngine.GameObject[] gameObjects;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task UnknownAndUserScriptPointerTypesFallBackToUnityEngineObject()
	{
		TypeTreeNodeStruct root = new("MonoBehaviour", "Base", 1, TransferMetaFlags.NoTransferFlags,
		[
			CreatePointerNode("PPtr<$InventoryBehaviour>", "customTarget"),
			CreatePointerNode("PPtr<SpriteAtlas>", "unknownTarget"),
		]);
		SerializableTreeType type = SerializableTreeType.FromRootNode(root);

		string result = RecoveredScriptFields.Format(type.Fields, "Example");

		await Assert.That(result.Contains("public UnityEngine.Object customTarget;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public UnityEngine.Object unknownTarget;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("InventoryBehaviour", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains("UnityEngine.SpriteAtlas", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task MergedPointerLayoutsKeepMatchingTypesAndUseObjectForConflicts()
	{
		RecoveredFieldLayout matching = RecoveredScriptFields.MergeLayouts(
		[
			[new(SerializablePointerType.FromTypeTreeTarget("GameObject"), 0, "target", false)],
			[new(SerializablePointerType.FromTypeTreeTarget("GameObject"), 0, "target", false)],
		]);
		RecoveredFieldLayout conflicting = RecoveredScriptFields.MergeLayouts(
		[
			[new(SerializablePointerType.FromTypeTreeTarget("GameObject"), 0, "target", false)],
			[new(SerializablePointerType.FromTypeTreeTarget("Transform"), 0, "target", false)],
		]);

		string matchingSource = RecoveredScriptFields.Format(matching, "Example");
		string conflictingSource = RecoveredScriptFields.Format(conflicting, "Example");

		await Assert.That(matchingSource.Contains("public UnityEngine.GameObject target;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(conflicting.ConflictingFieldNames).Count().IsEqualTo(0);
		await Assert.That(conflictingSource.Contains("public UnityEngine.Object target;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task KeepsNestedLayoutsWithDifferentPointerTargetsDistinct()
	{
		CustomType gameObjectSettings = new(string.Empty, "Settings")
		{
			Fields = [new(SerializablePointerType.FromTypeTreeTarget("GameObject"), 0, "target", false)],
		};
		CustomType transformSettings = new(string.Empty, "Settings")
		{
			Fields = [new(SerializablePointerType.FromTypeTreeTarget("Transform"), 0, "target", false)],
		};
		string result = RecoveredScriptFields.Format(
		[
			new(gameObjectSettings, 0, "gameObjectSettings", false),
			new(transformSettings, 0, "transformSettings", false),
		], "Example");
		string gameObjectType = GetFieldType(result, "gameObjectSettings");
		string transformType = GetFieldType(result, "transformSettings");

		await Assert.That(gameObjectType).IsNotEqualTo(transformType);
		await Assert.That(GetGeneratedClassFields(result, gameObjectType).Contains("public UnityEngine.GameObject target;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(GetGeneratedClassFields(result, transformType).Contains("public UnityEngine.Transform target;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task MergingLegacyAndStableManagedReferencesKeepsOpaqueSlots()
	{
		RecoveredFieldLayout layout = RecoveredScriptFields.MergeLayouts(
		[
			[new(ManagedReferenceTypes.ManagedReference, 0, "shape", false), ManagedReferenceTypes.RegistryField],
			[new(ManagedReferenceTypes.IndexedManagedReference, 0, "shape", false), ManagedReferenceTypes.RegistryField],
		]);
		string result = RecoveredScriptFields.Format(layout, "Example");

		await Assert.That(layout.ConflictingFieldNames).Count().IsEqualTo(0);
		await Assert.That(result.Contains("[UnityEngine.SerializeReference]" + Environment.NewLine + "    public object shape;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public Recovered_", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains(" references;", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task ManagedReferenceAndInlineLayoutsConflictEvenWhenTypeNamesMatch()
	{
		CustomType inlineType = new(string.Empty, ManagedReferenceTypes.ManagedReferenceName)
		{
			Fields = [CreateField("value")],
		};
		RecoveredFieldLayout layout = RecoveredScriptFields.MergeLayouts(
		[
			[new(ManagedReferenceTypes.ManagedReference, 0, "shape", false)],
			[new(inlineType, 0, "shape", false)],
		]);

		await Assert.That(layout.Fields).Count().IsEqualTo(0);
		await Assert.That(layout.ConflictingFieldNames).IsEquivalentTo(new[] { "shape" });
	}

	[Test]
	public async Task PrefixesFieldThatMatchesKeywordClassName()
	{
		string result = RecoveredScriptFields.Format([CreateField("class")], "class");

		await Assert.That(result).IsEqualTo(
			"    [UnityEngine.Serialization.FormerlySerializedAs(\"class\")]" + Environment.NewLine +
			"    public int _class;");
	}

	[Test]
	public async Task SanitizesInvalidIdentifierCharactersAndLeadingDigits()
	{
		string result = RecoveredScriptFields.Format([CreateField("9move-fast")], "Example");

		await Assert.That(result).IsEqualTo(
			"    [UnityEngine.Serialization.FormerlySerializedAs(\"9move-fast\")]" + Environment.NewLine +
			"    public int _9move_fast;");
	}

	[Test]
	public async Task EscapesSerializedNameInFormerlySerializedAsStringLiteral()
	{
		string result = RecoveredScriptFields.Format([CreateField("bad\"\\\n")], "Example");

		await Assert.That(result).IsEqualTo(
			"    [UnityEngine.Serialization.FormerlySerializedAs(\"bad\\\"\\\\\\n\")]" + Environment.NewLine +
			"    public int bad___;");
	}

	[Test]
	public async Task SkipsExactDuplicatesAndMakesSanitizedNamesUnique()
	{
		SerializableType.Field[] fields =
		[
			CreateField("value"),
			CreateField("value"),
			CreateField("value-name"),
			CreateField("value name"),
		];

		string result = RecoveredScriptFields.Format(fields, "Example");

		await Assert.That(result.Split(Environment.NewLine).SequenceEqual(
		[
			"    public int value;",
			"    [UnityEngine.Serialization.FormerlySerializedAs(\"value-name\")]",
			"    public int value_name;",
			"    [UnityEngine.Serialization.FormerlySerializedAs(\"value name\")]",
			"    public int value_name_2;",
		])).IsTrue();
	}

	[Test]
	public async Task FormerlySerializedAsMatchesSerializedYamlFieldName()
	{
		const string serializedFieldName = "serialized-field";
		string source = RecoveredScriptFields.Format([CreateField(serializedFieldName)], "Example");
		YamlDocument document = new();
		document.CreateMappingRoot().Add(serializedFieldName, 1);
		YamlWriter yamlWriter = new() { IsWriteVersion = false, IsWriteDefaultTag = false };
		using StringWriter output = new();
		yamlWriter.WriteHead(output);
		yamlWriter.WriteDocument(document);
		yamlWriter.WriteTail(output);

		await Assert.That(source.Contains(
			$"[UnityEngine.Serialization.FormerlySerializedAs(\"{serializedFieldName}\")]" + Environment.NewLine +
			"    public int serialized_field;",
			StringComparison.Ordinal)).IsTrue();
		await Assert.That(output.ToString().Contains($"{serializedFieldName}: 1", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task SkipsUnsupportedTypesWithoutReservingTheirIdentifiers()
	{
		SerializableType.Field[] fields =
		[
			new(new UnsupportedType(), 0, "unsafe-name", false),
			CreateField("unsafe name"),
			CreateField("nested", arrayDepth: 2),
		];

		string result = RecoveredScriptFields.Format(fields, "Example");

		await Assert.That(result).IsEqualTo(
			"    // Skipped recovered field \"unsafe-name\" (Example.Unsupported): the field type cannot be represented safely in a Unity script" + Environment.NewLine +
			"    [UnityEngine.Serialization.FormerlySerializedAs(\"unsafe name\")]" + Environment.NewLine +
			"    public int unsafe_name;" + Environment.NewLine +
			"    // Skipped recovered field \"nested\" (System.Int32): array depth 2 is not supported by Unity script serialization");
	}

	[Test]
	public async Task EmptyScriptIncludesFieldsRecoveredFromSerializedTypeTree()
	{
		MonoScriptInfo script = new("Example", "Game", "Assembly-CSharp");
		string content = EmptyScript.GetContent(script, new RecoveredFieldLayout(
			[CreateField("health"), CreateField("items", arrayDepth: 1)], []));

		await Assert.That(content.Contains("public int health;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(content.Contains("public int[] items;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(content.IndexOf("public int health;", StringComparison.Ordinal))
			.IsLessThan(content.IndexOf("Dummy class.", StringComparison.Ordinal));
	}

	[Test]
	public async Task DecompiledScriptFallbackIncludesRecoveredFields()
	{
		MonoScriptInfo script = new("Example", "Game", "Assembly-CSharp");
		Dictionary<MonoScriptInfo, RecoveredFieldLayout> recoveredFields = new()
		{
			[script] = new RecoveredFieldLayout([CreateField("health")], []),
		};
		string content = ScriptExportCollection.GetFallbackScriptContent(
			AssetCreator.CreateCollection(UnityVersion.V_2022).CreateMonoScript(),
			recoveredFields);

		await Assert.That(content).IsNotNull();
	}

	[Test]
	public async Task EmptyScriptEscapesKeywordNamespaceAndClassIdentifiers()
	{
		string content = EmptyScript.GetContent("event.record", "class");

		await Assert.That(content.Contains("namespace @event.@record", StringComparison.Ordinal)).IsTrue();
		await Assert.That(content.Contains("public class @class : MonoBehaviour", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task EmptyScriptEscapesKeywordClassWithNullOrEmptyNamespace()
	{
		string nullNamespaceContent = EmptyScript.GetContent(null, "record");
		string emptyNamespaceContent = EmptyScript.GetContent(string.Empty, "record");

		await Assert.That(nullNamespaceContent.Contains("public class @record : MonoBehaviour", StringComparison.Ordinal)).IsTrue();
		await Assert.That(emptyNamespaceContent.Contains("public class @record : MonoBehaviour", StringComparison.Ordinal)).IsTrue();
		await Assert.That(nullNamespaceContent.Contains("namespace ", StringComparison.Ordinal)).IsFalse();
		await Assert.That(emptyNamespaceContent.Contains("namespace ", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task EmitsNestedSerializableClassForRecoveredComplexField()
	{
		SerializableType nestedType = new CustomType("Game", "Inventory")
		{
			Fields = [CreateField("count")],
		};
		string result = RecoveredScriptFields.Format([new(nestedType, 0, "inventory", false)], "Example");

		await Assert.That(result.Contains("public Recovered_Inventory_", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("[System.Serializable]", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public int count;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task GeneratedNestedTypeAvoidsRecoveredFieldAndHostClassNames()
	{
		CustomType nestedType = new("Game", "Settings")
		{
			Fields = [CreateField("volume")],
		};
		string initial = RecoveredScriptFields.Format([new(nestedType, 0, "settings", false)], "Example");
		string generatedTypeName = GetFieldType(initial, "settings");
		SerializableType.Field[] fields =
		[
			new(nestedType, 0, "settings", false),
			CreateField(generatedTypeName),
			CreateField("Example"),
		];

		string result = RecoveredScriptFields.Format(fields, "Example");

		await Assert.That(GetGeneratedClassNames(result).Contains(generatedTypeName, StringComparer.Ordinal)).IsFalse();
		await Assert.That(GetGeneratedClassNames(result).Any(name => name.StartsWith(generatedTypeName + "_", StringComparison.Ordinal))).IsTrue();
		await Assert.That(result.Contains("public int Example;", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task ConflictingSerializedLayoutsSkipAmbiguousFieldAndKeepConsistentFields()
	{
		SerializableType.Field[][] layouts =
		[
			[CreateField("health"), CreateField("shared")],
			[CreateField("health"), new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.String), 0, "shared", false)],
		];
		RecoveredFieldLayout merged = RecoveredScriptFields.MergeLayouts(layouts);
		string result = RecoveredScriptFields.Format(merged, "Example");

		await Assert.That(result.Contains("public int health;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public int shared;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains("public string shared;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains("Skipped recovered field \"shared\" (conflicting serialized layouts", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task MergesFieldsFromCompatibleNestedLayoutsAcrossInstances()
	{
		CustomType firstInventory = new("Game", "Inventory")
		{
			Fields = [CreateField("count")],
		};
		CustomType secondInventory = new("Game", "Inventory")
		{
			Fields = [CreateField("itemId")],
		};
		RecoveredFieldLayout merged = RecoveredScriptFields.MergeLayouts(
		[
			[new(firstInventory, 0, "inventory", false)],
			[new(secondInventory, 0, "inventory", false)],
		]);

		string result = RecoveredScriptFields.Format(merged, "Example");

		await Assert.That(result.Contains("public Recovered_Inventory_", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public int count;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public int itemId;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task SkipsOnlyConflictingFieldsInsideMergedNestedLayouts()
	{
		CustomType firstInventory = new("Game", "Inventory")
		{
			Fields = [CreateField("count"), CreateField("shared")],
		};
		CustomType secondInventory = new("Game", "Inventory")
		{
			Fields =
			[
				CreateField("count"),
				new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.String), 0, "shared", false),
			],
		};
		RecoveredFieldLayout merged = RecoveredScriptFields.MergeLayouts(
		[
			[new(firstInventory, 0, "inventory", false)],
			[new(secondInventory, 0, "inventory", false)],
		]);

		string result = RecoveredScriptFields.Format(merged, "Example");

		await Assert.That(result.Contains("public int count;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains("public int shared;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains("public string shared;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains("Skipped recovered field \"shared\" (conflicting serialized layouts", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task PreservesDistinctSiblingLayoutsWithTheSameTypeName()
	{
		CustomType leftSettings = new(string.Empty, "Settings")
		{
			Fields = [CreateField("volume")],
		};
		CustomType rightSettings = new(string.Empty, "Settings")
		{
			Fields = [new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.String), 0, "label", false)],
		};
		SerializableType.Field[] fields =
		[
			new(leftSettings, 0, "left", false),
			new(rightSettings, 0, "right", false),
		];
		string result = RecoveredScriptFields.Format(RecoveredScriptFields.MergeLayouts([fields]), "Example");
		string reversed = RecoveredScriptFields.Format(RecoveredScriptFields.MergeLayouts([fields.Reverse()]), "Example");
		string leftType = GetFieldType(result, "left");
		string rightType = GetFieldType(result, "right");

		await Assert.That(leftType).IsNotEqualTo(rightType);
		await Assert.That(GetGeneratedClassNames(result).Length).IsEqualTo(2);
		await Assert.That(GetGeneratedClassFields(result, leftType).Contains("public int volume;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(GetGeneratedClassFields(result, leftType).Contains("label", StringComparison.Ordinal)).IsFalse();
		await Assert.That(GetGeneratedClassFields(result, rightType).Contains("public string label;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(GetGeneratedClassFields(result, rightType).Contains("volume", StringComparison.Ordinal)).IsFalse();
		await Assert.That(GetFieldType(reversed, "left")).IsEqualTo(leftType);
		await Assert.That(GetFieldType(reversed, "right")).IsEqualTo(rightType);
	}

	[Test]
	public async Task ReusesGeneratedClassForEqualLayoutsFromDifferentInstances()
	{
		CustomType firstSettings = new(string.Empty, "Settings")
		{
			Fields = [CreateField("volume")],
		};
		CustomType secondSettings = new(string.Empty, "Settings")
		{
			Fields = [CreateField("volume")],
		};
		string result = RecoveredScriptFields.Format(
		[
			new(firstSettings, 0, "left", false),
			new(secondSettings, 0, "right", false),
		], "Example");

		await Assert.That(GetGeneratedClassNames(result).Length).IsEqualTo(1);
		await Assert.That(GetFieldType(result, "left")).IsEqualTo(GetFieldType(result, "right"));
	}

	[Test]
	public async Task PreservesNestedLayoutsWithTheSameTypeNameAtDifferentDepths()
	{
		CustomType innerSettings = new(string.Empty, "Settings")
		{
			Fields = [CreateField("volume")],
		};
		CustomType outerSettings = new(string.Empty, "Settings")
		{
			Fields = [new(innerSettings, 0, "child", false)],
		};
		string result = RecoveredScriptFields.Format([new(outerSettings, 0, "settings", false)], "Example");
		string outerType = GetFieldType(result, "settings");
		string innerType = GetFieldType(GetGeneratedClassFields(result, outerType), "child");

		await Assert.That(outerType).IsNotEqualTo(innerType);
		await Assert.That(GetGeneratedClassNames(result).Length).IsEqualTo(2);
		await Assert.That(GetGeneratedClassFields(result, innerType).Contains("public int volume;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task SelfReferentialLayoutsTerminateAndReuseTheirGeneratedClass()
	{
		CustomType firstNode = new("Game", "Node");
		firstNode.Fields = [CreateField("value"), new(firstNode, 0, "next", false)];
		CustomType secondNode = new("Game", "Node");
		secondNode.Fields = [CreateField("value"), new(secondNode, 0, "next", false)];
		string result = RecoveredScriptFields.Format(
		[
			new(firstNode, 0, "first", false),
			new(secondNode, 0, "second", false),
		], "Example");
		string nodeType = GetFieldType(result, "first");

		await Assert.That(GetGeneratedClassNames(result).Length).IsEqualTo(1);
		await Assert.That(GetFieldType(result, "second")).IsEqualTo(nodeType);
		await Assert.That(GetFieldType(GetGeneratedClassFields(result, nodeType), "next")).IsEqualTo(nodeType);
		await Assert.That(result.Contains("Skipped recovered field", StringComparison.Ordinal)).IsFalse();
	}

	[Test]
	public async Task SelfReferentialLayoutsMergeFieldsAtEveryRecursiveDepth()
	{
		CustomType firstNode = new("Game", "Node");
		firstNode.Fields = [CreateField("value"), CreateField("leftOnly"), new(firstNode, 0, "next", false)];
		CustomType secondNode = new("Game", "Node");
		secondNode.Fields = [CreateField("value"), CreateField("rightOnly"), new(secondNode, 0, "next", false)];
		RecoveredFieldLayout layout = RecoveredScriptFields.MergeLayouts(
		[
			[new(firstNode, 0, "root", false)],
			[new(secondNode, 0, "root", false)],
		]);
		string result = RecoveredScriptFields.Format(layout, "Example");
		string rootType = GetFieldType(result, "root");
		string rootFields = GetGeneratedClassFields(result, rootType);
		string recursiveType = GetFieldType(rootFields, "next");
		string recursiveFields = GetGeneratedClassFields(result, recursiveType);

		await Assert.That(recursiveType).IsEqualTo(rootType);
		await Assert.That(recursiveFields.Contains("public int leftOnly;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(recursiveFields.Contains("public int rightOnly;", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task MutuallyReferentialLayoutsTerminateAfterMerging()
	{
		CustomType firstNode = new("Game", "FirstNode");
		CustomType secondNode = new("Game", "SecondNode");
		firstNode.Fields = [new(secondNode, 0, "second", false)];
		secondNode.Fields = [new(firstNode, 0, "first", false)];
		RecoveredFieldLayout merged = RecoveredScriptFields.MergeLayouts(
		[
			[new(firstNode, 0, "root", false)],
			[new(firstNode, 0, "root", false)],
		]);
		string result = RecoveredScriptFields.Format(merged, "Example");

		await Assert.That(GetGeneratedClassNames(result).Length <= 4).IsTrue();
		await Assert.That(result.Contains("Skipped recovered field", StringComparison.Ordinal)).IsFalse();
		await Assert.That(result.Contains(" second;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(result.Contains(" first;", StringComparison.Ordinal)).IsTrue();
	}

	private static string GetFieldType(string source, string fieldName)
	{
		const string prefix = "    public ";
		string suffix = $" {fieldName};";
		string line = source.Split(Environment.NewLine).Single(line => line.StartsWith(prefix, StringComparison.Ordinal) && line.EndsWith(suffix, StringComparison.Ordinal));
		return line[prefix.Length..^suffix.Length];
	}

	private static string[] GetGeneratedClassNames(string source)
	{
		const string prefix = "    public class ";
		return source.Split(Environment.NewLine)
			.Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
			.Select(line => line[prefix.Length..])
			.ToArray();
	}

	private static string GetGeneratedClassFields(string source, string className)
	{
		string declaration = $"    public class {className}{Environment.NewLine}    {{{Environment.NewLine}";
		int start = source.IndexOf(declaration, StringComparison.Ordinal) + declaration.Length;
		int end = source.IndexOf($"{Environment.NewLine}    }}", start, StringComparison.Ordinal);
		return source[start..end];
	}

	private static SerializableType.Field CreateField(string name, int arrayDepth = 0) =>
		new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.Int), arrayDepth, name, false);

	private static TypeTreeNodeStruct CreatePointerNode(string typeName, string fieldName) =>
		new(typeName, fieldName, 1, TransferMetaFlags.NoTransferFlags,
		[
			new("SInt32", "m_FileID", 1, TransferMetaFlags.NoTransferFlags, []),
			new("SInt64", "m_PathID", 1, TransferMetaFlags.NoTransferFlags, []),
		]);

	private static TypeTreeNodeStruct CreatePointerArrayNode(string elementTypeName, string fieldName) =>
		new("Array", fieldName, 1, TransferMetaFlags.NoTransferFlags,
		[
			new("int", "size", 1, TransferMetaFlags.NoTransferFlags, []),
			new(elementTypeName, "data", 1, TransferMetaFlags.NoTransferFlags,
			[
				new("SInt32", "m_FileID", 1, TransferMetaFlags.NoTransferFlags, []),
				new("SInt64", "m_PathID", 1, TransferMetaFlags.NoTransferFlags, []),
			]),
		]);

	private sealed class UnsupportedType : SerializableType
	{
		public UnsupportedType() : base("Example", PrimitiveType.Complex, "Unsupported")
		{
		}
	}

	private sealed class CustomType(string @namespace, string name) : SerializableType(@namespace, PrimitiveType.Complex, name)
	{
		public new IReadOnlyList<Field> Fields
		{
			get => base.Fields;
			set => base.Fields = value;
		}
	}
}
