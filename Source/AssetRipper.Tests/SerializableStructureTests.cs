using AsmResolver.DotNet;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.Assets.IO.Writing;
using AssetRipper.Import.Structure.Assembly.TypeTrees;
using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.Primitives;
using AssetRipper.SerializationLogic;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Scripts;
using AssetRipper.Assets;
using AssetRipper.Yaml;
using System.Reflection;
using System.Text;

namespace AssetRipper.Tests;

internal class SerializableStructureTests
{
	private class MonoBehaviourWithSerializeReferenceObject : UnityEngine.MonoBehaviour
	{
		[UnityEngine.SerializeReference]
		public UnityEngine.GameObject? gameObject = null;

		public int after = 0;
	}

	[Test]
	public async Task SerializeReferenceUnityObjectReadsAsPointer()
	{
		UnityVersion version = new(6000, 0, 67);
		ModuleDefinition module = ModuleDefinition.FromFile(typeof(MonoBehaviourWithSerializeReferenceObject).Assembly.Location);
		TypeDefinition type = module.GetAllTypes().Single(type => type.FullName == typeof(MonoBehaviourWithSerializeReferenceObject).FullName);
		FieldSerializer serializer = new(version, module.RuntimeContext);
		if (!serializer.TryCreateSerializableType(type, out SerializableType? serializableType, out string? failureReason))
		{
			throw new InvalidOperationException(failureReason);
		}

		SerializableStructure structure = serializableType.CreateSerializableStructure();
		byte[] data = Convert.FromHexString("01000000020000000000000003000000");
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		structure.Read(ref reader, version, default, ITypeResolver.Null);
		int position = reader.Position;
		await Assert.That(structure["gameObject"].AsPPtr.FileID).IsEqualTo(1);
		await Assert.That(structure["gameObject"].AsPPtr.PathID).IsEqualTo(2);
		await Assert.That(structure["after"].AsInt32).IsEqualTo(3);
		await Assert.That(position).IsEqualTo(data.Length);

		using MemoryStream stream = new();
		using AssetWriter writer = new(stream, AssetCreator.CreateCollection(version));
		structure.Write(writer);
		await Assert.That(stream.ToArray().SequenceEqual(data)).IsTrue();
	}

	[Test]
	public async Task StringValuesUseUtf8StringStorage()
	{
		SerializableStructure structure = new StringStorageType().CreateSerializableStructure();
		byte[] data = Convert.FromHexString("0100000061000000010000000400000061626364");
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		structure.Read(ref reader, new UnityVersion(6000), default, ITypeResolver.Null);
		await Assert.That(structure["text"].CValue).IsTypeOf<Utf8String>();
		await Assert.That(structure["text"].AsString.String).IsEqualTo("a");
		await Assert.That(structure["texts"].CValue).IsTypeOf<Utf8String[]>();
		await Assert.That(structure["texts"].AsStringArray[0].String).IsEqualTo("abcd");

		using MemoryStream stream = new();
		using AssetWriter writer = new(stream, AssetCreator.CreateCollection(new UnityVersion(6000)));
		structure.Write(writer);
		await Assert.That(stream.ToArray().SequenceEqual(data)).IsTrue();
	}

