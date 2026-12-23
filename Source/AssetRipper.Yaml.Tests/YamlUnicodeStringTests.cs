namespace AssetRipper.Yaml.Tests;

public sealed class YamlUnicodeStringTests
{
	[Test]
	[Arguments('\u2028')]
	[Arguments('\u2029')]
	public async Task UnicodeLineSeparatorsAreEscapedWithoutFolding(char separator)
	{
		string value = $"left{separator}right";
		YamlScalarNode node = YamlScalarNode.Create(value);

		await Assert.That(node.Value).IsEqualTo(value);
		await Assert.That(node.Style).IsEqualTo(ScalarStyle.DoubleQuoted);
		await Assert.That(node.EmitToString()).IsEqualTo($"\"left\\u{(ushort)separator:X4}right\"");
	}
}
