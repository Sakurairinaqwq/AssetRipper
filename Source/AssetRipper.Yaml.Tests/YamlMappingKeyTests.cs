namespace AssetRipper.Yaml.Tests;

public sealed partial class YamlMappingKeyTests
{
	[Test]
	[Arguments("true")]
	[Arguments("a: b")]
	[Arguments("a,b")]
	public async Task StringMappingKeysUseSafeScalarStyle(string key)
	{
		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add(key, YamlScalarNode.Create(7));

		using StringWriter writer = new() { NewLine = "\n" };
		YamlWriter yamlWriter = new() { IsWriteVersion = false, IsWriteDefaultTag = false };
		yamlWriter.AddDocument(document);
		yamlWriter.Write(writer);

		await Assert.That(writer.ToString()).Contains($"'{key}': 7");
	}

	[Test]
	public async Task FormattedUnityFieldKeysKeepOutputStableForShortAndLongNames()
	{
		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add("m_Name", YamlScalarNode.Create(7));
		string longName = "m_" + new string('A', 140);
		mapping.Add(longName, YamlScalarNode.Create(8));

		using StringWriter writer = new() { NewLine = "\n" };
		YamlWriter yamlWriter = new()
		{
			IsWriteVersion = false,
			IsWriteDefaultTag = false,
			IsFormatKeys = true,
		};
		yamlWriter.AddDocument(document);
		yamlWriter.Write(writer);

		string expectedLongKey = char.ToLowerInvariant(longName[2]) + longName[3..];
		await Assert.That(writer.ToString()).Contains($"name: 7");
		await Assert.That(writer.ToString()).Contains($"{expectedLongKey}: 8");
	}

	[Test]
	[Arguments("m_1")]
	[Arguments("m_true")]
	[Arguments("m_null")]
	[Arguments("m_#comment")]
	[Arguments("m_&anchor")]
	[Arguments("m_*alias")]
	[Arguments("m_!tag")]
	[Arguments("m_|block")]
	[Arguments("m_>folded")]
	[Arguments("m_%directive")]
	[Arguments("m_@reserved")]
	[Arguments("m_`reserved")]
	[Arguments("m_?indicator")]
	[Arguments("m_:indicator")]
	public async Task FormattedKeysThatWouldBecomeYamlSyntaxRemainStringKeys(string key)
	{
		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add(key, YamlScalarNode.Create(7));

		using StringWriter writer = new() { NewLine = "\n" };
		YamlWriter yamlWriter = new()
		{
			IsWriteVersion = false,
			IsWriteDefaultTag = false,
			IsFormatKeys = true,
		};
		yamlWriter.AddDocument(document);
		yamlWriter.Write(writer);

		string output = writer.ToString();
		await Assert.That(output.Trim()).IsEqualTo($"{key}: 7");
	}
}