	[Test]
	public async Task NestedStringArraysUseUtf8StringStorage()
	{
		SerializableType stringType = new StringType();
		SerializableType type = new StringArrayArrayStorageType(stringType);
		SerializableStructure structure = type.CreateSerializableStructure();
		using MemoryStream inputStream = new();
		using (BinaryWriter input = new(inputStream, Encoding.UTF8, leaveOpen: true))
		{
			input.Write(3);
			input.Write(2);
			WriteAlignedString(input, "x");
			WriteAlignedString(input, "two");
			input.Write(0);
			input.Write(1);
			WriteAlignedString(input, "z");
		}
		byte[] data = inputStream.ToArray();
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		UnityVersion version = new(6000);
		structure.Read(ref reader, version, default, ITypeResolver.Null);

		await Assert.That(structure["texts"].CValue).IsTypeOf<Utf8String[][]>();
		await Assert.That(structure["texts"].AsStringArrayArray[0][0].String).IsEqualTo("x");
		await Assert.That(structure["texts"].AsStringArrayArray[0].Select(value => value.String).SequenceEqual(["x", "two"])).IsTrue();
		await Assert.That(structure["texts"].AsStringArrayArray[1]).IsEmpty();
		await Assert.That(structure["texts"].AsStringArrayArray[2][0].String).IsEqualTo("z");
		TypeTreeNodeStruct tree = TypeTreeNodeStruct.FromSerializableType(type);
		TypeTreeNodeStruct outerArray = tree["texts"];
		await Assert.That(outerArray.IsArray).IsTrue();
		await Assert.That(outerArray["data"].IsArray).IsTrue();
		await Assert.That(outerArray["data"]["data"].TypeName).IsEqualTo("string");

		using MemoryStream stream = new();
		using AssetWriter writer = new(stream, AssetCreator.CreateCollection(version));
		structure.Write(writer);
		await Assert.That(stream.ToArray().SequenceEqual(data)).IsTrue();

		AssetRipper.Assets.Cloning.PPtrConverter converter = new(
			AssetCreator.CreateCollection(version), AssetCreator.CreateCollection(version));
		SerializableStructure copy = type.CreateSerializableStructure();
		copy.CopyValues(structure, converter);
		await Assert.That(copy["texts"].AsStringArrayArray.Select(inner => string.Join(',', inner.Select(value => value.String)))
			.SequenceEqual(["x,two", "", "z"])).IsTrue();
		await Assert.That(ReferenceEquals(structure["texts"].AsStringArrayArray, copy["texts"].AsStringArrayArray)).IsFalse();
		structure["texts"].AsStringArrayArray[0][0] = (Utf8String)"changed";
		await Assert.That(copy["texts"].AsStringArrayArray[0][0].String).IsEqualTo("x");

		using MemoryStream copiedStream = new();
		using AssetWriter copiedWriter = new(copiedStream, AssetCreator.CreateCollection(new UnityVersion(6000)));
		copy.Write(copiedWriter);
		await Assert.That(copiedStream.ToArray().SequenceEqual(data)).IsTrue();

		YamlMappingNode yaml = (YamlMappingNode)new YamlWalker().ExportYamlNode(structure);
		YamlSequenceNode yamlTexts = (YamlSequenceNode)yaml.Children.Single(child => child.Key.ToString() == "texts").Value;
		await Assert.That(yamlTexts.Children).Count().IsEqualTo(3);
		string[] yamlValues = ((YamlSequenceNode)yamlTexts.Children[0]).Children.Cast<YamlScalarNode>().Select(value => value.Value).ToArray();
		await Assert.That(string.Join('|', yamlValues)).IsEqualTo("changed|two");
	}

	[Test]
	public async Task NestedComplexArraysPreserveContentsAcrossWriteCloneAndWalk()
	{
		UnityVersion version = new(6000);
		SerializableType type = new ComplexValueArrayArrayStorageType();
		SerializableStructure structure = type.CreateSerializableStructure();
		byte[] input = Convert.FromHexString("02000000020000000B000000160000000100000021000000");
		EndianSpanReader reader = new(input, EndianType.LittleEndian);
		structure.Read(ref reader, version, default, ITypeResolver.Null);
		IUnityAssetBase[][] values = structure["values"].AsAssetArrayArray;
		await Assert.That(values.Length).IsEqualTo(2);
		await Assert.That(values[0].Select(value => ((SerializableStructure)value)["value"].AsInt32).SequenceEqual([11, 22])).IsTrue();
		await Assert.That(((SerializableStructure)values[1][0])["value"].AsInt32).IsEqualTo(33);

		using MemoryStream stream = new();
		using AssetWriter writer = new(stream, AssetCreator.CreateCollection(version));
		structure.Write(writer);
		await Assert.That(stream.ToArray().SequenceEqual(input)).IsTrue();

		AssetRipper.Assets.Cloning.PPtrConverter converter = new(
			AssetCreator.CreateCollection(version), AssetCreator.CreateCollection(version));
		SerializableStructure clone = type.CreateSerializableStructure();
		clone.CopyValues(structure, converter);
		await Assert.That(clone["values"].AsAssetArrayArray.SelectMany(inner => inner)
			.Select(value => ((SerializableStructure)value)["value"].AsInt32).SequenceEqual([11, 22, 33])).IsTrue();
		await Assert.That(ReferenceEquals(values[0], clone["values"].AsAssetArrayArray[0])).IsFalse();

		YamlMappingNode yaml = (YamlMappingNode)new YamlWalker().ExportYamlNode(structure);
		YamlSequenceNode yamlValues = (YamlSequenceNode)yaml.Children.Single(child => child.Key.ToString() == "values").Value;
		await Assert.That(yamlValues.Children).Count().IsEqualTo(2);
		await Assert.That(((YamlMappingNode)((YamlSequenceNode)yamlValues.Children[0]).Children[0])
			.Children.Single(child => child.Key.ToString() == "value").Value.ToString())
			.IsEqualTo("11");
	}

