using AssetRipper.Assets.Generics;
using AssetRipper.Assets.Metadata;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.StaticBatchInfo;
using AssetRipper.Yaml;
using System.Globalization;

namespace AssetRipper.Tests.Traversal;

internal sealed class YamlDictionaryKeyCultureTests
{
	[Test]
	public async Task PrimitiveDictionaryKeysUseCultureInvariantFormatting()
	{
		FloatKeyDictionaryObject asset = AssetCreator.CreateUnsafe<FloatKeyDictionaryObject>();
		CultureInfo originalCulture = CultureInfo.CurrentCulture;
		string englishYaml;
		string germanYaml;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
			englishYaml = ExportYaml(asset);
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
			germanYaml = ExportYaml(asset);
		}
		finally
		{
			CultureInfo.CurrentCulture = originalCulture;
		}

		await Assert.That(germanYaml).IsEqualTo(englishYaml);
		await Assert.That(germanYaml.Contains("1.5: 7", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task StringDictionaryKeyWithYamlSyntaxCharactersIsQuoted()
	{
		StringKeyDictionaryObject asset = AssetCreator.CreateUnsafe<StringKeyDictionaryObject>();
		string yaml = ExportYaml(asset);

		await Assert.That(yaml.Contains("': value': 7", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("'1.5': 8", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("'true': 9", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("'null': 10", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task MappingDictionaryValuesPreserveNumericAndStringKeyTypes()
	{
		MappingValueDictionaryObject asset = AssetCreator.CreateUnsafe<MappingValueDictionaryObject>();
		string yaml = ExportYaml(asset);

		await Assert.That(yaml.Contains("1.5:\n      firstSubMesh:", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("'1.5':\n      firstSubMesh:", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("': value':\n      firstSubMesh:", StringComparison.Ordinal)).IsTrue();
	}

	private static string ExportYaml(CustomInjectedObjectBase asset)
	{
		YamlDocument document = new YamlWalker().ExportYamlDocument(asset, 1);
		using StringWriter writer = new(CultureInfo.InvariantCulture) { NewLine = "\n" };
		YamlWriter yamlWriter = new();
		yamlWriter.WriteHead(writer);
		yamlWriter.WriteDocument(document);
		yamlWriter.WriteTail(writer);
		return writer.ToString();
	}

	private sealed class FloatKeyDictionaryObject : CustomInjectedObjectBase
	{
		private readonly AssetDictionary<float, int> values = new();

		public FloatKeyDictionaryObject(AssetInfo assetInfo) : base(assetInfo)
		{
			values.Add(1.5f, 7);
		}
	}

	private sealed class StringKeyDictionaryObject : CustomInjectedObjectBase
	{
		private readonly AssetDictionary<Utf8String, int> values = new();

		public StringKeyDictionaryObject(AssetInfo assetInfo) : base(assetInfo)
		{
			values.Add(": value", 7);
			values.Add("1.5", 8);
			values.Add("true", 9);
			values.Add("null", 10);
		}
	}

	private sealed class MappingValueDictionaryObject : CustomInjectedObjectBase
	{
		private readonly AssetDictionary<float, StaticBatchInfo> numericKeys = new();
		private readonly AssetDictionary<Utf8String, StaticBatchInfo> stringKeys = new();

		public MappingValueDictionaryObject(AssetInfo assetInfo) : base(assetInfo)
		{
			numericKeys.AddNew().Key = 1.5f;
			stringKeys.AddNew().Key = "1.5";
			stringKeys.AddNew().Key = ": value";
		}
	}
}
