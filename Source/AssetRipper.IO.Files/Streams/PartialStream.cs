namespace AssetRipper.IO.Files.Streams;

/// <summary>
/// A stream implementation for accessing a subset of another stream
/// </summary>
public sealed class PartialStream : Stream
{
	public PartialStream(Stream baseStream, long offset, long length) : this(baseStream, offset, length, true) { }

	public PartialStream(Stream baseStream, long offset, long length, bool leaveOpen)
	{
		ArgumentNullException.ThrowIfNull(baseStream);
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegative(length);
		if (offset > baseStream.Length || length > baseStream.Length - offset)
		{
			throw new ArgumentException("The base stream is not long enough for the given offset and length.");
		}
		m_stream = baseStream;
		m_baseOffset = offset;
		m_length = length;
		m_leaveOpen = leaveOpen;
		m_stream.Position = offset;
	}

	/// <inheritdoc/>
	public override void Flush()
	{
		ThrowIfDisposed();
		m_stream.Flush();
	}

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count)
	{
		ThrowIfDisposed();
		ValidateBuffer(buffer, offset, count);
		long position = Position;
		count = (int)Math.Min(count, m_length - position);
		int read = m_stream.Read(buffer, offset, count);
		return read;
	}

	public override int Read(Span<byte> buffer)
	{
		ThrowIfDisposed();
		long position = Position;
		int count = (int)Math.Min(buffer.Length, m_length - position);
		return m_stream.Read(buffer[..count]);
	}

	public override int ReadByte()
	{
		ThrowIfDisposed();
		return Position >= Length ? -1 : m_stream.ReadByte();
	}

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin)
	{
		ThrowIfDisposed();
		long originPosition = origin switch
		{
			SeekOrigin.Begin => 0,
			SeekOrigin.Current => Position,
			SeekOrigin.End => m_length,
			_ => throw new ArgumentException("Invalid seek origin.", nameof(origin)),
		};
		if (offset < -originPosition || offset > m_length - originPosition)
		{
			throw new ArgumentOutOfRangeException(nameof(offset), "The requested position is outside the partial stream.");
		}

		long position = originPosition + offset;
		Position = position;
		return position;
	}

	/// <inheritdoc/>
	public override void SetLength(long value)
	{
		ThrowIfDisposed();
		throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count)
	{
		ThrowIfDisposed();
		ValidateBuffer(buffer, offset, count);
		long position = Position;
		if (count > m_length - position)
		{
			throw new IOException("The write would extend beyond the partial stream.");
		}
		m_stream.Write(buffer, offset, count);
	}

	/// <inheritdoc/>
	protected override void Dispose(bool disposing)
	{
		if (!m_isDisposed)
		{
			m_isDisposed = true;
			if (!m_leaveOpen)
			{
				m_stream.Dispose();
			}
		}
		base.Dispose(disposing);
	}

	/// <inheritdoc/>
	public override bool CanRead => !m_isDisposed && m_stream.CanRead;
	/// <inheritdoc/>
	public override bool CanSeek => !m_isDisposed && m_stream.CanSeek;
	/// <inheritdoc/>
	public override bool CanWrite => !m_isDisposed && m_stream.CanWrite;
	/// <inheritdoc/>
	public override long Length
	{
		get
		{
			ThrowIfDisposed();
			return m_length;
		}
	}

	/// <inheritdoc/>
	public override long Position
	{
		get
		{
			ThrowIfDisposed();
			long position = m_stream.Position - m_baseOffset;
			if (position < 0 || position > m_length)
			{
				throw new IOException("The base stream position is outside the partial stream.");
			}
			return position;
		}
		set
		{
			ThrowIfDisposed();
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, m_length);
			m_stream.Position = m_baseOffset + value;
		}
	}

	private static void ValidateBuffer(byte[] buffer, int offset, int count)
	{
		ArgumentNullException.ThrowIfNull(buffer);
		ArgumentOutOfRangeException.ThrowIfNegative(offset);
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, buffer.Length);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(count, buffer.Length - offset);
	}

	private void ThrowIfDisposed()
	{
		if (m_isDisposed)
		{
			throw new ObjectDisposedException(nameof(PartialStream));
		}
	}

	private readonly Stream m_stream;
	private readonly long m_baseOffset;
	private readonly long m_length;
	private readonly bool m_leaveOpen;

	private bool m_isDisposed;
}