	[Test]
	public async Task NestedPrimitiveArraysPreserveInnerCountsAndValues()
	{
		UnityVersion version = new(6000);
		SerializableType type = new PrimitiveArrayArrayStorageType();
		SerializableStructure structure = type.CreateSerializableStructure();
		using MemoryStream inputStream = new();
		using (BinaryWriter input = new(inputStream, Encoding.UTF8, leaveOpen: true))
		{
			input.Write(3);
			input.Write(2);
			input.Write(10);
			input.Write(20);
			input.Write(0);
			input.Write(1);
			input.Write(30);
		}
		byte[] data = inputStream.ToArray();
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		structure.Read(ref reader, version, default, ITypeResolver.Null);
		await Assert.That(structure["values"].AsInt32ArrayArray.Select(row => row.ToArray())
			.Select(row => string.Join(',', row)).SequenceEqual(["10,20", "", "30"])).IsTrue();

		using MemoryStream output = new();
		using AssetWriter writer = new(output, AssetCreator.CreateCollection(version));
		structure.Write(writer);
		await Assert.That(Convert.ToHexString(output.ToArray())).IsEqualTo(Convert.ToHexString(data));
	}

	[Test]
	public async Task SByteArraysPreserveValuesWhenCopied()
	{
		UnityVersion version = new(6000);
		SerializableType type = new SByteArrayStorageType();
		SerializableStructure source = type.CreateSerializableStructure();
		byte[] data = Convert.FromHexString("0300000080FF7F");
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		source.Read(ref reader, version, default, ITypeResolver.Null);

		SerializableStructure copy = type.CreateSerializableStructure();
		AssetRipper.Assets.Cloning.PPtrConverter converter = new(
			AssetCreator.CreateCollection(version), AssetCreator.CreateCollection(version));
		copy.CopyValues(source, converter);

		await Assert.That(copy["values"].AsSByteArray.SequenceEqual(new sbyte[] { sbyte.MinValue, -1, sbyte.MaxValue })).IsTrue();
		using MemoryStream output = new();
		using AssetWriter writer = new(output, AssetCreator.CreateCollection(version));
		copy.Write(writer);
		await Assert.That(output.ToArray().SequenceEqual(data)).IsTrue();
	}

	[Test]
	public async Task NegativePairArrayCountIsRejectedAsInvalidData()
	{
		SerializableStructure structure = new PairArrayStorageType().CreateSerializableStructure();
		EndianSpanReader reader = new(Convert.FromHexString("FFFFFFFF"), EndianType.LittleEndian);

		bool rejected = false;
		try
		{
			structure.Read(ref reader, new UnityVersion(6000), default, ITypeResolver.Null);
		}
		catch (InvalidDataException)
		{
			rejected = true;
		}

		await Assert.That(rejected).IsTrue();
	}

	[Test]
	public async Task PairArrayCountRequiresMinimumFieldDataBeforeReadingPairs()
	{
		SerializableStructure structure = new PairArrayStorageType().CreateSerializableStructure();
		// Two pairs of two Int32 values need 16 bytes. Only one pair payload is present.
		EndianSpanReader reader = new(Convert.FromHexString("020000000B00000016000000"), EndianType.LittleEndian);

		bool rejected = false;
		try
		{
			structure.Read(ref reader, new UnityVersion(6000), default, ITypeResolver.Null);
		}
		catch (EndOfStreamException)
		{
			rejected = true;
		}

		int readerPositionAfterValidation = reader.Position;
		await Assert.That(rejected).IsTrue();
		await Assert.That(readerPositionAfterValidation).IsEqualTo(sizeof(int));
	}

