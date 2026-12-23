namespace AssetRipper.Yaml.Tests;

public sealed partial class YamlMappingKeyTests
{
	[Test]
	public async Task EmptyStringMappingKeyIsQuoted()
	{
		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add(string.Empty, YamlScalarNode.Create(7));

		using StringWriter writer = new() { NewLine = "\n" };
		YamlWriter yamlWriter = new() { IsWriteVersion = false, IsWriteDefaultTag = false };
		yamlWriter.AddDocument(document);
		yamlWriter.Write(writer);

		await Assert.That(writer.ToString()).Contains("'': 7");
	}

	[Test]
	public async Task EmptyStringMappingKeyRemainsQuotedWhenFormattingUnityKeys()
	{
		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add(string.Empty, YamlScalarNode.Create(7));

		using StringWriter writer = new() { NewLine = "\n" };
		YamlWriter yamlWriter = new()
		{
			IsWriteVersion = false,
			IsWriteDefaultTag = false,
			IsFormatKeys = true,
		};
		yamlWriter.AddDocument(document);
		yamlWriter.Write(writer);

		await Assert.That(writer.ToString().Trim()).IsEqualTo("'': 7");
	}
}
