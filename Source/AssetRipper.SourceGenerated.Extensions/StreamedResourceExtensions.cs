using AssetRipper.Assets.Collections;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams;
using AssetRipper.SourceGenerated.Subclasses.StreamedResource;

namespace AssetRipper.SourceGenerated.Extensions;

public static class StreamedResourceExtensions
{
	internal static bool CheckIntegrity(Utf8String? path, ulong offset, ulong size, AssetCollection collection)
	{
		if (Utf8String.IsNullOrEmpty(path))
		{
			return true;
		}

		if (!HasValidStreamRange(offset, size))
		{
			return false;
		}

		if (size == 0)
		{
			// Data might be read by its type for this verison, so we can't even export raw data.
			return false;
		}

		ResourceFile? file = collection.Bundle.ResolveResource(path.String);
		if (file == null)
		{
			return false;
		}

		return file.Stream.Length >= (long)(offset + size);
	}

	internal static byte[]? GetContent(Utf8String? path, ulong offset, ulong size, AssetCollection collection)
	{
		if (Utf8String.IsNullOrEmpty(path))
		{
			return null;
		}

		// Content is returned in a single managed byte array.
		if (!HasValidStreamRange(offset, size) || size > (ulong)Array.MaxLength)
		{
			return null;
		}

		if (size == 0)
		{
			// Data might be read by its type for this verison, so we can't even export raw data.
			return null;
		}

		ResourceFile? file = collection.Bundle.ResolveResource(path.String);
		if (file == null || file.Stream.Length < (long)(offset + size))
		{
			return null;
		}

		byte[] data = new byte[size];
		long originalPosition = file.Stream.Position;
		try
		{
			file.Stream.Position = (long)offset;
			file.Stream.ReadExactly(data);
		}
		finally
		{
			file.Stream.Position = originalPosition;
		}
		return data;
	}

	private static bool HasValidStreamRange(ulong offset, ulong size)
	{
		return offset <= long.MaxValue && size <= (ulong)long.MaxValue - offset;
	}

	public static bool CheckIntegrity(this IStreamedResource streamedResource, AssetCollection collection)
	{
		return CheckIntegrity(streamedResource.Source, streamedResource.Offset, streamedResource.Size, collection);
	}

	public static byte[]? GetContent(this IStreamedResource streamedResource, AssetCollection file)
	{
		return GetContent(streamedResource.Source, streamedResource.Offset, streamedResource.Size, file);
	}

	public static bool TryGetContent(this IStreamedResource streamedResource, AssetCollection file, [NotNullWhen(true)] out byte[]? data)
	{
		data = streamedResource.GetContent(file);
		return !data.IsNullOrEmpty();
	}

	/// <summary>
	/// Copies the declared resource range without allocating an array for its complete contents.
	/// The resource stream position is restored, including when reading or writing fails.
	/// </summary>
	public static bool TryCopyContentTo(this IStreamedResource streamedResource, AssetCollection collection, Stream destination)
	{
		return TryCopyContentTo(streamedResource.Source, streamedResource.Offset, streamedResource.Size, collection, destination);
	}

	internal static bool TryCopyContentTo(Utf8String? path, ulong offset, ulong size, AssetCollection collection, Stream destination)
	{
		ArgumentNullException.ThrowIfNull(destination);
		if (Utf8String.IsNullOrEmpty(path) || !CheckIntegrity(path, offset, size, collection))
		{
			return false;
		}

		ResourceFile? file = collection.Bundle.ResolveResource(path.String);
		if (file is null)
		{
			return false;
		}

		long originalPosition = file.Stream.Position;
		try
		{
			using PartialStream source = new(file.Stream, (long)offset, (long)size);
			source.CopyTo(destination);
			if (source.Position != source.Length)
			{
				throw new EndOfStreamException("The resource stream ended before the declared resource range was copied.");
			}
			return true;
		}
		finally
		{
			file.Stream.Position = originalPosition;
		}
	}

	public static bool IsSet(this IStreamedResource streamedResource) => !Utf8String.IsNullOrEmpty(streamedResource.Source);
}