	[Test]
	public async Task ComplexTwoDimensionalArrayCountRequiresSpaceForEveryInnerCount()
	{
		SerializableStructure structure = new ComplexArrayArrayStorageType().CreateSerializableStructure();
		// Two outer entries need at least two Int32 inner counts. Only one count is present.
		EndianSpanReader reader = new(Convert.FromHexString("0200000000000000"), EndianType.LittleEndian);

		bool rejected = false;
		try
		{
			structure.Read(ref reader, new UnityVersion(6000), default, ITypeResolver.Null);
		}
		catch (EndOfStreamException)
		{
			rejected = true;
		}

		int readerPositionAfterValidation = reader.Position;
		await Assert.That(rejected).IsTrue();
		// The count guard rejects the payload before reading any inner count.
		await Assert.That(readerPositionAfterValidation).IsEqualTo(sizeof(int));
	}

	[Test]
	public async Task RegistryFramePrecedesTheMarkedFieldAndPreservesNullRecords()
	{
		TypeTree tree = new();
		tree.Nodes.Add(new("MonoBehaviour", "Base", 0, false));
		tree.Nodes.Add(new("int", "before", 1, false));
		tree.Nodes.Add(new("int", "after", 1, false) { TypeFlags = 0x10 });
		TypeTreeNodeStruct.TryMakeFromTypeTree(tree, out TypeTreeNodeStruct root);
		SerializableStructure structure = SerializableTreeType.FromRootNode(root).CreateSerializableStructure();
		byte[] data = Convert.FromHexString("0B000000" + "0300000018000000" + "0000000001000000" + "FEFFFFFFFFFFFFFFFFFFFFFF00000000" + "16000000");
		UnityVersion version = new(6000, 7);
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		structure.Read(ref reader, version, default, ITypeResolver.Null);
		await Assert.That(structure["before"].AsInt32).IsEqualTo(11);
		await Assert.That(structure["after"].AsInt32).IsEqualTo(22);
		SerializableStructure entry = (SerializableStructure)structure["references"].AsStructure["RefIds"].AsAssetArray.Single();
		await Assert.That(entry["rid"].AsInt64).IsEqualTo(-2);

		using MemoryStream stream = new();
		using AssetWriter writer = new(stream, AssetCreator.CreateCollection(version));
		structure.Write(writer);
		await Assert.That(stream.ToArray().SequenceEqual(data)).IsTrue();
	}

	[Test]
	public async Task TerminatedSerializeReferenceRegistryRoundTripsWithTerminusRecord()
	{
		TypeTree tree = new();
		tree.Nodes.Add(new("MonoBehaviour", "Base", 0, false));
		tree.Nodes.Add(new("managedReference", "shape", 1, false) { TypeFlags = 0x10 });
		tree.Nodes.Add(new("int", "id", 2, false));
		if (!TypeTreeNodeStruct.TryMakeFromTypeTree(tree, out TypeTreeNodeStruct root))
		{
			throw new InvalidOperationException("Failed to create the test type tree.");
		}

		SerializableStructure structure = SerializableTreeType.FromRootNode(root).CreateSerializableStructure();
		UnityVersion version = new(2019, 4);
		byte[] input = CreateTerminatedSerializeReferenceData();
		EndianSpanReader reader = new(input, EndianType.LittleEndian);
		structure.Read(ref reader, version, default, CreateSerializeReferenceResolver());
		await Assert.That(reader.Position).IsEqualTo(input.Length);
		await Assert.That(structure["references"].AsStructure[ManagedReferenceTypes.ReferenceIdsFieldName].AsAssetArray)
			.Count().IsEqualTo(1);
		await Assert.That(structure["shape"].AsStructure[ManagedReferenceTypes.IndexFieldName].AsInt32).IsEqualTo(0);

		using MemoryStream output = new();
		using (AssetWriter writer = new(output, AssetCreator.CreateCollection(version)))
		{
			structure.Write(writer);
		}
		await Assert.That(output.ToArray().SequenceEqual(input)).IsTrue();

		SerializableStructure roundTripped = SerializableTreeType.FromRootNode(root).CreateSerializableStructure();
		EndianSpanReader roundTripReader = new(output.ToArray(), EndianType.LittleEndian);
		roundTripped.Read(ref roundTripReader, version, default, CreateSerializeReferenceResolver());
		await Assert.That(roundTripReader.Position).IsEqualTo(output.Length);
		await Assert.That(GetReferencedValue(roundTripped["references"].AsStructure[ManagedReferenceTypes.ReferenceIdsFieldName].AsAssetArray[0]))
			.IsEqualTo(71);
	}

