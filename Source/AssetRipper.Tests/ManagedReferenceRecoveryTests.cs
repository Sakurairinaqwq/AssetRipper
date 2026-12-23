using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Cloning;
using AssetRipper.Assets.IO.Writing;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Project;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Import.Structure.Assembly;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.IO.Endian;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SerializationLogic;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.Processing;
using AssetRipper.Yaml;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text;

namespace AssetRipper.Tests;

internal sealed class ManagedReferenceRecoveryTests
{
	private static readonly UnityVersion Version = new(6000, 7);
	private static readonly byte[] MissingPayload = [0xDE, 0xAD, 0xBE, 0xEF, 0x12, 0x34, 0x56, 0x78];
	private static readonly byte[] LayoutMismatchPayload = [34, 0, 0, 0, 0xFE, 0xED, 0xFA, 0xCE];

	[Test]
	public async Task MissingFramedTypePreservesHostFieldsAndFollowingRecords()
	{
		SerializableStructure structure = ReadStructure();
		IUnityAssetBase[] records = structure["references"]["RefIds"].AsAssetArray;
		await Assert.That(structure["before"].AsInt32).IsEqualTo(11);
		await Assert.That(structure["after"].AsInt32).IsEqualTo(22);
		await Assert.That(structure["shape"]["rid"].AsInt64).IsEqualTo(202);
		await Assert.That(records.Length).IsEqualTo(4);
		await Assert.That(((SerializableStructure)records[0])["data"]["value"].AsInt32).IsEqualTo(12);
		await Assert.That(((SerializableStructure)records[2])["data"]["value"].AsInt32).IsEqualTo(34);
		UnresolvedManagedReferenceData data = (UnresolvedManagedReferenceData)((SerializableStructure)records[1])["data"].AsAsset;
		await Assert.That(data.RawData.Span.SequenceEqual(MissingPayload)).IsTrue();
		await Assert.That(data.FailureReason).Contains("MissingNode");
		UnresolvedManagedReferenceData layoutMismatch = (UnresolvedManagedReferenceData)((SerializableStructure)records[3])["data"].AsAsset;
		await Assert.That(layoutMismatch.RawData.Span.SequenceEqual(LayoutMismatchPayload)).IsTrue();
		await Assert.That(layoutMismatch.FailureReason).Contains("does not match its declared size");
		await Assert.That(WriteStructure(structure).SequenceEqual(CreateInput())).IsTrue();

		YamlMappingNode yaml = (YamlMappingNode)new YamlWalker().ExportYamlNode(structure);
		await Assert.That(yaml.Children.Select(child => child.Key.ToString()).SequenceEqual(
			["before", "references", "shape", "after"])).IsTrue();
	}

	[Test]
	public async Task FramedRegistryResolvesEachTypeTableEntryOnlyOnce()
	{
		KnownTypeResolver resolver = new();
		_ = ReadStructure(resolver);

		await Assert.That(resolver.CallCount).IsEqualTo(2);
	}

	[Test]
	public async Task ClonePreservesKnownAndUnresolvedManagedReferenceData()
	{
		SerializableStructure structure = ReadStructure();
		var collection = AssetCreator.CreateCollection(Version);
		SerializableStructure clone = structure.DeepClone(new PPtrConverter(collection, collection));

		await Assert.That(WriteStructure(clone).SequenceEqual(CreateInput())).IsTrue();
		IUnityAssetBase original = ((SerializableStructure)structure["references"]["RefIds"].AsAssetArray[1])["data"].AsAsset;
		IUnityAssetBase copied = ((SerializableStructure)clone["references"]["RefIds"].AsAssetArray[1])["data"].AsAsset;
		await Assert.That(ReferenceEquals(original, copied)).IsFalse();
		original.Reset();
		await Assert.That(WriteStructure(clone).SequenceEqual(CreateInput())).IsTrue();
	}

	[Test]
	public async Task FramedRecordWithEmptyTypeNameAndPayloadRoundTripsAsUnresolvedData()
	{
		SerializableStructure structure = ReadStructure(CreateInputWithEmptyTypeName());
		IUnityAssetBase[] entries = structure["references"]["RefIds"].AsAssetArray;
		UnresolvedManagedReferenceData data = (UnresolvedManagedReferenceData)((SerializableStructure)entries[0])["data"].AsAsset;
		await Assert.That(data.RawData.Span.SequenceEqual(MissingPayload)).IsTrue();

		SerializableStructure roundTripped = ReadStructure(WriteStructure(structure));
		IUnityAssetBase[] roundTrippedEntries = roundTripped["references"]["RefIds"].AsAssetArray;
		UnresolvedManagedReferenceData roundTrippedData = (UnresolvedManagedReferenceData)((SerializableStructure)roundTrippedEntries[0])["data"].AsAsset;
		await Assert.That(roundTripped["before"].AsInt32).IsEqualTo(11);
		await Assert.That(roundTripped["shape"]["rid"].AsInt64).IsEqualTo(55);
		await Assert.That(roundTripped["after"].AsInt32).IsEqualTo(22);
		await Assert.That(roundTrippedData.RawData.Span.SequenceEqual(MissingPayload)).IsTrue();
	}

