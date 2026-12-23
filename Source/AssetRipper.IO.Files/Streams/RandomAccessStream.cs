using Microsoft.Win32.SafeHandles;

namespace AssetRipper.IO.Files.Streams;

/// <summary>
/// Read a slice of a file using a SafeFileHandle directly with System.IO.RandomAccess.
/// This allows a container file with multiple logical files (eg, AssetBundles)
/// to be streamed as if they are separate files, without buffering the entire file at once.
/// </summary>
internal sealed class RandomAccessStream : Stream
{
	public SafeFileHandle Handle { get; }

	public FileStream Parent { get; }

	public long BaseOffset { get; }

	/// <summary>
	/// Raw position in file.
	/// </summary>
	private long position = 0;

	public override bool CanRead => true;

	public override bool CanSeek => true;

	public override bool CanWrite => false;

	public override long Length { get; }

	// position corrected for logical file offset.
	public override long Position
	{
		get => position - BaseOffset;
		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			if (value > long.MaxValue - BaseOffset)
			{
				throw new ArgumentOutOfRangeException(nameof(value), "The requested position exceeds the supported range.");
			}
			position = value + BaseOffset;
		}
	}

	public RandomAccessStream(FileStream parent, long offset, long length)
	{
		ArgumentNullException.ThrowIfNull(parent);
		if (offset < 0 || length < 0 || offset > parent.Length || length > parent.Length - offset)
		{
			throw new ArgumentOutOfRangeException(nameof(offset), "The parent stream is not long enough for the given offset and length.");
		}
		Parent = parent;
		Handle = parent.SafeFileHandle;
		BaseOffset = offset;
		Length = length;
		position = BaseOffset;
	}

	public override void Flush()
	{
		// Read-only streams shouldn't flush.
	}

	public override int Read(byte[] buffer, int offset, int count)
	{
		return Read(buffer.AsSpan(offset, count));
	}

	public override int Read(Span<byte> buffer)
	{
		long toRead = Math.Max(Math.Min(buffer.Length, Length - Position), 0);
		int read = RandomAccess.Read(Handle, buffer[..(int)toRead], position);
		position += read;
		return read;
	}

	public override int ReadByte()
	{
		if (Position >= Length)
		{
			return -1;
		}

		Span<byte> result = stackalloc byte[1];
		int read = RandomAccess.Read(Handle, result, position);
		if (read > 0)
		{
			position += read;
			return result[0];
		}

		return -1;
	}

	public override long Seek(long offset, SeekOrigin origin)
	{
		long originPosition = origin switch
		{
			SeekOrigin.Begin => 0,
			SeekOrigin.Current => Position,
			SeekOrigin.End => Length,
			_ => throw new ArgumentException("Invalid seek origin.", nameof(origin)),
		};

		if (offset < -originPosition || offset > long.MaxValue - originPosition)
		{
			throw new ArgumentOutOfRangeException(nameof(offset), "The requested position exceeds the supported range.");
		}

		Position = originPosition + offset;
		return Position;
	}

	public override void SetLength(long value)
	{
		throw new NotSupportedException();
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		throw new NotSupportedException();
	}


	~RandomAccessStream()
	{
		GC.KeepAlive(Parent);
	}
}