	[Test]
	public async Task SerializeReferenceSlotsAndRegistryRecordsRoundTripWithRecoveredObjectFields()
	{
		TypeTree tree = new();
		tree.Nodes.Add(new("MonoBehaviour", "Base", 0, false));
		tree.Nodes.Add(new("int", "before", 1, false));
		tree.Nodes.Add(new("managedReference", "shape", 1, false) { TypeFlags = 0x10 });
		tree.Nodes.Add(new("SInt64", "rid", 2, false));
		tree.Nodes.Add(new("int", "middle", 1, false));
		tree.Nodes.Add(new("managedRefArrayItem", "shapes", 1, false));
		tree.Nodes.Add(new("Array", "Array", 2, false));
		tree.Nodes.Add(new("int", "size", 3, false));
		tree.Nodes.Add(new("managedRefArrayItem", "data", 3, false));
		tree.Nodes.Add(new("SInt64", "rid", 4, false));
		tree.Nodes.Add(new("int", "after", 1, false));
		if (!TypeTreeNodeStruct.TryMakeFromTypeTree(tree, out TypeTreeNodeStruct root))
		{
			throw new InvalidOperationException("Failed to create the test type tree.");
		}
		SerializableStructure structure = SerializableTreeType.FromRootNode(root).CreateSerializableStructure();
		UnityVersion version = new(6000, 7);
		byte[] input = CreateSerializeReferenceFrameData();
		ITypeResolver resolver = CreateSerializeReferenceResolver();
		EndianSpanReader reader = new(input, EndianType.LittleEndian);
		structure.Read(ref reader, version, default, resolver);
		await Assert.That(reader.Position).IsEqualTo(input.Length);
		await Assert.That(structure.Type.Fields.Select(field => field.Name).SequenceEqual(
			["before", "references", "shape", "middle", "shapes", "after"]))
			.IsTrue();

		SerializableStructure registry = structure["references"].AsStructure;
		IUnityAssetBase[] records = registry[ManagedReferenceTypes.ReferenceIdsFieldName].AsAssetArray;
		await Assert.That(records.Length).IsEqualTo(2);
		await Assert.That(GetReferenceId(records[0])).IsEqualTo(101);
		await Assert.That(GetReferenceId(records[1])).IsEqualTo(202);
		await Assert.That(GetReferencedValue(records[0])).IsEqualTo(12);
		await Assert.That(GetReferencedValue(records[1])).IsEqualTo(34);
		foreach (IUnityAssetBase record in records)
		{
			SerializableStructure recordedType = ((SerializableStructure)record)[ManagedReferenceTypes.TypeFieldName].AsStructure;
			await Assert.That(recordedType[ManagedReferenceTypes.ClassFieldName].AsString.String).IsEqualTo("RecoveredNode");
			await Assert.That(recordedType[ManagedReferenceTypes.NamespaceFieldName].AsString.String).IsEqualTo("Game");
			await Assert.That(recordedType[ManagedReferenceTypes.AssemblyFieldName].AsString.String).IsEqualTo("RecoveredAssembly");
		}
		await Assert.That(structure["shape"].AsStructure[ManagedReferenceTypes.ReferenceIdFieldName].AsInt64).IsEqualTo(101);
		IUnityAssetBase[] arraySlots = structure["shapes"].AsAssetArray;
		await Assert.That(arraySlots.Select(GetReferenceId).SequenceEqual([202L, -2L, 101L, 202L])).IsTrue();

		YamlMappingNode yamlStructure = (YamlMappingNode)new YamlWalker().ExportYamlNode(structure);
		await Assert.That(yamlStructure.Children.Select(child => child.Key.ToString()).SequenceEqual(
			["before", "references", "shape", "middle", "shapes", "after"]))
			.IsTrue();
		YamlDocument yamlDocument = new();
		yamlDocument.CreateMappingRoot().Add("RecoveredHost", yamlStructure);
		using StringWriter yamlText = new();
		YamlWriter yamlWriter = new() { IsWriteVersion = false, IsWriteDefaultTag = false };
		yamlWriter.WriteHead(yamlText);
		yamlWriter.WriteDocument(yamlDocument);
		yamlWriter.WriteTail(yamlText);
		string yaml = yamlText.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
		await Assert.That(yaml.Contains("shape:\n    rid: 101", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("shapes:\n  - rid: 202\n  - rid: -2\n  - rid: 101\n  - rid: 202", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("references:", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("value: 12", StringComparison.Ordinal)).IsTrue();
		await Assert.That(yaml.Contains("value: 34", StringComparison.Ordinal)).IsTrue();

		using MemoryStream output = new();
		using AssetWriter writer = new(output, AssetCreator.CreateCollection(version));
		structure.Write(writer);

		await Assert.That(output.ToArray().SequenceEqual(input)).IsTrue();

		SerializableStructure roundTripped = SerializableTreeType.FromRootNode(root).CreateSerializableStructure();
		EndianSpanReader roundTripReader = new(output.ToArray(), EndianType.LittleEndian);
		roundTripped.Read(ref roundTripReader, version, default, resolver);
		await Assert.That(roundTripReader.Position).IsEqualTo(output.Length);
		IUnityAssetBase[] roundTripRecords = roundTripped["references"].AsStructure[ManagedReferenceTypes.ReferenceIdsFieldName].AsAssetArray;
		await Assert.That(roundTripRecords.Select(GetReferenceId).SequenceEqual([101L, 202L])).IsTrue();
		await Assert.That(roundTripRecords.Select(GetReferencedValue).SequenceEqual([12, 34])).IsTrue();
		await Assert.That(roundTripped["shapes"].AsAssetArray.Select(GetReferenceId).SequenceEqual([202L, -2L, 101L, 202L])).IsTrue();
		await Assert.That(roundTripped.Type.Fields.Select(field => field.Name).SequenceEqual(
			["before", "references", "shape", "middle", "shapes", "after"]))
			.IsTrue();

		RecoveredFieldLayout recoveredLayout = RecoveredScriptFields.MergeLayouts([structure.Type.Fields]);
		string recoveredSource = RecoveredScriptFields.Format(recoveredLayout, "RecoveredHost");
		await Assert.That(recoveredSource.Contains(
			"[UnityEngine.SerializeReference]" + Environment.NewLine + "    public object shape;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(recoveredSource.Contains(
			"[UnityEngine.SerializeReference]" + Environment.NewLine + "    public object[] shapes;", StringComparison.Ordinal)).IsTrue();
		await Assert.That(recoveredSource.Contains(" references;", StringComparison.Ordinal)).IsFalse();
		await Assert.That(recoveredSource.Contains(" rid;", StringComparison.Ordinal)).IsFalse();
	}

	private static byte[] CreateSerializeReferenceFrameData()
	{
		using MemoryStream frameStream = new();
		using (BinaryWriter frame = new(frameStream, Encoding.UTF8, leaveOpen: true))
		{
			frame.Write(1); // one referenced type
			WriteAlignedString(frame, "RecoveredNode");
			WriteAlignedString(frame, "Game");
			WriteAlignedString(frame, "RecoveredAssembly");
			frame.Write(2); // two registry records
			frame.Write(101L);
			frame.Write(0);
			frame.Write(sizeof(int));
			frame.Write(202L);
			frame.Write(0);
			frame.Write(sizeof(int));
			frame.Write(12);
			frame.Write(34);
		}

		using MemoryStream stream = new();
		using (BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(11); // before
			writer.Write(3); // framed managed-reference registry
			writer.Write(checked((uint)frameStream.Length));
			writer.Write(frameStream.ToArray());
			writer.Write(101L); // shape
			writer.Write(22); // middle
			writer.Write(4); // shapes array count
			writer.Write(202L);
			writer.Write(-2L);
			writer.Write(101L);
			writer.Write(202L);
			writer.Write(33); // after
		}
		return stream.ToArray();
	}

	private static byte[] CreateTerminatedSerializeReferenceData()
	{
		using MemoryStream stream = new();
		using (BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(1); // terminated registry format
			WriteAlignedString(writer, "RecoveredNode");
			WriteAlignedString(writer, "Game");
			WriteAlignedString(writer, "RecoveredAssembly");
			writer.Write(71);
			WriteAlignedString(writer, "Terminus");
			WriteAlignedString(writer, "UnityEngine.DMAT");
			WriteAlignedString(writer, "FAKE_ASM");
			writer.Write(0); // indexed managed-reference slot
		}
		return stream.ToArray();
	}

	private static void WriteAlignedString(BinaryWriter writer, string value)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(value);
		writer.Write(bytes.Length);
		writer.Write(bytes);
		while ((writer.BaseStream.Position & 3) != 0)
		{
			writer.Write((byte)0);
		}
	}

	private static long GetReferenceId(IUnityAssetBase asset) =>
		((SerializableStructure)asset)[ManagedReferenceTypes.ReferenceIdFieldName].AsInt64;

	private static int GetReferencedValue(IUnityAssetBase asset) =>
		((SerializableStructure)((SerializableStructure)asset)[ManagedReferenceTypes.DataFieldName].AsAsset)["value"].AsInt32;

	private static ITypeResolver CreateSerializeReferenceResolver()
	{
		SerializedTypeReference referenceType = new()
		{
			ClassName = "RecoveredNode",
			Namespace = "Game",
			AsmName = "RecoveredAssembly.dll",
		};
		referenceType.OldType.Nodes.Add(new("RecoveredNode", "Base", 0, false));
		referenceType.OldType.Nodes.Add(new("int", "value", 1, false));
		Type resolverType = typeof(ITypeResolver).Assembly.GetType(
			"AssetRipper.Import.Structure.Assembly.Serializable.TypeTreeResolver", throwOnError: true)!;
		MethodInfo createMethod = resolverType.GetMethod("Create", BindingFlags.Public | BindingFlags.Static)!;
		return (ITypeResolver)createMethod.Invoke(null, [new[] { referenceType }])!;
	}

	[Test]
	public async Task LeadingRegistryLayoutPreservesTheOriginalScriptLayout()
	{
		SerializableType script = new ScriptWithReferences();
		SerializableType leading = script.WithLeadingManagedReferenceRegistry();

		await Assert.That(leading.Fields.Select(f => f.Name).SequenceEqual(["references", "first", "second"])).IsTrue();
		await Assert.That(script.Fields.Select(f => f.Name).SequenceEqual(["first", "second", "references"])).IsTrue();
		await Assert.That((leading.FullName, leading.MaxDepth, leading.Version, leading.FlowMappedInYaml))
			.IsEqualTo((script.FullName, script.MaxDepth, script.Version, script.FlowMappedInYaml));
	}

	private sealed class ScriptWithReferences : SerializableType
	{
		public ScriptWithReferences() : base("Example", PrimitiveType.Complex, "Script")
		{
			Fields = [new(ManagedReferenceTypes.ManagedReference, 0, "first", false),
				new(ManagedReferenceTypes.ManagedReference, 0, "second", false), ManagedReferenceTypes.RegistryField];
			MaxDepth = ManagedReferenceTypes.Registry.MaxDepth + 1;
		}

		public override int Version => 2;
		public override bool FlowMappedInYaml => true;
	}

	[Test]
	public async Task SphericalHarmonicsL2CanBeRead()
	{
		// https://github.com/AssetRipper/AssetRipper/issues/1970
		SerializableType serializableType = new ParentType();
		await Assert.That(serializableType.Fields).Count().IsEqualTo(1);
		SerializableStructure structure = serializableType.CreateSerializableStructure();
		byte[] data = new byte[27 * sizeof(float)];
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		structure.Read(ref reader, new UnityVersion(6000), default, ITypeResolver.Null);
		await Assert.That(reader.Position).IsEqualTo(data.Length);
	}

	private class ParentType : SerializableType
	{
		public ParentType() : base("Namespace", PrimitiveType.Complex, "Name")
		{
			Fields = [new Field(new SphericalHarmonicsType(), 0, "field", false)];
			MaxDepth = 1;
		}
	}

	private class SphericalHarmonicsType : SerializableType
	{
		public SphericalHarmonicsType() : base("UnityEngine.Rendering", PrimitiveType.Complex, "SphericalHarmonicsL2")
		{
			// Even though its fields are serialized, they don't show up in our algorithm as they are private and have no SerializeField attribute.
			MaxDepth = 0;
		}
	}

	private sealed class StringStorageType : SerializableType
	{
		public StringStorageType() : base("Example", PrimitiveType.Complex, "StringStorage")
		{
			SerializableType stringType = new StringType();
			Fields = [new(stringType, 0, "text", false), new(stringType, 1, "texts", false)];
			MaxDepth = 1;
		}
	}
	private sealed class StringArrayArrayStorageType : SerializableType
	{
		public StringArrayArrayStorageType(SerializableType stringType) : base("Example", PrimitiveType.Complex, "StringArrayArrayStorage")
		{
			Fields = [new(stringType, 2, "texts", false)];
			MaxDepth = 1;
		}
	}

	private sealed class SByteArrayStorageType : SerializableType
	{
		public SByteArrayStorageType() : base("Example", PrimitiveType.Complex, "SByteArrayStorage")
		{
			Fields = [new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.SByte), 1, "values", false)];
			MaxDepth = 1;
		}
	}

