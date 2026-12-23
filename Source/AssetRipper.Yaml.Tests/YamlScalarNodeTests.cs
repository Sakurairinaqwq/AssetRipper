using System.Globalization;
using System.Numerics;

namespace AssetRipper.Yaml.Tests;

public class YamlScalarNodeTests
{
	[Test]
	public async Task NullCharacterIsDoubleQuotedAndEscaped()
	{
		YamlScalarNode node = YamlScalarNode.Create("\0");
		await Assert.That(node.Value).IsEqualTo("\0");
		await Assert.That(node.NodeType).IsEqualTo(YamlNodeType.Scalar);
		await Assert.That(node.Style).IsEqualTo(ScalarStyle.DoubleQuoted);
		await Assert.That(node.EmitToString()).IsEqualTo("\"\\u0000\"");
	}

	[Test]
	public async Task EndOfTextCharacterCausesDoubleQuoting()
	{
		const string someText = "Some text\u0003";
		YamlScalarNode node = YamlScalarNode.Create(someText);
		await Assert.That(node.Value).IsEqualTo(someText);
		await Assert.That(node.NodeType).IsEqualTo(YamlNodeType.Scalar);
		await Assert.That(node.Style).IsEqualTo(ScalarStyle.DoubleQuoted);
		await Assert.That(node.EmitToString()).IsEqualTo("\"Some text\\u0003\"");
	}

	[Test]
	public async Task AsciiCharactersUsePlainStyle()
	{
		const string asciiCharacters = "Ascii Characters";
		YamlScalarNode node = YamlScalarNode.Create(asciiCharacters);
		await Assert.That(node.Value).IsEqualTo(asciiCharacters);
		await Assert.That(node.NodeType).IsEqualTo(YamlNodeType.Scalar);
		await Assert.That(node.Style).IsEqualTo(ScalarStyle.Plain);
		await Assert.That(node.EmitToString()).IsEqualTo(asciiCharacters);
	}

	[Test]
	public async Task EmptyStringIsQuotedAndPreservedAsMappingValue()
	{
		YamlScalarNode node = YamlScalarNode.Create(string.Empty);
		await Assert.That(node.Style).IsEqualTo(ScalarStyle.SingleQuoted);
		await Assert.That(node.EmitToString()).IsEqualTo("''");

		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add("value", string.Empty);
		using StringWriter writer = new() { NewLine = "\n" };
		YamlWriter yamlWriter = new() { IsWriteVersion = false, IsWriteDefaultTag = false };
		yamlWriter.AddDocument(document);
		yamlWriter.Write(writer);

		await Assert.That(writer.ToString()).Contains("value: ''");
	}

	[Test]
	public async Task HashAfterWhitespaceIsQuoted()
	{
		YamlScalarNode node = YamlScalarNode.Create("a #b");

		await Assert.That(node.EmitToString()).IsEqualTo("'a #b'");
	}

	[Test]
	[Arguments("1.5")]
	[Arguments("123")]
	[Arguments("true")]
	[Arguments("null")]
	[Arguments("2024-01-02")]
	[Arguments("2024-1-2")]
	[Arguments("2024-1-20")]
	[Arguments("0b1010")]
	[Arguments("1:20")]
	[Arguments("Y")]
	[Arguments("n")]
	[Arguments("---")]
	[Arguments("...")]
	public async Task StringsThatYamlWouldImplicitlyTypeAreQuoted(string value)
	{
		YamlScalarNode node = YamlScalarNode.Create(value);

		await Assert.That(node.Style).IsEqualTo(ScalarStyle.SingleQuoted);
		await Assert.That(node.EmitToString()).IsEqualTo($"'{value}'");
	}

	[Test]
	[Arguments("|")]
	[Arguments(">")]
	[Arguments("a,b")]
	[Arguments("a[b]")]
	[Arguments("a{b}")]
	public async Task StringsWithYamlSyntaxAreQuoted(string value)
	{
		YamlScalarNode node = YamlScalarNode.Create(value);

		await Assert.That(node.Style).IsEqualTo(ScalarStyle.SingleQuoted);
		await Assert.That(node.EmitToString()).IsEqualTo($"'{value}'");
	}