	[Test]
	public async Task PostExporterWritesValidRecordsForMultipleHostsAndClearsStaleData()
	{
		ProcessedAssetCollection firstCollection = AssetCreator.CreateCollection(Version);
		firstCollection.Name = "first.assets";
		firstCollection.FilePath = "Assets/first.assets";
		ProcessedAssetCollection secondCollection = new(firstCollection.Bundle);
		secondCollection.SetLayout(Version);
		secondCollection.Name = "second.assets";
		secondCollection.FilePath = "Assets/second.assets";

		IMonoBehaviour firstHost = AddHost(firstCollection, "FirstHost");
		IMonoBehaviour secondHost = AddHost(firstCollection, "SecondHost");
		IMonoBehaviour thirdHost = AddHost(secondCollection, "ThirdHost");
		GameData gameData = new((AssetRipper.Assets.Bundles.GameBundle)firstCollection.Bundle, Version, new BaseManager(_ => { }), null);
		FullConfiguration settings = new() { ExportRootPath = "/output" };
		settings.SetProjectSettings(Version);
		VirtualFileSystem fileSystem = new();
		ManagedReferenceDataPostExporter exporter = new();

		exporter.DoPostExport(gameData, settings, fileSystem);
		string manifestPath = fileSystem.Path.Join(settings.AuxiliaryFilesPath, "managed_reference_data.json");
		string dataPath = fileSystem.Path.Join(settings.AuxiliaryFilesPath, "managed_reference_data.bin");
		using (JsonDocument document = JsonDocument.Parse(fileSystem.File.ReadAllBytes(manifestPath)))
		{
			JsonElement[] records = document.RootElement.GetProperty("References").EnumerateArray().ToArray();
			await Assert.That(records.Length).IsEqualTo(6);
			await Assert.That(records.Select(record => record.GetProperty("HostName").GetString()).ToHashSet())
				.IsEquivalentTo(new HashSet<string?> { "FirstHost", "SecondHost", "ThirdHost" });
			await Assert.That(records.Select(record => record.GetProperty("CollectionName").GetString()).ToHashSet())
				.IsEquivalentTo(new HashSet<string?> { "first.assets", "second.assets" });

			byte[] rawData = fileSystem.File.ReadAllBytes(dataPath);
			await Assert.That(rawData.Length).IsEqualTo(3 * (MissingPayload.Length + LayoutMismatchPayload.Length));
			foreach (JsonElement record in records)
			{
				int offset = record.GetProperty("Offset").GetInt32();
				int length = record.GetProperty("Length").GetInt32();
				byte[] expectedPayload = record.GetProperty("Class").GetString() == "MissingNode" ? MissingPayload : LayoutMismatchPayload;
				await Assert.That(rawData.AsSpan(offset, length).SequenceEqual(expectedPayload)).IsTrue();
			}
		}

		firstHost.Structure = null;
		secondHost.Structure = null;
		thirdHost.Structure = null;
		exporter.DoPostExport(gameData, settings, fileSystem);
		using JsonDocument cleared = JsonDocument.Parse(fileSystem.File.ReadAllBytes(manifestPath));
		await Assert.That(cleared.RootElement.GetProperty("References").GetArrayLength()).IsEqualTo(0);
		await Assert.That(fileSystem.File.ReadAllBytes(dataPath)).IsEmpty();
	}

	private static IMonoBehaviour AddHost(ProcessedAssetCollection collection, string name)
	{
		IMonoBehaviour behaviour = collection.CreateMonoBehaviour();
		behaviour.Name = name;
		behaviour.OriginalPath = $"Assets/{name}.asset";
		behaviour.Structure = ReadStructure();
		return behaviour;
	}

	private static SerializableStructure ReadStructure(KnownTypeResolver? resolver = null)
	{
		return ReadStructure(CreateInput(), resolver);
	}