	private sealed class PairArrayStorageType : SerializableType
	{
		public PairArrayStorageType() : base("Example", PrimitiveType.Complex, "PairArrayStorage")
		{
			Fields = [new(new PairElementType(), 1, "pairs", false)];
			MaxDepth = 2;
		}
	}

	private sealed class ComplexArrayArrayStorageType : SerializableType
	{
		public ComplexArrayArrayStorageType() : base("Example", PrimitiveType.Complex, "ComplexArrayArrayStorage")
		{
			Fields = [new(new EmptyComplexElementType(), 2, "values", false)];
			MaxDepth = 1;
		}
	}

	private sealed class ComplexValueArrayArrayStorageType : SerializableType
	{
		public ComplexValueArrayArrayStorageType() : base("Example", PrimitiveType.Complex, "ComplexValueArrayArrayStorage")
		{
			Fields = [new(new ComplexValueElementType(), 2, "values", false)];
			MaxDepth = 1;
		}
	}

	private sealed class ComplexValueElementType : SerializableType
	{
		public ComplexValueElementType() : base("Example", PrimitiveType.Complex, "ComplexValueElement")
		{
			Fields = [new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.Int), 0, "value", false)];
			MaxDepth = 1;
		}
	}

	private sealed class PrimitiveArrayArrayStorageType : SerializableType
	{
		public PrimitiveArrayArrayStorageType() : base("Example", PrimitiveType.Complex, "PrimitiveArrayArrayStorage")
		{
			Fields = [new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.Int), 2, "values", false)];
			MaxDepth = 1;
		}
	}

	private sealed class EmptyComplexElementType : SerializableType
	{
		public EmptyComplexElementType() : base("Example", PrimitiveType.Complex, "EmptyComplexElement")
		{
			Fields = [];
			MaxDepth = 0;
		}
	}

	private sealed class PairElementType : SerializableType
	{
		public PairElementType() : base(null, PrimitiveType.Pair, "pair")
		{
			SerializableType intType = SerializablePrimitiveType.GetOrCreate(PrimitiveType.Int);
			Fields = [new(intType, 0, "first", false), new(intType, 0, "second", false)];
			MaxDepth = 1;
		}
	}

	private sealed class StringType : SerializableType
	{
		public StringType() : base(null, PrimitiveType.String, "string")
		{
			MaxDepth = 0;
		}
	}
}