	[Test]
	public async Task FloatUsesInvariantDecimalSeparator()
	{
		CultureInfo previousCulture = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
			YamlScalarNode floatNode = YamlScalarNode.Create(1.5f);
			await Assert.That(floatNode.Value).IsEqualTo("1.5");
			await Assert.That(floatNode.EmitToString()).IsEqualTo("1.5");
			YamlScalarNode doubleNode = YamlScalarNode.Create(1.5d);
			await Assert.That(doubleNode.Value).IsEqualTo("1.5");
			await Assert.That(doubleNode.EmitToString()).IsEqualTo("1.5");
		}
		finally
		{
			CultureInfo.CurrentCulture = previousCulture;
		}
	}

	[Test]
	public async Task IntegerEmissionUsesInvariantCulture()
	{
		CultureInfo culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
		culture.NumberFormat.NegativeSign = "minus";

		YamlDocument document = new();
		YamlMappingNode mapping = document.CreateMappingRoot();
		mapping.Add("value", YamlScalarNode.Create(-42));
		using StringWriter writer = new(culture) { NewLine = "\n" };
		YamlWriter yamlWriter = new();
		yamlWriter.WriteHead(writer);
		yamlWriter.WriteDocument(document);
		yamlWriter.WriteTail(writer);

		await Assert.That(writer.ToString().Contains("value: -42", StringComparison.Ordinal)).IsTrue();
	}

	[Test]
	public async Task NonFiniteFloatUsesYaml11FloatSyntax()
	{
		await Assert.That(YamlScalarNode.Create(float.NaN).EmitToString()).IsEqualTo(".nan");
		await Assert.That(YamlScalarNode.Create(float.PositiveInfinity).EmitToString()).IsEqualTo(".inf");
		await Assert.That(YamlScalarNode.Create(float.NegativeInfinity).EmitToString()).IsEqualTo("-.inf");
	}

	[Test]
	public async Task NonFiniteDoubleUsesYaml11FloatSyntax()
	{
		await Assert.That(YamlScalarNode.Create(double.NaN).EmitToString()).IsEqualTo(".nan");
		await Assert.That(YamlScalarNode.Create(double.PositiveInfinity).EmitToString()).IsEqualTo(".inf");
		await Assert.That(YamlScalarNode.Create(double.NegativeInfinity).EmitToString()).IsEqualTo("-.inf");
	}

	[Test]
	public async Task ByteListTest() => await NumericListTest<byte>([0x01, 0x02, 0x03], "010203");

	[Test]
	public async Task UInt16ListTest() => await NumericListTest<ushort>([0x0102, 0x0304, 0x0506], "020104030605");

	[Test]
	public async Task UInt32ListTest() => await NumericListTest<uint>([0x01020304, 0x05060708], "0403020108070605");

	[Test]
	public async Task Int32ListTest() => await NumericListTest<int>([-1, unchecked((int)0xB0000000), int.MinValue], "ffffffff000000b000000080");

	[Test]
	public async Task UInt64ListTest() => await NumericListTest<ulong>([0x0102030405060708, 0x090A0B0C0D0E0F10], "0807060504030201100f0e0d0c0b0a09");

	[Test]
	public async Task Int64ListTest() => await NumericListTest<long>([-1L, long.MinValue], "ffffffffffffffff0000000000000080");

	[Test]
	public async Task CharListValueMatchesEmittedHex()
	{
		YamlScalarNode node = YamlScalarNode.CreateHex(['A', 'B']);
		await Assert.That(node.Value).IsEqualTo("41004200");
		await Assert.That(node.EmitToString()).IsEqualTo("41004200");
	}

	[Test]
	public async Task BoolListValueMatchesEmittedHex()
	{
		YamlScalarNode node = YamlScalarNode.CreateHex([true, false]);
		await Assert.That(node.Value).IsEqualTo("0100");
		await Assert.That(node.EmitToString()).IsEqualTo("0100");
	}

	private static async Task NumericListTest<T>(IReadOnlyList<T> list, string expected) where T : unmanaged, INumber<T>
	{
		YamlScalarNode node = YamlScalarNode.CreateHex(list);
		await Assert.That(node.Value).IsEqualTo(expected);
		await Assert.That(node.NodeType).IsEqualTo(YamlNodeType.Scalar);
		await Assert.That(node.Style).IsEqualTo(ScalarStyle.Plain);
		await Assert.That(node.EmitToString()).IsEqualTo(expected);
	}
}