	private static SerializableStructure ReadStructure(byte[] input, KnownTypeResolver? resolver = null)
	{
		SerializableStructure structure = new HostType().CreateSerializableStructure();
		EndianSpanReader reader = new(input, EndianType.LittleEndian);
		var behaviour = AssetCreator.CreateCollection(Version).CreateMonoBehaviour();
		structure.Read(ref reader, Version, behaviour.Collection.Flags, resolver ?? new KnownTypeResolver());
		if (reader.Position != reader.Length)
		{
			throw new InvalidDataException($"The managed reference host was only partially read ({reader.Position} of {reader.Length} bytes).");
		}
		return structure;
	}

	private static byte[] WriteStructure(SerializableStructure structure)
	{
		using MemoryStream stream = new();
		using AssetWriter writer = new(stream, AssetCreator.CreateCollection(Version));
		structure.Write(writer);
		return stream.ToArray();
	}

	private static byte[] CreateInput()
	{
		using MemoryStream payload = new();
		using (BinaryWriter frame = new(payload, Encoding.UTF8, leaveOpen: true))
		{
			frame.Write(2);
			foreach (string type in new[] { "KnownNode", "MissingNode" })
			{
				WriteString(frame, type);
				WriteString(frame, "Game");
				WriteString(frame, "GameAssembly");
			}
			frame.Write(4);
			frame.Write(101L);
			frame.Write(0);
			frame.Write(sizeof(int));
			frame.Write(202L);
			frame.Write(1);
			frame.Write(MissingPayload.Length);
			frame.Write(303L);
			frame.Write(0);
			frame.Write(sizeof(int));
			frame.Write(404L);
			frame.Write(0);
			frame.Write(LayoutMismatchPayload.Length);
			frame.Write(12);
			frame.Write(MissingPayload);
			frame.Write(34);
			frame.Write(LayoutMismatchPayload);
		}
		using MemoryStream result = new();
		using (BinaryWriter writer = new(result, Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(11);
			writer.Write(3);
			writer.Write(checked((int)payload.Length));
			writer.Write(payload.ToArray());
			writer.Write(202L);
			writer.Write(22);
		}
		return result.ToArray();
	}

	private static byte[] CreateInputWithEmptyTypeName()
	{
		using MemoryStream framePayload = new();
		using (BinaryWriter frame = new(framePayload, Encoding.UTF8, leaveOpen: true))
		{
			frame.Write(1);
			WriteString(frame, "");
			WriteString(frame, "Game");
			WriteString(frame, "GameAssembly");
			frame.Write(1);
			frame.Write(55L);
			frame.Write(0);
			frame.Write(MissingPayload.Length);
			frame.Write(MissingPayload);
		}

		using MemoryStream result = new();
		using (BinaryWriter writer = new(result, Encoding.UTF8, leaveOpen: true))
		{
			writer.Write(11);
			writer.Write(3);
			writer.Write(checked((int)framePayload.Length));
			writer.Write(framePayload.ToArray());
			writer.Write(55L);
			writer.Write(22);
		}
		return result.ToArray();
	}

	private static void WriteString(BinaryWriter writer, string value)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(value);
		writer.Write(bytes.Length);
		writer.Write(bytes);
		while ((writer.BaseStream.Position & 3) != 0)
		{
			writer.Write((byte)0);
		}
	}

	private sealed class HostType : SerializableType
	{
		public HostType() : base("Game", PrimitiveType.Complex, "Host")
		{
			SerializableType integer = SerializablePrimitiveType.GetOrCreate(PrimitiveType.Int);
			Fields = [new(integer, 0, "before", false), ManagedReferenceTypes.RegistryField,
				new(ManagedReferenceTypes.ManagedReference, 0, "shape", false), new(integer, 0, "after", false)];
		}
	}

	private sealed class NodeType : SerializableType
	{
		public NodeType() : base("Game", PrimitiveType.Complex, "KnownNode")
		{
			Fields = [new(SerializablePrimitiveType.GetOrCreate(PrimitiveType.Int), 0, "value", false)];
		}
	}

	private sealed class KnownTypeResolver : ITypeResolver
	{
		public int CallCount { get; private set; }

		public bool TryGetSerializableType(ScriptIdentifier scriptID, UnityVersion version,
			[NotNullWhen(true)] out SerializableType? scriptType, [NotNullWhen(false)] out string? failureReason)
		{
			CallCount++;
			if (scriptID.Name == "KnownNode")
			{
				scriptType = new NodeType();
				failureReason = null;
				return true;
			}
			scriptType = null;
			failureReason = "The reference type is missing from this test assembly.";
			return false;
		}
	}
}
