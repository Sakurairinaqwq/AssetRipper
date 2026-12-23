using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;
using System.Buffers.Binary;
using System.Text;

namespace AssetRipper.IO.Files.Tests;

internal class SerializedFileTests
{
	[Test]
	[CombinedDataSources]
	public async Task WritingSerializedFileDoesNotThrow([MethodDataSource(nameof(GetFormatVersions))] FormatVersion generation)
	{
		await Assert.That(() =>
		{
			SerializedFileBuilder builder = new() { Generation = generation };
			SerializedFile file = builder.Build();
			using SmartStream stream = SmartStream.CreateMemory();
			file.Write(stream);
		}).ThrowsNothing();
	}

	[Test]
	[CombinedDataSources]
	public async Task WrittenSerializedFileCanBeRead([MethodDataSource(nameof(GetFormatVersions))] FormatVersion generation)
	{
		SerializedFileBuilder builder = new() { Generation = generation };
		SerializedFile file = builder.Build();
		using SmartStream stream = SmartStream.CreateMemory();
		file.Write(stream);
		stream.Flush();
		stream.Position = 0;
		await Assert.That(SerializedFileScheme.Default.CanRead(stream)).IsTrue();
	}

	[Test]
	[CombinedDataSources]
	public async Task ReadingAndWritingAreConsistent([MethodDataSource(nameof(GetFormatVersions))] FormatVersion generation)
	{
		SerializedFileBuilder builder = new() { Generation = generation };
		SerializedFile original = builder.Build();
		await AssertReadingAndWritingAreConsistent(original);
	}

	private static async Task AssertReadingAndWritingAreConsistent(SerializedFile original)
	{
		SerializedFile read;
		{
			using SmartStream stream = SmartStream.CreateMemory();
			original.Write(stream);
			stream.Flush();
			stream.Position = 0;
			read = SerializedFileScheme.Default.Read(stream, original.FilePath, original.Name);
		}

		// Copy FilePath and Name from original to read for comparison since they are not written to the stream
		read.FilePath = original.FilePath;
		read.Name = original.Name;


		{
			await Assert.That(read.Generation).IsEqualTo(original.Generation);
			await Assert.That(read.Version).IsEqualTo(original.Version);
			await Assert.That(read.Platform).IsEqualTo(original.Platform);
			await Assert.That(read.EndianType).IsEqualTo(original.EndianType);
			await Assert.That(read.Flags).IsEqualTo(original.Flags);
			await Assert.That(read.Dependencies.ToArray().SequenceEqual(original.Dependencies.ToArray())).IsTrue();
			await Assert.That(read.Objects.ToArray().SequenceEqual(original.Objects.ToArray())).IsTrue();
			await Assert.That(read.ScriptTypes.ToArray().SequenceEqual(original.ScriptTypes.ToArray())).IsTrue();
			await Assert.That(read.Types.ToArray().SequenceEqual(original.Types.ToArray())).IsTrue();
			await Assert.That(read.RefTypes.SequenceEqual(original.RefTypes)).IsTrue();
			await Assert.That(read.SharedSubtrees.ToArray().SequenceEqual(original.SharedSubtrees.ToArray())).IsTrue();
			await Assert.That(read.UserInformation).IsEqualTo(original.UserInformation);
		}
	}

