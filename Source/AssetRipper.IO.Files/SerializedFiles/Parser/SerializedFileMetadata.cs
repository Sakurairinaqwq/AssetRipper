using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles.IO;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;
using AssetRipper.IO.Files.Streams.Smart;

namespace AssetRipper.IO.Files.SerializedFiles.Parser;

public sealed class SerializedFileMetadata
{
	/// <summary>
	/// Less than 3.5.0
	/// </summary>
	public static bool HasEndian(FormatVersion generation) => generation < FormatVersion.Unknown_9;
	/// <summary>
	/// Less than 3.5.0
	/// </summary>
	public static bool IsMetadataAtTheEnd(FormatVersion generation) => generation < FormatVersion.Unknown_9;

	/// <summary>
	/// 3.0.0b and greater
	/// </summary>
	public static bool HasSignature(FormatVersion generation) => generation >= FormatVersion.Unknown_7;
	/// <summary>
	/// 3.0.0 and greater
	/// </summary>
	public static bool HasPlatform(FormatVersion generation) => generation >= FormatVersion.Unknown_8;
	/// <summary>
	/// 5.0.0Unk2 and greater
	/// </summary>
	public static bool HasEnableTypeTree(FormatVersion generation) => generation >= FormatVersion.HasTypeTreeHashes;
	/// <summary>
	/// 3.0.0b to 4.x.x
	/// </summary>
	public static bool HasLongFileID(FormatVersion generation) => generation >= FormatVersion.Unknown_7 && generation < FormatVersion.Unknown_14;
	/// <summary>
	/// 5.0.0Unk0 and greater
	/// </summary>
	public static bool HasScriptTypes(FormatVersion generation) => generation >= FormatVersion.HasScriptTypeIndex;
	/// <summary>
	/// 1.2.0 and greater
	/// </summary>
	public static bool HasUserInformation(FormatVersion generation) => generation >= FormatVersion.Unknown_5;
	/// <summary>
	/// 2019.2 and greater
	/// </summary>
	public static bool HasRefTypes(FormatVersion generation) => generation >= FormatVersion.SupportsRefObject;

	public void Read(SmartStream stream, SerializedFileHeader header)
	{
		Read((Stream)stream, header);
	}

	internal void Read(Stream stream, SerializedFileHeader header)
	{
		bool swapEndianess = ReadSwapEndianess(stream, header);
		EndianType endianess = swapEndianess ? EndianType.BigEndian : EndianType.LittleEndian;
		if (header.FileSize < 0 || header.FileSize > stream.Length || header.DataOffset < 0
			|| header.MetadataSize < 0 || header.MetadataSize > header.FileSize)
		{
			throw new InvalidDataException("The serialized file has invalid header offsets or sizes.");
		}

		// In older files, object data precedes the metadata. In newer files, metadata precedes object data.
		long objectDataEnd = IsMetadataAtTheEnd(header.Version) ? header.FileSize - header.MetadataSize : header.FileSize;
		long objectDataSize = objectDataEnd - header.DataOffset;
		if (objectDataSize < 0 || objectDataEnd > stream.Length)
		{
			throw new InvalidDataException("The serialized file has an invalid object data range.");
		}
		long metadataEnd = IsMetadataAtTheEnd(header.Version) ? header.FileSize : stream.Position + header.MetadataSize;
		if (metadataEnd < stream.Position || metadataEnd > stream.Length
			|| (!IsMetadataAtTheEnd(header.Version) && metadataEnd > header.DataOffset))
		{
			throw new InvalidDataException("The serialized file has an invalid metadata range.");
		}
		using SerializedReader reader = new SerializedReader(stream, endianess, header.Version, metadataEnd);
		Read(reader, header.DataOffset, objectDataSize);
	}

	private bool ReadSwapEndianess(Stream stream, SerializedFileHeader header)
	{
		if (HasEndian(header.Version))
		{
			int num = stream.ReadByte();
			//This is not and should not be aligned.
			//Aligment only happens for the endian boolean on version 9 and greater.
			//This coincides with endianess being stored in the header on version 9 and greater.
			return num switch
			{
				< 0 => throw new EndOfStreamException(),
				_ => SwapEndianess = num != 0,
			};
		}
		else
		{
			return header.Endianess;
		}
	}

