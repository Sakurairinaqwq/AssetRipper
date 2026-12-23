using AssetRipper.IO.Files.SerializedFiles.IO;

namespace AssetRipper.IO.Files.SerializedFiles.Parser;

/// <summary>
/// Contains information for a block of raw serialized object data.
/// </summary>
public struct ObjectInfo
{
	/// <summary>
	/// 5.0.0unk and greater / Format Version at least 14
	/// </summary>
	public static bool IsLongID(FormatVersion generation) => generation >= FormatVersion.Unknown_14;

	/// <summary>
	/// Gets whether object identifiers use 64 bits for a serialized file generation and its legacy flag.
	/// </summary>
	public static bool IsLongID(FormatVersion generation, bool longFileID) => IsLongID(generation) || (longFileID && SerializedFileMetadata.HasLongFileID(generation));
	/// <summary>
	/// Less than 5.5.0 / Format Version less than 16
	/// </summary>
	public static bool HasClassID(FormatVersion generation) => generation < FormatVersion.RefactoredClassId;
	/// <summary>
	/// Less than 5.0.0unk / Format Version less than 11
	/// </summary>
	public static bool HasIsDestroyed(FormatVersion generation) => generation < FormatVersion.HasScriptTypeIndex;
	/// <summary>
	/// 5.0.0unk to 5.5.0unk exclusive / Format Version at least 11 but less than 17
	/// </summary>
	public static bool HasScriptTypeIndex(FormatVersion generation) => generation >= FormatVersion.HasScriptTypeIndex && generation < FormatVersion.RefactorTypeData;
	/// <summary>
	/// 5.0.1 to 5.5.0unk exclusive / Format Version at least 15 but less than 17
	/// </summary>
	public static bool HasStripped(FormatVersion generation) => generation >= FormatVersion.SupportsStrippedObject && generation < FormatVersion.RefactorTypeData;
	/// <summary>
	/// 5.5.0unk and greater / Format Version at least 17
	/// </summary>
	public static bool HasSerializedTypeIndex(FormatVersion generation) => generation >= FormatVersion.RefactorTypeData;
	/// <summary>
	/// 2020.1.0 and greater / Format Version at least 22
	/// </summary>
	public static bool HasLargeFilesSupport(FormatVersion generation) => generation >= FormatVersion.LargeFilesSupport;

	internal static int GetMinimumSerializedSize(FormatVersion generation, bool longFileID)
	{
		int size = IsLongID(generation, longFileID) ? sizeof(long) : sizeof(int);
		size += HasLargeFilesSupport(generation) ? sizeof(long) : sizeof(uint);
		size += sizeof(int) * 2; // Object size and serialized type index or type ID.
		if (HasClassID(generation))
		{
			size += sizeof(short);
		}
		if (HasScriptTypeIndex(generation))
		{
			size += sizeof(short);
		}
		else if (HasIsDestroyed(generation))
		{
			size += sizeof(ushort);
		}
		if (HasStripped(generation))
		{
			size += sizeof(bool);
		}
		return size;
	}

	internal void Read(SerializedReader reader, bool longFileID, ReadOnlySpan<SerializedType> types, long dataOffset, long dataSize)
	{
		if (IsLongID(reader.Generation))
		{
			reader.AlignStream();
		}
		if (IsLongID(reader.Generation, longFileID))
		{
			FileID = reader.ReadInt64();
		}
		else
		{
			FileID = reader.ReadInt32();
		}

		/// <summary>
		/// Offset to the object data.<br/>
		/// Add to <see cref="SerializedFileHeader.DataOffset"/> to get the absolute offset within the serialized file.
		/// </summary>
		long byteStart;
		if (HasLargeFilesSupport(reader.Generation))
		{
			byteStart = reader.ReadInt64();
		}
		else
		{
			byteStart = reader.ReadUInt32();
		}

		// Size of the object data.
		int byteSize = reader.ReadInt32();
		long streamLength = reader.BaseStream.Length;
		if (byteSize < 0 || dataOffset < 0 || byteStart < 0 || dataSize < 0 || dataOffset > streamLength
			|| dataSize > streamLength - dataOffset || byteStart > dataSize || byteSize > dataSize - byteStart)
		{
			throw new InvalidDataException($"Object data range exceeds the serialized file: offset {byteStart}, size {byteSize}.");
		}

		// Read object data
		{
			long currentPosition = reader.BaseStream.Position;
			long dataPosition = dataOffset + byteStart;
			reader.BaseStream.Position = dataPosition;
			ObjectData = reader.ReadBytes(byteSize);
			reader.BaseStream.Position = currentPosition;
		}

		if (HasSerializedTypeIndex(reader.Generation))
		{
			SerializedTypeIndex = reader.ReadInt32();
		}
		else
		{
			SerializedTypeIndex = -1;
			TypeID = reader.ReadInt32();
		}
		if (HasClassID(reader.Generation))
		{
			ClassID = reader.ReadInt16();
		}
		if (HasScriptTypeIndex(reader.Generation))
		{
			ScriptTypeIndex = reader.ReadInt16();
		}
		else if (HasIsDestroyed(reader.Generation))
		{
			IsDestroyed = reader.ReadUInt16();
		}
		bool? stripped;
		if (HasStripped(reader.Generation))
		{
			Stripped = reader.ReadBoolean();
			stripped = Stripped;
		}
		else
		{
			Stripped = false;
			stripped = null;
		}
		Type = GetSerializedType(types, stripped, reader.Generation);
		if (Type is not null)
		{
			TypeID = Type.TypeID;
			if (!HasClassID(reader.Generation) && Type.TypeID >= short.MinValue && Type.TypeID <= short.MaxValue)
			{
				ClassID = (short)Type.TypeID;
			}
			if (!HasScriptTypeIndex(reader.Generation))
			{
				ScriptTypeIndex = Type.ScriptTypeIndex;
			}
			if (!HasStripped(reader.Generation))
			{
				Stripped = Type.IsStrippedType;
			}
		}
	}