	[Test]
	public async Task ConstructedSerializedFileCanBeWrittenAndReadCorrectly()
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.LargeFilesSupport,
			Version = new(6000, 1, 0),
			Platform = BuildTarget.StandaloneWin64Player,
			EndianType = EndianType.LittleEndian,
			HasTypeTree = false,
		};
		SerializedType type = new()
		{
			TypeID = 1,
			IsStrippedType = false,
			ScriptTypeIndex = -1,
		};
		ObjectInfo obj = new(type)
		{
			FileID = 1,
			SerializedTypeIndex = 0,
			ObjectData = new Random(42).NextBytes(100),
		};
		builder.Types.Add(type);
		builder.Objects.Add(obj);

		SerializedFile original = builder.Build();
		await AssertReadingAndWritingAreConsistent(original);
	}

	[Test]
	[Arguments(FormatVersion.Unknown_14)]
	[Arguments(FormatVersion.SupportsStrippedObject)]
	public async Task LegacyObjectWithMissingTypeTableEntryRemainsReadable(FormatVersion generation)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = generation,
			Version = new(5, 0),
			EndianType = EndianType.LittleEndian,
			HasTypeTree = false,
		};
		builder.Types.Add(new SerializedType { TypeID = 1, ScriptTypeIndex = -1 });
		builder.Objects.Add(new ObjectInfo
		{
			FileID = 123,
			TypeID = 28,
			ClassID = 28,
			ScriptTypeIndex = -1,
			ObjectData = [0xDE, 0xAD, 0xBE, 0xEF],
		});

		using SmartStream stream = SmartStream.CreateMemory();
		builder.Build().Write(stream);
		stream.Position = 0;
		SerializedFile read = SerializedFileScheme.Default.Read(stream, "", "");

		await Assert.That(read.Objects.Length).IsEqualTo(1);
		await Assert.That(read.Objects[0].Type).IsNull();
		await Assert.That(read.Objects[0].TypeID).IsEqualTo(28);
		await Assert.That(read.Objects[0].ObjectData.SequenceEqual(new byte[] { 0xDE, 0xAD, 0xBE, 0xEF })).IsTrue();
	}

	[Test]
	[Arguments(FormatVersion.HasTypeTreeHashes, EndianType.LittleEndian)]
	[Arguments(FormatVersion.HasTypeTreeHashes, EndianType.BigEndian)]
	[Arguments(FormatVersion.Unknown_14, EndianType.LittleEndian)]
	[Arguments(FormatVersion.Unknown_14, EndianType.BigEndian)]
	[Arguments(FormatVersion.SupportsStrippedObject, EndianType.LittleEndian)]
	[Arguments(FormatVersion.SupportsStrippedObject, EndianType.BigEndian)]
	public async Task LegacyNegativeScriptTypeIdsPreserveHashesAndFollowingMetadata(FormatVersion generation, EndianType endianType)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = generation,
			Version = new(5, 0),
			EndianType = endianType,
			HasTypeTree = false,
			UserInformation = "metadata-tail",
		};
		foreach (int typeId in new[] { -1, -2, int.MinValue })
		{
			builder.Types.Add(new()
			{
				RawTypeID = typeId,
				ScriptTypeIndex = -1,
				ScriptID = new(0x01234567, 0x89ABCDEF, 0x10203040, 0x50607080),
				OldTypeHash = new(0xA1B2C3D4, 0xE5F60718, 0x293A4B5C, 0x6D7E8F90),
			});
		}

		await AssertReadingAndWritingAreConsistent(builder.Build());
	}

	[Test]
	[Arguments(FormatVersion.Unknown_8, EndianType.LittleEndian)]
	[Arguments(FormatVersion.Unknown_8, EndianType.BigEndian)]
	[Arguments(FormatVersion.Unknown_14, EndianType.LittleEndian)]
	[Arguments(FormatVersion.Unknown_14, EndianType.BigEndian)]
	[Arguments(FormatVersion.LargeFilesSupport, EndianType.LittleEndian)]
	[Arguments(FormatVersion.LargeFilesSupport, EndianType.BigEndian)]
	[Arguments(FormatVersion.SharedSubtreeSupport, EndianType.LittleEndian)]
	[Arguments(FormatVersion.SharedSubtreeSupport, EndianType.BigEndian)]
	public async Task EmbeddedSerializedFileUsesItsOwnOriginForAlignmentAndObjectOffsets(FormatVersion generation, EndianType endianType)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = generation,
			Version = new(2022, 3),
			EndianType = endianType,
			HasTypeTree = false,
			UserInformation = "embedded-metadata-tail",
		};
		builder.Objects.Add(new() { FileID = 7, SerializedTypeIndex = -1, ObjectData = [1, 2, 3] });
		builder.Objects.Add(new() { FileID = 9, SerializedTypeIndex = -1, ObjectData = [4, 5, 6, 7, 8] });
		using SmartStream original = SmartStream.CreateMemory();
		builder.Build().Write(original);
		byte[] serializedBytes = original.ToArray();

		foreach (int prefixLength in new[] { 1, 13, 16 })
		{
			using SmartStream embedded = SmartStream.CreateMemory();
			embedded.Write(Enumerable.Repeat((byte)0xCD, prefixLength).ToArray());
			embedded.Write(serializedBytes);
			embedded.Write("suffix"u8);
			embedded.Position = prefixLength;

			SerializedFile read = SerializedFileScheme.Default.Read(embedded, "", "");

			await Assert.That(read.EndianType).IsEqualTo(endianType);
			await Assert.That(read.Generation).IsEqualTo(generation);
			await Assert.That(read.UserInformation.String).IsEqualTo(builder.UserInformation.String);
			await Assert.That(read.Objects[0].FileID).IsEqualTo(7L);
			await Assert.That(read.Objects[1].FileID).IsEqualTo(9L);
			await Assert.That(read.Objects[0].ObjectData.SequenceEqual(builder.Objects[0].ObjectData)).IsTrue();
			await Assert.That(read.Objects[1].ObjectData.SequenceEqual(builder.Objects[1].ObjectData)).IsTrue();
			await Assert.That(embedded.IsNull).IsFalse();
		}
	}

	[Test]
	[Arguments(FormatVersion.Unknown_8)]
	[Arguments(FormatVersion.LargeFilesSupport)]
	public async Task SerializedFileProbeUsesRemainingLengthAndPreservesPrefixPosition(FormatVersion generation)
	{
		using SmartStream original = SmartStream.CreateMemory();
		new SerializedFileBuilder { Generation = generation }.Build().Write(original);
		using SmartStream embedded = SmartStream.CreateMemory();
		const int prefixLength = 13;
		embedded.Write(new byte[prefixLength]);
		embedded.Write(original.ToArray());
		embedded.Position = prefixLength;

		await Assert.That(SerializedFileScheme.Default.CanRead(embedded)).IsTrue();
		await Assert.That(embedded.Position).IsEqualTo((long)prefixLength);
	}

	[Test]
	public async Task ObjectDataOffsetsIncludeEightBytePaddingBetweenObjects()
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.LargeFilesSupport,
			Version = new(6000, 1, 0),
			Platform = BuildTarget.StandaloneWin64Player,
			EndianType = EndianType.LittleEndian,
			HasTypeTree = false,
		};
		SerializedType type = new() { TypeID = 1, ScriptTypeIndex = -1 };
		builder.Types.Add(type);
		builder.Objects.Add(new(type)
		{
			FileID = 1,
			SerializedTypeIndex = 0,
			ObjectData = [0x11],
		});
		builder.Objects.Add(new(type)
		{
			FileID = 2,
			SerializedTypeIndex = 0,
			ObjectData = [0x7B, 0x3C, 0x19],
		});

		SerializedFile file = builder.Build();
		using SmartStream stream = SmartStream.CreateMemory();
		file.Write(stream);
		stream.Position = 0;
		SerializedFile read = SerializedFileScheme.Default.Read(stream, "", "");

		await Assert.That(read.Objects.Length).IsEqualTo(2);
		await Assert.That(read.Objects[0].ObjectData.SequenceEqual(new byte[] { 0x11 })).IsTrue();
		await Assert.That(read.Objects[1].ObjectData.SequenceEqual(new byte[] { 0x7B, 0x3C, 0x19 })).IsTrue();
		await AssertReadingAndWritingAreConsistent(file);
	}

	[Test]
	[Arguments(FormatVersion.ExtractedTypeTreeSupport, 23u)]
	[Arguments(FormatVersion.IndependentTypeTreeVersion, 32u)]
	[Arguments(FormatVersion.ManagedReferenceRegistryFrame, 32u)]
	[Arguments(FormatVersion.SharedSubtreeSupport, 33u)]
	public async Task InlineAndExtractedTreesPreserveTheFollowingMetadata(FormatVersion generation, uint blobVersion)
	{
		SerializedFileBuilder builder = new() { Generation = generation, HasTypeTree = true, UserInformation = "tail" };
		SerializedType type = new() { TypeID = 1, ScriptTypeIndex = -1, TypeDependencies = [0] };
		type.OldType.BlobVersion = blobVersion;
		type.OldType.ContentHash = new(1, 2, 3, 4);
		type.OldType.Nodes.Add(new("int", "Base", 0, false) { TypeStrOffset = 0x800000DE, NameStrOffset = 0x80000037 });
		builder.Types.Add(type);
		SerializedTypeReference external = new() { TypeID = -1, ClassName = "Data", Namespace = "Game", AsmName = "Assembly-CSharp" };
		external.OldType.ContentHash = new(4, 3, 2, 1);
		builder.RefTypes.Add(external);
		builder.Objects.Add(new(type) { ObjectData = [42] });
		await AssertReadingAndWritingAreConsistent(builder.Build());
	}

	[Test]
	public async Task SharedSubtreeUsesLocalHashIndexAndPreservesFieldIdentity()
	{
		SerializedFileBuilder builder = new() { Generation = FormatVersion.SharedSubtreeSupport, HasTypeTree = true };
		TypeTree shared = new() { BlobVersion = 33, ContentHash = new(4, 3, 2, 1) };
		shared.Nodes.Add(new("AABB", "Base", 0, false) { TypeStrOffset = 0x80000000, NameStrOffset = 0x80000037 });
		shared.Nodes.Add(new("int", "size", 1, false) { TypeStrOffset = 0x800000DE, NameStrOffset = 0x8000031B, Index = 1 });
		builder.SharedSubtrees.Add(new() { ContentHash = new(1, 2, 3, 4) });
		builder.SharedSubtrees.Add(shared);
		SerializedType type = new() { TypeID = 1, ScriptTypeIndex = -1 };
		type.OldType.BlobVersion = 33;
		type.OldType.SubtreeHashes = [shared.ContentHash];
		type.OldType.Nodes.Add(new("GameObject", "Base", 0, false) { TypeStrOffset = 0x800000AC, NameStrOffset = 0x80000037 });
		type.OldType.Nodes.Add(new("AABB", "data", 1, false) { TypeStrOffset = 0x80000000, NameStrOffset = 0x8000006A, TypeFlags = 0x20, Index = 1 });
		builder.Types.Add(type);

		using SmartStream stream = SmartStream.CreateMemory();
		builder.Build().Write(stream);
		stream.Position = 0;
		SerializedFile read = SerializedFileScheme.Default.Read(stream, "", "");
		TypeTree tree = read.Types[0].OldType;
		await Assert.That(tree.Nodes.Count).IsEqualTo(2);
		await Assert.That(tree.GetExpandedNodes().Select(n => (n.Name, (int)n.Level, n.Index))
			.SequenceEqual([("Base", 0, 0), ("data", 1, 1), ("size", 2, 2)])).IsTrue();
		await AssertReadingAndWritingAreConsistent(read);
	}

	[Test]
	[CombinedDataSources]
	public async Task SerializeFileHeaderReadingMatchesWriting([MethodDataSource(nameof(GetFormatVersions))] FormatVersion generation)
	{
		SerializedFileHeader header = new()
		{
			Version = generation,
			MetadataSize = 256,//arbitrary number greater than 0
		};
		using MemoryStream stream = new();
		using (EndianWriter writer = new(stream, EndianType.BigEndian))
		{
			header.Write(writer);
		}
		stream.Flush();
		await Assert.That(stream.Position).IsGreaterThan(0);
		stream.Position = 0;
		SerializedFileHeader readHeader = new();
		using (EndianReader reader = new(stream, EndianType.BigEndian))
		{
			readHeader.Read(reader);
		}


		{
			await Assert.That(stream.Position).IsEqualTo(stream.Length);
			await Assert.That(readHeader).IsEqualTo(header);
		}
	}

	[Test]
	public async Task ResolvingExternalBlobDoesNotInlineItOnWrite()
	{
		SerializedFileBuilder builder = new() { Generation = FormatVersion.ExtractedTypeTreeSupport, HasTypeTree = true };
		SerializedType type = new() { TypeID = 1, ScriptTypeIndex = -1 };
		type.OldType.ContentHash = new(0x04030201, 0, 0, 0);
		builder.Types.Add(type);
		SerializedFile file = builder.Build();
		using SmartStream original = SmartStream.CreateMemory();
		file.Write(original);

		byte[] blob = Convert.FromHexString("6D687474170000000100000000000000" +
			"01000000DE000080370000800400000000000000000000000000000000000000");
		using ResourceFile resource = new(blob, "", "01020304000000000000000000000000");
		file.ResolveExternalTypeTrees(new Dictionary<string, ResourceFile> { [resource.Name] = resource });
		await Assert.That(type.OldType.GetExpandedNodes().Single().Type).IsEqualTo("int");
		using SmartStream rewritten = SmartStream.CreateMemory();
		file.Write(rewritten);
		await Assert.That(rewritten.ToArray().SequenceEqual(original.ToArray())).IsTrue();
	}

	[Test]
	public async Task MetadataRoundTripsAcrossEveryGenerationAndEndianMode()
	{
		foreach (FormatVersion generation in GetFormatVersions())
		{
			foreach (EndianType endianType in new[] { EndianType.LittleEndian, EndianType.BigEndian })
			{
				SerializedFileBuilder builder = new()
				{
					Generation = generation,
					Version = new(2022, 3, 17),
					Platform = SerializedFileMetadata.HasPlatform(generation) ? BuildTarget.StandaloneWin64Player : BuildTarget.NoTarget,
					LongFileID = SerializedFileMetadata.HasLongFileID(generation) ? 1u : 0u,
					EndianType = endianType,
					UserInformation = SerializedFileMetadata.HasUserInformation(generation) ? "metadata-boundary-check" : "",
				};
				if (SerializedFileMetadata.HasScriptTypes(generation))
				{
					builder.ScriptTypes.Add(new LocalSerializedObjectIdentifier
					{
						LocalSerializedFileIndex = 2,
						LocalIdentifierInFile = 0x12345678,
					});
				}
				FileIdentifier dependency = new()
				{
					PathNameOrigin = "sharedAssets.asset",
					AssetPath = FileIdentifier.HasAssetPath(generation) ? "archive:/assets/sharedAssets.asset" : "",
					Guid = FileIdentifier.HasHash(generation) ? UnityGuid.Parse("0123456789abcdef0123456789abcdef") : default,
					Type = FileIdentifier.HasHash(generation) ? AssetType.Serialized : default,
				};
				builder.Dependencies.Add(dependency);
				if (generation >= FormatVersion.SharedSubtreeSupport)
				{
					builder.SharedSubtrees.Add(new TypeTree());
				}
				builder.Objects.Add(new ObjectInfo
				{
					FileID = ObjectInfo.IsLongID(generation, builder.LongFileID != 0) ? 0x123456789L : 0x12345678,
					TypeID = 0,
					SerializedTypeIndex = -1,
					ClassID = ObjectInfo.HasClassID(generation) ? (short)28 : (short)0,
					IsDestroyed = ObjectInfo.HasIsDestroyed(generation) ? (ushort)1 : (ushort)0,
					ScriptTypeIndex = ObjectInfo.HasScriptTypeIndex(generation) ? (short)2 : (short)-1,
					Stripped = ObjectInfo.HasStripped(generation),
					ObjectData = [0x10, 0x20, 0x30, 0x40, 0x50],
				});

				SerializedFile original = builder.Build();
				SerializedFile read;
				using (SmartStream stream = SmartStream.CreateMemory())
				{
					original.Write(stream);
					stream.Position = 0;
					read = SerializedFileScheme.Default.Read(stream, "", "");
				}

				await Assert.That(read.Generation).IsEqualTo(generation);
				await Assert.That(read.EndianType).IsEqualTo(endianType);
				await Assert.That(read.LongFileID).IsEqualTo(builder.LongFileID);
				if (SerializedFileMetadata.HasPlatform(generation))
				{
					await Assert.That(read.Platform).IsEqualTo(builder.Platform);
				}
				await Assert.That(read.Objects.Length).IsEqualTo(1);
				await Assert.That(read.Objects[0].FileID).IsEqualTo(original.Objects[0].FileID);
				await Assert.That(read.Objects[0].ObjectData.AsSpan().SequenceEqual(original.Objects[0].ObjectData)).IsTrue();
				await Assert.That(read.Dependencies.Length).IsEqualTo(1);
				await Assert.That(read.Dependencies[0].PathNameOrigin).IsEqualTo("sharedAssets.asset");
				if (FileIdentifier.HasAssetPath(generation))
				{
					await Assert.That(read.Dependencies[0].AssetPath).IsEqualTo("archive:/assets/sharedAssets.asset");
				}
				if (FileIdentifier.HasHash(generation))
				{
					await Assert.That(read.Dependencies[0].Guid).IsEqualTo(dependency.Guid);
					await Assert.That(read.Dependencies[0].Type).IsEqualTo(dependency.Type);
				}
				if (generation >= FormatVersion.SharedSubtreeSupport)
				{
					await Assert.That(read.SharedSubtrees.Length).IsEqualTo(1);
				}
				if (SerializedFileMetadata.HasScriptTypes(generation))
				{
					await Assert.That(read.ScriptTypes.Length).IsEqualTo(1);
					await Assert.That(read.ScriptTypes[0].LocalIdentifierInFile).IsEqualTo(0x12345678);
				}
				if (SerializedFileMetadata.HasUserInformation(generation))
				{
					await Assert.That(read.UserInformation).IsEqualTo("metadata-boundary-check");
				}
			}
		}
	}

	[Test]
	[Arguments(0, -1)]
	[Arguments(0, int.MaxValue)]
	[Arguments(1, -1)]
	[Arguments(1, int.MaxValue)]
	[Arguments(2, -1)]
	[Arguments(2, int.MaxValue)]
	[Arguments(3, -1)]
	[Arguments(3, int.MaxValue)]
	[Arguments(4, -1)]
	[Arguments(4, int.MaxValue)]
	public async Task RejectsInvalidMetadataArrayCount(int arrayIndex, int invalidCount)
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.StoresTypeDependencies,
			Version = new(2019, 4),
			EndianType = EndianType.LittleEndian,
		};
		using SmartStream stream = SmartStream.CreateMemory();
		builder.Build().Write(stream);
		byte[] data = stream.ToArray();

		stream.Position = 0;
		SerializedFileHeader header = new();
		header.Read(stream);
		int serializedTypeCountOffset = (int)stream.Position + Encoding.UTF8.GetByteCount(builder.Version.ToString()) + 1 + sizeof(uint) + sizeof(byte);
		// With empty arrays in generation 21, the type, object, local ID, external, and referenced type counts are consecutive.
		int countOffset = serializedTypeCountOffset + arrayIndex * sizeof(int);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(countOffset), invalidCount);

		using SmartStream corruptedStream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			SerializedFileScheme.Default.Read(corruptedStream, "", "")));
	}

	[Test]
	public async Task RejectsUnterminatedUserInformationBeforeObjectData()
	{
		SerializedFileBuilder builder = new()
		{
			Generation = FormatVersion.StoresTypeDependencies,
			Version = new(2019, 4),
			EndianType = EndianType.LittleEndian,
			UserInformation = "tail",
		};
		builder.Objects.Add(new ObjectInfo { ObjectData = [0, 0, 0] });

		using SmartStream stream = SmartStream.CreateMemory();
		builder.Build().Write(stream);
		byte[] data = stream.ToArray();
		stream.Position = 0;
		SerializedFileHeader header = new();
		header.Read(stream);
		long metadataEnd = stream.Position + header.MetadataSize;
		await Assert.That(data[metadataEnd - 1]).IsEqualTo((byte)0);
		data[metadataEnd - 1] = (byte)'x';

		using SmartStream corruptedStream = SmartStream.CreateMemory(data);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(() =>
			SerializedFileScheme.Default.Read(corruptedStream, "", "")));
		await Assert.That(corruptedStream.Position).IsLessThanOrEqualTo(metadataEnd);
	}

	public static FormatVersion[] GetFormatVersions() => Enum.GetValues<FormatVersion>();
}