	private void Read(SerializedReader reader, long dataOffset, long dataSize)
	{
		if (HasSignature(reader.Generation))
		{
			string signature = reader.ReadStringZeroTermWithinMetadata();
			if (!UnityVersion.TryParse(signature, out UnityVersion version, out _))
			{
				// Assume version is stripped if it can't be parsed.
				version = default;
			}
			UnityVersion = version;
			reader.Version = version;
		}
		if (HasPlatform(reader.Generation))
		{
			TargetPlatform = (BuildTarget)reader.ReadUInt32();
		}

		EnableTypeTree = ReadEnableTypeTree(reader);

		Types = reader.ReadSerializedTypeArray<SerializedType>(EnableTypeTree);

		if (HasLongFileID(reader.Generation))
		{
			LongFileID = reader.ReadUInt32();
		}

		Object = reader.ReadObjectInfoArray(LongFileID != 0, Types, dataOffset, dataSize);

		if (HasScriptTypes(reader.Generation))
		{
			ScriptTypes = reader.ReadLocalSerializedObjectIdentifierArray();
		}

		Externals = reader.ReadFileIdentifierArray();

		if (HasRefTypes(reader.Generation))
		{
			RefTypes = reader.ReadSerializedTypeArray<SerializedTypeReference>(EnableTypeTree);
		}
		if (reader.Generation >= FormatVersion.SharedSubtreeSupport)
		{
			int count = reader.ReadCount(minimumEntrySize: 20, "shared subtree");
			SharedSubtrees = new TypeTree[count];
			for (int i = 0; i < count; i++)
			{
				TypeTree subtree = new();
				subtree.ReadBlob(reader);
				SharedSubtrees[i] = subtree;
			}
			LinkSharedSubtrees(Types, RefTypes, SharedSubtrees);
		}
		if (HasUserInformation(reader.Generation))
		{
			UserInformation = reader.ReadStringZeroTermWithinMetadata();
		}
	}

	private static bool ReadEnableTypeTree(SerializedReader reader)
	{
		if (HasEnableTypeTree(reader.Generation))
		{
			return reader.ReadBoolean();
		}
		else
		{
			return true;
		}
	}

	internal void Write(SerializedWriter writer)
	{
		if (HasEndian(writer.Generation))
		{
			writer.Write(writer.EndianType == EndianType.BigEndian ? (byte)1 : (byte)0);
		}
		if (HasSignature(writer.Generation))
		{
			writer.WriteStringZeroTerm(UnityVersion.ToString());
		}
		if (HasPlatform(writer.Generation))
		{
			writer.Write((uint)TargetPlatform);
		}
		if (HasEnableTypeTree(writer.Generation))
		{
			writer.Write(EnableTypeTree);
		}

		bool enableTypeTree = !HasEnableTypeTree(writer.Generation) || EnableTypeTree;
		writer.WriteSerializedTypeArray(Types, enableTypeTree);
		if (HasLongFileID(writer.Generation))
		{
			writer.Write(LongFileID);
		}

		writer.WriteObjectInfoArray(Object, LongFileID != 0);

		if (HasScriptTypes(writer.Generation))
		{
			writer.WriteLocalSerializedObjectIdentifierArray(ScriptTypes);
		}
		writer.WriteFileIdentifierArray(Externals);
		if (HasRefTypes(writer.Generation))
		{
			writer.WriteSerializedTypeArray(RefTypes, EnableTypeTree);
		}
		if (writer.Generation >= FormatVersion.SharedSubtreeSupport)
		{
			writer.Write(SharedSubtrees.Length);
			foreach (TypeTree subtree in SharedSubtrees)
			{
				subtree.WriteBlob(writer);
			}
		}
		if (HasUserInformation(writer.Generation))
		{
			writer.WriteStringZeroTerm(UserInformation);
		}
	}

	public UnityVersion UnityVersion { get; set; }
	public BuildTarget TargetPlatform { get; set; }
	public bool EnableTypeTree { get; set; }
	public SerializedType[] Types { get; set; } = [];
	/// <summary>
	/// Indicate that <see cref="ObjectInfo.FileID"/> is 8 bytes size<br/>
	/// Serialized files with this field enabled supposedly don't exist
	/// </summary>
	public uint LongFileID { get; set; }
	public bool SwapEndianess { get; set; }
	public ObjectInfo[] Object { get; set; } = [];
	public LocalSerializedObjectIdentifier[] ScriptTypes { get; set; } = [];
	public FileIdentifier[] Externals { get; set; } = [];
	public Utf8String UserInformation { get; set; } = Utf8String.Empty;
	public SerializedTypeReference[] RefTypes { get; set; } = [];
	public TypeTree[] SharedSubtrees { get; set; } = [];

	internal static void LinkSharedSubtrees(SerializedType[] types, SerializedTypeReference[] refTypes, TypeTree[] subtrees)
	{
		if (subtrees.Length == 0)
		{
			return;
		}
		Dictionary<SerializedTypeBase.Hash128, TypeTree> lookup = subtrees.ToDictionary(tree => tree.ContentHash);
		foreach (TypeTree tree in types.Select(type => type.OldType).Concat(refTypes.Select(type => type.OldType)).Concat(subtrees))
		{
			tree.SharedSubtrees = lookup;
		}
	}
}
