using AssetRipper.IO.Endian;

namespace AssetRipper.IO.Files.BundleFiles.FileStream;

public sealed record class FileStreamNode : Node, IEndianReadable<FileStreamNode>
{
	internal const int MinimumSerializedSize = 2 * sizeof(long) + sizeof(int) + sizeof(byte);

	public static FileStreamNode Read(EndianReader reader)
	{
		return Read(reader, reader.BaseStream.Length);
	}

	/// <summary>
	/// Reads one node without allowing its null-terminated path to cross the declared metadata boundary.
	/// </summary>
	internal static FileStreamNode Read(EndianReader reader, long metadataEnd)
	{
		if (metadataEnd < reader.BaseStream.Position || metadataEnd > reader.BaseStream.Length
			|| metadataEnd - reader.BaseStream.Position < 2 * sizeof(long) + sizeof(int) + sizeof(byte))
		{
			throw new InvalidDataException("File stream node exceeds the metadata boundary.");
		}

		long offset = reader.ReadInt64();
		long size = reader.ReadInt64();
		NodeFlags flags = (NodeFlags)reader.ReadInt32();
		long remainingBytes = metadataEnd - reader.BaseStream.Position;
		int maximumPathLength = (int)Math.Min(remainingBytes, int.MaxValue);
		if (!reader.ReadStringZeroTerm(maximumPathLength, out Utf8String? path) || path is null)
		{
			throw new InvalidDataException("File stream node path is not terminated within the metadata boundary.");
		}
		if (offset < 0 || size < 0)
		{
			throw new InvalidDataException("File stream node offset and size must be non-negative.");
		}

		return new()
		{
			Offset = offset,
			Size = size,
			Flags = flags,
			Path = path.String,
		};
	}

	public override void Write(EndianWriter writer)
	{
		writer.Write(Offset);
		writer.Write(Size);
		writer.Write((int)Flags);
		writer.WriteStringZeroTerm(Path);
	}

	public NodeFlags Flags { get; set; }
}
