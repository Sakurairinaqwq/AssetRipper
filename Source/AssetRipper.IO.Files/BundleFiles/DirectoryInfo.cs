using AssetRipper.IO.Endian;

namespace AssetRipper.IO.Files.BundleFiles;

public sealed record class DirectoryInfo<T> : IEndianReadable<DirectoryInfo<T>>, IEndianWritable where T : Node, IEndianReadable<T>
{
	public static DirectoryInfo<T> Read(EndianReader reader)
	{
		return Read(reader, minimumEntrySize: 1, reader.BaseStream.Length);
	}

	internal static DirectoryInfo<T> Read(EndianReader reader, int minimumEntrySize, long metadataEnd)
	{
		return Read(reader, minimumEntrySize, metadataEnd, static (entryReader, _) => entryReader.ReadEndian<T>());
	}

	internal static DirectoryInfo<T> Read(EndianReader reader, int minimumEntrySize, long metadataEnd, Func<EndianReader, long, T> readNode)
	{
		ArgumentNullException.ThrowIfNull(readNode);
		int count = reader.ReadInt32();
		long remainingBytes = metadataEnd - reader.BaseStream.Position;
		if (minimumEntrySize <= 0 || metadataEnd > reader.BaseStream.Length || remainingBytes < 0
			|| count < 0 || count > remainingBytes / minimumEntrySize)
		{
			throw new InvalidDataException($"Invalid directory node count: {count}.");
		}
		T[] nodes = new T[count];
		for (int i = 0; i < count; i++)
		{
			nodes[i] = readNode(reader, metadataEnd);
		}
		return new()
		{
			Nodes = nodes,
		};
	}

	public void Write(EndianWriter writer)
	{
		writer.WriteEndianArray(Nodes);
	}

	public T[] Nodes { get; set; } = Array.Empty<T>();
}
