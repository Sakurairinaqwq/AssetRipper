using AssetRipper.Assets;
using AssetRipper.Export.PrimaryContent;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Metadata;
using AssetRipper.IO.Files;
using AssetRipper.Assets.Traversal;
using AssetRipper.Primitives;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AssetRipper.Tests.Traversal;

internal class DefaultJsonWalkerTests
{
	[Test]
	[MethodDataSource(nameof(GetObjectTypes))]
	public async Task SerializedCustomObjectIsValidJson(Type type)
	{
		UnityObjectBase asset = AssetCreator.CreateUnsafe(type);
		StringWriter stringWriter = new(CultureInfo.InvariantCulture) { NewLine = "\n" };
		asset.WalkStandard(new DefaultJsonWalker(stringWriter));
		string json = stringWriter.ToString();
		JsonNode? node = JsonNode.Parse(json);
		await Assert.That(node).IsNotNull();
		await Assert.That(node).IsTypeOf<JsonObject>();
	}

	[Test]
	public async Task FloatingPointPrimitivesUseInvariantCulture()
	{
		using StringWriter floatWriter = new(CultureInfo.GetCultureInfo("fr-FR"));
		DefaultJsonWalker floatWalker = new(floatWriter);
		floatWalker.VisitPrimitive(1.25f);

		using StringWriter doubleWriter = new(CultureInfo.GetCultureInfo("fr-FR"));
		DefaultJsonWalker doubleWalker = new(doubleWriter);
		doubleWalker.VisitPrimitive(1.25d);

		await Assert.That(floatWriter.ToString()).IsEqualTo("1.25");
		await Assert.That(JsonNode.Parse(floatWriter.ToString())).IsNotNull();
		await Assert.That(doubleWriter.ToString()).IsEqualTo("1.25");
		await Assert.That(JsonNode.Parse(doubleWriter.ToString())).IsNotNull();
	}

	[Test]
	public async Task NonFiniteFloatingPointPrimitiveIsValidJson()
	{
		using StringWriter stringWriter = new(CultureInfo.InvariantCulture);
		DefaultJsonWalker walker = new(stringWriter);

		walker.VisitPrimitive(float.NaN);

		JsonNode? node = JsonNode.Parse(stringWriter.ToString());
		await Assert.That(node?.GetValue<string>()).IsEqualTo("NaN");
	}

	[Test]
	public async Task CharacterPrimitiveEscapesQuotes()
	{
		using StringWriter stringWriter = new(CultureInfo.InvariantCulture);
		DefaultJsonWalker walker = new(stringWriter);

		walker.VisitPrimitive('"');

		JsonNode? node = JsonNode.Parse(stringWriter.ToString());
		await Assert.That(node?.GetValue<string>()).IsEqualTo("\"");
	}

