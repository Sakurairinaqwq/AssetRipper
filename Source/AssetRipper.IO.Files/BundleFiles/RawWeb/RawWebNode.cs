using AssetRipper.IO.Endian;

namespace AssetRipper.IO.Files.BundleFiles.RawWeb;

public sealed record class RawWebNode : Node, IEndianReadable<RawWebNode>
{
	internal const int MinimumSerializedSize = 2 * sizeof(int) + sizeof(byte);

	public static RawWebNode Read(EndianReader reader)
	{
		return Read(reader, reader.BaseStream.Length);
	}

	internal static RawWebNode Read(EndianReader reader, long metadataEnd)
	{
		long remainingBytes = metadataEnd - reader.BaseStream.Position;
		if (remainingBytes <= 0)
		{
			throw new InvalidDataException("Raw/web node path exceeds the metadata boundary.");
		}

		int maximumPathLength = (int)Math.Min(remainingBytes - 2 * sizeof(int), int.MaxValue);
		if (maximumPathLength <= 0 || !reader.ReadStringZeroTerm(maximumPathLength, out var path) || path is null)
		{
			throw new InvalidDataException("Raw/web node path is not terminated within the metadata boundary.");
		}
		if (metadataEnd - reader.BaseStream.Position < 2 * sizeof(int))
		{
			throw new InvalidDataException("Raw/web node fields exceed the metadata boundary.");
		}

		int offset = reader.ReadInt32();
		int size = reader.ReadInt32();
		if (offset < 0 || size < 0)
		{
			throw new InvalidDataException("Raw/web node offset and size must be non-negative.");
		}

		return new()
		{
			Path = path.String,
			Offset = offset,
			Size = size,
		};
	}

	public override void Write(EndianWriter writer)
	{
		writer.WriteStringZeroTerm(Path);
		writer.Write((int)Offset);
		writer.Write((int)Size);
	}
}