	internal readonly void Write(SerializedWriter writer, long byteStart, bool longFileID)
	{
		if (IsLongID(writer.Generation))
		{
			writer.AlignStream();
		}
		if (IsLongID(writer.Generation, longFileID))
		{
			writer.Write(FileID);
		}
		else
		{
			writer.Write((int)FileID);
		}

		if (HasLargeFilesSupport(writer.Generation))
		{
			writer.Write(byteStart);
		}
		else
		{
			writer.Write((uint)byteStart);
		}

		writer.Write(ObjectData.Length);
		if (HasSerializedTypeIndex(writer.Generation))
		{
			writer.Write(SerializedTypeIndex);
		}
		else
		{
			writer.Write(TypeID);
		}
		if (HasClassID(writer.Generation))
		{
			writer.Write(ClassID);
		}
		if (HasScriptTypeIndex(writer.Generation))
		{
			writer.Write(ScriptTypeIndex);
		}
		else if (HasIsDestroyed(writer.Generation))
		{
			writer.Write(IsDestroyed);
		}
		if (HasStripped(writer.Generation))
		{
			writer.Write(Stripped);
		}
	}

	public override readonly string ToString()
	{
		return $"{ClassID}[{FileID}]";
	}

	private readonly SerializedType? GetSerializedType(ReadOnlySpan<SerializedType> types, bool? stripped, FormatVersion generation)
	{
		if (HasSerializedTypeIndex(generation))
		{
			if (SerializedTypeIndex == -1 && types.Length == 0)
			{
				return default;
			}
			if (SerializedTypeIndex < 0 || SerializedTypeIndex >= types.Length)
			{
				throw new InvalidDataException($"Invalid serialized type index {SerializedTypeIndex} for {types.Length} types.");
			}
			return types[SerializedTypeIndex];
		}
		else if (types.Length == 0)
		{
			return default; //It's common on Unity 4 and lower for the array to be empty.
		}
		else
		{
			SerializedType? result = null;
			foreach (SerializedType type in types)
			{
				if (type.TypeID == TypeID)
				{
					if (stripped.HasValue && type.IsStrippedType != stripped.Value)
					{
						// If the caller specified a stripped value, skip types that don't match it.
					}
					else if (result is null)
					{
						result = type;
					}
					else
					{
						throw new Exception($"Multiple types with the same ID {TypeID} and stripped {Stripped} found");
					}
				}
			}
			// Keep the object readable when a legacy file references a type that is
			// absent from its type table. The raw object bytes and serialized IDs
			// remain authoritative, and callers can still export it as an unknown
			// object instead of losing the entire serialized file.
			return result;
		}
	}

	/// <summary>
	/// ObjectID<br/>
	/// Unique ID that identifies the object. Can be used as a key for a map.
	/// </summary>
	public long FileID { get; set; }
	/// <summary>
	/// Type ID of the object, which is mapped to <see cref="SerializedType.TypeID"/><br/>
	/// Equals to classID if the object is not MonoBehaviour"/>
	/// </summary>
	public int TypeID { get; set; }
	/// <summary>
	/// Type index in <see cref="SerializedFileMetadata.Types"/> array<br/>
	/// </summary>
	public int SerializedTypeIndex { get; set; }
	/// <summary>
	/// Class ID of the object.
	/// </summary>
	public short ClassID { get; set; }
	public ushort IsDestroyed { get; set; }
	public short ScriptTypeIndex { get; set; }
	public bool Stripped { get; set; }
	public SerializedType? Type { get; set; }
	/// <summary>
	/// The data for the object.
	/// </summary>
	[AllowNull]
	public byte[] ObjectData { readonly get => field ?? []; set; }

	public ObjectInfo()
	{
	}

	public ObjectInfo(SerializedType type)
	{
		Type = type;
		TypeID = type.TypeID;
		if (type.TypeID >= short.MinValue && type.TypeID <= short.MaxValue)
		{
			ClassID = (short)type.TypeID;
		}
		ScriptTypeIndex = type.ScriptTypeIndex;
		Stripped = type.IsStrippedType;
	}

	public override readonly bool Equals([NotNullWhen(true)] object? obj)
	{
		return obj is ObjectInfo other && Equals(other);
	}

	public readonly bool Equals(ObjectInfo other)
	{
		return FileID == other.FileID
			&& TypeID == other.TypeID
			&& SerializedTypeIndex == other.SerializedTypeIndex
			&& ClassID == other.ClassID
			&& IsDestroyed == other.IsDestroyed
			&& ScriptTypeIndex == other.ScriptTypeIndex
			&& Stripped == other.Stripped
			&& EqualityComparer<SerializedType>.Default.Equals(Type, other.Type)
			&& ObjectData.AsSpan().SequenceEqual(other.ObjectData);
	}

	public override readonly int GetHashCode()
	{
		HashCode hash = new();
		hash.Add(FileID);
		hash.Add(TypeID);
		hash.Add(SerializedTypeIndex);
		hash.Add(ClassID);
		hash.Add(IsDestroyed);
		hash.Add(ScriptTypeIndex);
		hash.Add(Stripped);
		hash.Add(Type);
		hash.AddBytes(ObjectData);
		return hash.ToHashCode();
	}

	public static bool operator ==(ObjectInfo left, ObjectInfo right)
	{
		return left.Equals(right);
	}

	public static bool operator !=(ObjectInfo left, ObjectInfo right)
	{
		return !(left == right);
	}
}