	[Test]
	public async Task StringPrimitiveEscapesUnpairedSurrogatesAsUnicodeEscapes()
	{
		using StringWriter stringWriter = new(CultureInfo.InvariantCulture);
		DefaultJsonWalker walker = new(stringWriter);
		string value = "left" + (char)0xD800 + "middle" + (char)0xDC00 + "right";

		walker.VisitPrimitive(value);

		await Assert.That(stringWriter.ToString()).IsEqualTo("\"left\\uD800middle\\uDC00right\"");
		using JsonDocument document = JsonDocument.Parse(stringWriter.ToString());
		await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.String);
	}

	[Test]
	public async Task CharacterPrimitiveEscapesUnpairedSurrogateAsUnicodeEscape()
	{
		using StringWriter stringWriter = new(CultureInfo.InvariantCulture);
		DefaultJsonWalker walker = new(stringWriter);

		walker.VisitPrimitive((char)0xD800);

		await Assert.That(stringWriter.ToString()).IsEqualTo("\"\\uD800\"");
		using JsonDocument document = JsonDocument.Parse(stringWriter.ToString());
		await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.String);
	}

	[Test]
	public async Task DecimalAndNullableDecimalPrimitivesAreInvariantJsonNumbers()
	{
		using StringWriter decimalWriter = new(CultureInfo.GetCultureInfo("fr-FR"));
		DefaultJsonWalker decimalWalker = new(decimalWriter);
		decimalWalker.VisitPrimitive(12.5m);

		using StringWriter nullableDecimalWriter = new(CultureInfo.GetCultureInfo("fr-FR"));
		DefaultJsonWalker nullableDecimalWalker = new(nullableDecimalWriter);
		InvokeVisitPrimitive(nullableDecimalWalker, typeof(decimal?), 12.5m);

		using JsonDocument decimalDocument = JsonDocument.Parse(decimalWriter.ToString());
		using JsonDocument nullableDecimalDocument = JsonDocument.Parse(nullableDecimalWriter.ToString());
		await Assert.That(decimalWriter.ToString()).IsEqualTo("12.5");
		await Assert.That(nullableDecimalWriter.ToString()).IsEqualTo("12.5");
		await Assert.That(decimalDocument.RootElement.ValueKind).IsEqualTo(JsonValueKind.Number);
		await Assert.That(nullableDecimalDocument.RootElement.ValueKind).IsEqualTo(JsonValueKind.Number);
		await Assert.That(decimalDocument.RootElement.GetDecimal()).IsEqualTo(12.5m);
		await Assert.That(nullableDecimalDocument.RootElement.GetDecimal()).IsEqualTo(12.5m);
	}

	[Test]
	public async Task ExportedPPtrJsonUsesInvariantCultureForNegativeIds()
	{
		CultureInfo customCulture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
		customCulture.NumberFormat.NegativeSign = "−";

		using StringWriter pointerWriter = new(customCulture);
		DefaultJsonWalker defaultWalker = new(pointerWriter);
		defaultWalker.VisitPPtr(new PPtr<IUnityObjectBase>(-2, -42));
		using JsonDocument defaultDocument = JsonDocument.Parse(pointerWriter.ToString());
		await Assert.That(defaultDocument.RootElement.GetProperty("m_FileID").GetInt32()).IsEqualTo(-2);
		await Assert.That(defaultDocument.RootElement.GetProperty("m_PathID").GetInt64()).IsEqualTo(-42L);

		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "source-collection";
		ProcessedAssetCollection targetCollection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		targetCollection.Name = "target-collection";
		int dependencyFileId = collection.AddDependency(targetCollection);
		PointerJsonObject asset = new(new AssetInfo(collection, 1, 0), dependencyFileId);
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project");
		JsonContentExtractor extractor = new();
		CultureInfo originalCulture = CultureInfo.CurrentCulture;
		CultureInfo originalUICulture = CultureInfo.CurrentUICulture;
		bool exportResult;
		string json;
		try
		{
			CultureInfo.CurrentCulture = customCulture;
			CultureInfo.CurrentUICulture = customCulture;
			exportResult = extractor.Export(asset, "/project/pointers.json", fileSystem);
			json = fileSystem.File.ReadAllText("/project/pointers.json");
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
			CultureInfo.CurrentUICulture = originalUICulture;
		}

		await Assert.That(exportResult).IsTrue();
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement externalPointer = document.RootElement.GetProperty("externalPointer");
		JsonElement collectionPointer = document.RootElement.GetProperty("collectionPointer");
		JsonElement dependencyPointer = document.RootElement.GetProperty("dependencyPointer");
		await Assert.That(externalPointer.GetProperty("m_FileID").GetInt32()).IsEqualTo(-2);
		await Assert.That(externalPointer.GetProperty("m_PathID").GetInt64()).IsEqualTo(-42L);
		await Assert.That(collectionPointer.GetProperty("m_Collection").GetString()).IsEqualTo(collection.Name);
		await Assert.That(collectionPointer.GetProperty("m_PathID").GetInt64()).IsEqualTo(-43L);
		await Assert.That(dependencyPointer.GetProperty("m_Collection").GetString()).IsEqualTo(targetCollection.Name);
		await Assert.That(dependencyPointer.GetProperty("m_PathID").GetInt64()).IsEqualTo(-44L);
	}

	private static void InvokeVisitPrimitive(DefaultJsonWalker walker, Type valueType, object? value)
	{
		MethodInfo method = typeof(DefaultJsonWalker).GetMethod(nameof(DefaultJsonWalker.VisitPrimitive))!;
		method.MakeGenericMethod(valueType).Invoke(walker, [value]);
	}

	[Test]
	public async Task DuplicateStringDictionaryKeysUsePairArrayAndPreserveEveryValue()
	{
		KeyValuePair<string, int>[] dictionary = [new("shared", 1), new("shared", 2)];
		string json = ExportDictionary(dictionary);
		JsonNode? node = JsonNode.Parse(json);

		await Assert.That(node).IsTypeOf<JsonArray>();
		JsonArray array = (JsonArray)node!;
		await Assert.That(array.Count).IsEqualTo(2);
		await Assert.That(array[0]?["Key"]?.GetValue<string>()).IsEqualTo("shared");
		await Assert.That(array[0]?["Value"]?.GetValue<int>()).IsEqualTo(1);
		await Assert.That(array[1]?["Value"]?.GetValue<int>()).IsEqualTo(2);
	}

	[Test]
	public async Task UniqueStringDictionaryKeysKeepObjectFormat()
	{
		KeyValuePair<string, int>[] dictionary = [new("first", 1), new("second", 2)];
		string json = ExportDictionary(dictionary);
		JsonNode? node = JsonNode.Parse(json);

		await Assert.That(node).IsTypeOf<JsonObject>();
		await Assert.That(node?["first"]?.GetValue<int>()).IsEqualTo(1);
		await Assert.That(node?["second"]?.GetValue<int>()).IsEqualTo(2);
	}

	[Test]
	public async Task NullStringDictionaryKeyUsesPairArrayAndPreservesNullKeyAndValue()
	{
		KeyValuePair<string, string>[] dictionary = [new(null!, null!), new("kept", "value")];
		using JsonDocument document = JsonDocument.Parse(ExportDictionary(dictionary));
		JsonElement array = document.RootElement;

		await Assert.That(array.ValueKind).IsEqualTo(JsonValueKind.Array);
		await Assert.That(array.GetArrayLength()).IsEqualTo(2);
		await Assert.That(array[0].GetProperty("Key").ValueKind).IsEqualTo(JsonValueKind.Null);
		await Assert.That(array[0].GetProperty("Value").ValueKind).IsEqualTo(JsonValueKind.Null);
		await Assert.That(array[1].GetProperty("Key").GetString()).IsEqualTo("kept");
		await Assert.That(array[1].GetProperty("Value").GetString()).IsEqualTo("value");
	}

	private static string ExportDictionary<TKey, TValue>(IReadOnlyCollection<KeyValuePair<TKey, TValue>> dictionary)
		where TKey : notnull
		where TValue : notnull
	{
		using StringWriter stringWriter = new(CultureInfo.InvariantCulture) { NewLine = "\n" };
		DefaultJsonWalker walker = new(stringWriter);
		if (walker.EnterDictionary(dictionary))
		{
			bool isFirst = true;
			foreach (KeyValuePair<TKey, TValue> pair in dictionary)
			{
				if (!isFirst)
				{
					walker.DivideDictionary(dictionary);
				}
				isFirst = false;
				if (walker.EnterDictionaryPair(pair))
				{
					walker.VisitPrimitive(pair.Key);
					walker.DivideDictionaryPair(pair);
					walker.VisitPrimitive(pair.Value);
					walker.ExitDictionaryPair(pair);
				}
			}
			walker.ExitDictionary(dictionary);
		}
		return stringWriter.ToString();
	}

	public static Type[] GetObjectTypes() =>
	[
		typeof(SimpleObject),
		typeof(ParentObject),
		typeof(PrimitiveListObject),
		typeof(ComponentListObject),
		typeof(ListObject),
		typeof(DictionaryObject),
		typeof(PairObject),
	];

	private sealed class PointerJsonObject(AssetInfo assetInfo, int dependencyFileId) : UnityObjectBase(assetInfo)
	{
		public override void WalkStandard(AssetWalker walker)
		{
			if (walker.EnterAsset(this))
			{
				walker.EnterField(this, "externalPointer");
				walker.VisitPPtr(new PPtr<IUnityObjectBase>(-2, -42));
				walker.ExitField(this, "externalPointer");
				walker.DivideAsset(this);
				walker.EnterField(this, "collectionPointer");
				walker.VisitPPtr(new PPtr<IUnityObjectBase>(0, -43));
				walker.ExitField(this, "collectionPointer");
				walker.DivideAsset(this);
				walker.EnterField(this, "dependencyPointer");
				walker.VisitPPtr(new PPtr<IUnityObjectBase>(dependencyFileId, -44));
				walker.ExitField(this, "dependencyPointer");
				walker.ExitAsset(this);
			}
		}
	}
}
