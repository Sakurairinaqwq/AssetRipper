using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using System.Buffers;

namespace AssetRipper.IO.Files.SerializedFiles.IO;

internal sealed class SerializedReader : EndianReader
{
	public SerializedReader(Stream stream, EndianType endianess, FormatVersion generation)
		: this(stream, endianess, generation, stream.Length)
	{
	}

	public SerializedReader(Stream stream, EndianType endianess, FormatVersion generation, long metadataEnd) : base(stream, endianess)
	{
		Generation = generation;
		MetadataEnd = metadataEnd;
	}

	public FileIdentifier[] ReadFileIdentifierArray()
	{
		int count = ReadCount(FileIdentifier.GetMinimumSerializedSize(Generation), "file identifier");
		FileIdentifier[] array = new FileIdentifier[count];
		for (int i = 0; i < count; i++)
		{
			FileIdentifier instance = new();
			instance.Read(this);
			array[i] = instance;
		}
		return array;
	}

	public LocalSerializedObjectIdentifier[] ReadLocalSerializedObjectIdentifierArray()
	{
		int alignment = ObjectInfo.IsLongID(Generation) ? sizeof(int) : 1;
		int count = ReadCount(LocalSerializedObjectIdentifier.GetMinimumSerializedSize(Generation), "local serialized object identifier", alignment);
		LocalSerializedObjectIdentifier[] array = new LocalSerializedObjectIdentifier[count];
		for (int i = 0; i < count; i++)
		{
			LocalSerializedObjectIdentifier instance = new();
			instance.Read(this);
			array[i] = instance;
		}
		return array;
	}

	public T[] ReadSerializedTypeArray<T>(bool hasTypeTree) where T : SerializedTypeBase, new()
	{
		int count = ReadCount(minimumEntrySize: sizeof(int), "serialized type");
		T[] array = new T[count];
		for (int i = 0; i < count; i++)
		{
			T instance = new();
			instance.Read(this, hasTypeTree);
			array[i] = instance;
		}
		return array;
	}

	public int[] ReadTypeDependencyArray()
	{
		int count = ReadCount(minimumEntrySize: sizeof(int), "type dependency");
		int[] array = new int[count];
		for (int i = 0; i < count; i++)
		{
			array[i] = ReadInt32();
		}
		return array;
	}

	public Utf8String ReadStringZeroTermWithinMetadata()
	{
		if (MetadataEnd <= BaseStream.Position)
		{
			throw new InvalidDataException("String exceeds the serialized metadata boundary.");
		}

		ArrayBufferWriter<byte> buffer = new(16);
		while (BaseStream.Position < MetadataEnd)
		{
			int nextByte = BaseStream.ReadByte();
			if (nextByte < 0)
			{
				throw new EndOfStreamException("Serialized metadata ended before the string terminator.");
			}
			if (nextByte == 0)
			{
				return new Utf8String(buffer.WrittenSpan);
			}
			buffer.GetSpan(1)[0] = (byte)nextByte;
			buffer.Advance(1);
		}

		throw new InvalidDataException("String is not terminated within the serialized metadata boundary.");
	}

	public ObjectInfo[] ReadObjectInfoArray(bool longFileID, ReadOnlySpan<SerializedType> types, long dataOffset, long dataSize)
	{
		int alignment = ObjectInfo.IsLongID(Generation) ? sizeof(int) : 1;
		int count = ReadCount(ObjectInfo.GetMinimumSerializedSize(Generation, longFileID), "object info", alignment);
		ObjectInfo[] array = new ObjectInfo[count];
		for (int i = 0; i < count; i++)
		{
			ObjectInfo instance = new();
			instance.Read(this, longFileID, types, dataOffset, dataSize);
			array[i] = instance;
		}
		return array;
	}

	public FormatVersion Generation { get; }

	public int ReadCount(int minimumEntrySize, string entryName)
	{
		int count = ReadInt32();
		long remainingBytes = MetadataEnd - BaseStream.Position;
		if (count < 0 || remainingBytes < 0 || count > remainingBytes / minimumEntrySize)
		{
			throw new InvalidDataException($"Invalid {entryName} count: {count}.");
		}
		return count;
	}

	internal int ReadCount(int minimumEntrySize, string entryName, int alignment)
	{
		int count = ReadInt32();
		long remainingBytes = MetadataEnd - BaseStream.Position;
		if (count < 0 || remainingBytes < 0 || !CanFitAlignedEntries(count, minimumEntrySize, alignment, BaseStream.Position, remainingBytes))
		{
			throw new InvalidDataException($"Invalid {entryName} count: {count}.");
		}
		return count;
	}

	private static bool CanFitAlignedEntries(int count, int minimumEntrySize, int alignment, long position, long remainingBytes)
	{
		if (count == 0)
		{
			return true;
		}

		long firstEntryPadding = (alignment - (position % alignment)) % alignment;
		long firstEntrySize = firstEntryPadding + minimumEntrySize;
		if (remainingBytes < firstEntrySize)
		{
			return false;
		}

		long paddingBetweenEntries = (alignment - (minimumEntrySize % alignment)) % alignment;
		long subsequentEntrySize = minimumEntrySize + paddingBetweenEntries;
		long maxEntryCount = 1 + (remainingBytes - firstEntrySize) / subsequentEntrySize;
		return count <= maxEntryCount;
	}

	public long MetadataEnd { get; }

	/// <summary>
	/// Gets set after reading the metadata version
	/// </summary>
	public UnityVersion Version { get; set; }
}
