using System.Buffers;
using System.Globalization;

namespace AssetRipper.Yaml;

internal sealed class Emitter
{
	public Emitter(TextWriter writer, bool formatKeys)
	{
		ArgumentNullException.ThrowIfNull(writer);
		m_stream = writer;
		IsFormatKeys = formatKeys;
	}

	public Emitter IncreaseIndent()
	{
		m_indent++;
		return this;
	}

	public Emitter DecreaseIndent()
	{
		if (m_indent == 0)
		{
			throw new Exception($"Increase/decrease indent mismatch");
		}

		m_indent--;
		return this;
	}

	public Emitter Write(char value)
	{
		WriteDelayed();
		m_stream.Write(value);
		return this;
	}

	public Emitter WriteRaw(char value)
	{
		m_stream.Write(value);
		return this;
	}

	/// <summary>
	/// Write a unicode character in the format \uXXXX.
	/// </summary>
	/// <remarks>
	/// Only used in <see cref="ScalarStyle.DoubleQuoted"/> strings.
	/// </remarks>
	/// <param name="value">The character to write.</param>
	/// <returns><see langword="this"/></returns>
	public Emitter WriteRawUnicode(char value)
	{
		m_stream.Write($"\\u{(ushort)value:X4}");
		return this;
	}

	public Emitter Write(byte value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(ushort value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(short value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(uint value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(int value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(ulong value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(long value)
	{
		WriteDelayed();
		WriteInvariantInteger(value);
		return this;
	}

	public Emitter Write(float value)
	{
		WriteDelayed();
		if (float.IsNaN(value))
		{
			m_stream.Write(".nan");
		}
		else if (float.IsPositiveInfinity(value))
		{
			m_stream.Write(".inf");
		}
		else if (float.IsNegativeInfinity(value))
		{
			m_stream.Write("-.inf");
		}
		else
		{
			WriteInvariant(value);
		}
		return this;
	}

	public Emitter Write(double value)
	{
		WriteDelayed();
		if (double.IsNaN(value))
		{
			m_stream.Write(".nan");
		}
		else if (double.IsPositiveInfinity(value))
		{
			m_stream.Write(".inf");
		}
		else if (double.IsNegativeInfinity(value))
		{
			m_stream.Write("-.inf");
		}
		else
		{
			WriteInvariant(value);
		}
		return this;
	}

	public Emitter Write(ReadOnlySpan<char> value)
	{
		if (!value.IsEmpty)
		{
			WriteDelayed();
			m_stream.Write(value);
		}
		return this;
	}

	public Emitter WriteFormat(ReadOnlySpan<char> value)
	{
		if (value.Length == 0)
		{
			// Empty mapping keys must remain explicit YAML strings. An empty plain
			// scalar would emit only the colon and lose the original dictionary key.
			WriteDelayed();
			m_stream.Write("''");
			return this;
		}

		if (value.Length > 0)
		{
			WriteDelayed();
			if (value.Length > 2 && value.StartsWith("m_", StringComparison.Ordinal))
			{
				ReadOnlySpan<char> formatted = value[2..];
				// Unity field names conventionally start with an uppercase letter. When a
				// custom field produces a YAML implicit scalar after removing the prefix,
				// preserve the original key so a YAML reader cannot change its type.
				if (WouldBeImplicitYamlScalar(formatted))
				{
					m_stream.Write(value);
					return this;
				}
				int length = formatted.Length;
				if (length <= StackFormattedKeyLength)
				{
					Span<char> buffer = stackalloc char[length];
					formatted.CopyTo(buffer);
					if (char.IsUpper(buffer[0]))
					{
						buffer[0] = char.ToLowerInvariant(buffer[0]);
					}
					m_stream.Write(buffer);
				}
				else
				{
					char[] buffer = ArrayPool<char>.Shared.Rent(length);
					formatted.CopyTo(buffer);
					if (char.IsUpper(buffer[0]))
					{
						buffer[0] = char.ToLowerInvariant(buffer[0]);
					}
					m_stream.Write(buffer, 0, length);
					ArrayPool<char>.Shared.Return(buffer);
				}
			}
			else
			{
				m_stream.Write(value);
			}
		}
		return this;
	}

	private static bool WouldBeImplicitYamlScalar(ReadOnlySpan<char> value)
	{
		if (value.IsEmpty)
		{
			return true;
		}

		if (value.Equals("null", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("true", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("false", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("yes", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("no", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("on", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("off", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("y", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("n", StringComparison.OrdinalIgnoreCase)
			|| value.Equals("~", StringComparison.Ordinal)
			|| value.Equals("---", StringComparison.Ordinal)
			|| value.Equals("...", StringComparison.Ordinal))
		{
			return true;
		}

		char first = value[0];
		// Formatting strips Unity's m_ prefix. Keep the original key whenever
		// the resulting first character can introduce a YAML indicator.
		return first is >= '0' and <= '9'
			or '-' or '+' or '.'
			or '#' or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`' or '?' or ':';
	}

	public Emitter WriteRaw(ReadOnlySpan<char> value)
	{
		m_stream.Write(value);
		return this;
	}

	public Emitter WriteClose(char @char)
	{
		m_isNeedSeparator = false;
		m_isNeedWhitespace = false;
		m_isNeedLineBreak = false;
		return Write(@char);
	}

	public Emitter WriteClose(ReadOnlySpan<char> @string)
	{
		m_isNeedSeparator = false;
		m_isNeedWhitespace = false;
		return Write(@string);
	}

	public Emitter WriteWhitespace()
	{
		m_isNeedWhitespace = true;
		return this;
	}

	public Emitter WriteSeparator()
	{
		m_isNeedSeparator = true;
		return this;
	}

	public Emitter WriteLine()
	{
		m_isNeedLineBreak = true;
		return this;
	}

	public void WriteMeta(MetaType type, string value)
	{
		Write('%').Write(type.ToStringRepresentation()).WriteWhitespace();
		Write(value).WriteLine();
	}

	public void WriteDelayed()
	{
		if (m_isNeedLineBreak)
		{
			m_stream.Write('\n');
			m_isNeedSeparator = false;
			m_isNeedWhitespace = false;
			m_isNeedLineBreak = false;
			WriteIndent();
		}
		if (m_isNeedSeparator)
		{
			m_stream.Write(',');
			m_isNeedSeparator = false;
		}
		if (m_isNeedWhitespace)
		{
			m_stream.Write(' ');
			m_isNeedWhitespace = false;
		}
	}

	private void WriteInvariant<T>(T value) where T : ISpanFormattable
	{
		Span<char> buffer = stackalloc char[32];
		if (!value.TryFormat(buffer, out int charsWritten, "R", CultureInfo.InvariantCulture))
		{
			throw new InvalidOperationException("The formatted number did not fit in the buffer.");
		}
		m_stream.Write(buffer[..charsWritten]);
	}

	private void WriteInvariantInteger<T>(T value) where T : ISpanFormattable
	{
		Span<char> buffer = stackalloc char[32];
		if (!value.TryFormat(buffer, out int charsWritten, default, CultureInfo.InvariantCulture))
		{
			throw new InvalidOperationException("The formatted integer did not fit in the buffer.");
		}
		m_stream.Write(buffer[..charsWritten]);
	}

	private void WriteIndent()
	{
		if (m_indent > 0)
		{
			ArgumentOutOfRangeException.ThrowIfGreaterThan(m_indent, 1000);
			Span<char> buffer = stackalloc char[m_indent * 2];
			buffer.Fill(' ');
			m_stream.Write(buffer);
		}
	}

	public bool IsFormatKeys { get; }
	internal bool IsKey { get; set; }

	private readonly TextWriter m_stream;

	private int m_indent = 0;
	private bool m_isNeedWhitespace = false;
	private bool m_isNeedSeparator = false;
	private bool m_isNeedLineBreak = false;
	private const int StackFormattedKeyLength = 128;
}
