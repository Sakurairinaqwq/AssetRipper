using AssetRipper.Assets;
using AssetRipper.Assets.Metadata;
using AssetRipper.Assets.Traversal;
using AssetRipper.Primitives;
using System.CodeDom.Compiler;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace AssetRipper.Export.PrimaryContent;

public class DefaultJsonWalker : AssetWalker
{
	protected IndentedTextWriter Writer { get; }

	public DefaultJsonWalker(TextWriter textWriter)
	{
		Writer = new IndentedTextWriter(textWriter, "\t");
	}

	public override bool EnterAsset(IUnityAssetBase asset)
	{
		Writer.WriteLine('{');
		Writer.Indent++;
		return true;
	}

	public override void DivideAsset(IUnityAssetBase asset)
	{
		Writer.WriteLine(',');
	}

	public override void ExitAsset(IUnityAssetBase asset)
	{
		Writer.WriteLine();
		Writer.Indent--;
		Writer.Write('}');
	}

	public override bool EnterField(IUnityAssetBase asset, string name)
	{
		WriteJsonString(name);
		Writer.Write(": ");
		return true;
	}

	public override bool EnterList<T>(IReadOnlyList<T> list)
	{
		if (list.Count == 0)
		{
			Writer.Write("[]");
			return false;
		}

		Writer.WriteLine('[');
		Writer.Indent++;
		return true;
	}

	public override void DivideList<T>(IReadOnlyList<T> list)
	{
		Writer.WriteLine(',');
	}

	public override void ExitList<T>(IReadOnlyList<T> list)
	{
		Writer.WriteLine();
		Writer.Indent--;
		Writer.Write(']');
	}

	public override bool EnterDictionary<TKey, TValue>(IReadOnlyCollection<KeyValuePair<TKey, TValue>> dictionary)
	{
		bool useObjectFormat = IsString<TKey>() && !HasDuplicateOrNullKeys(dictionary);
		if (useObjectFormat)
		{
			if (dictionary.Count == 0)
			{
				Writer.Write("{}");
				return false;
			}

			Writer.WriteLine('{');
			Writer.Indent++;
		}
		else
		{
			if (dictionary.Count == 0)
			{
				Writer.Write("[]");
				return false;
			}

			Writer.WriteLine('[');
			Writer.Indent++;
		}
		m_dictionaryObjectFormat.Push(useObjectFormat);
		return true;
	}

	public override void DivideDictionary<TKey, TValue>(IReadOnlyCollection<KeyValuePair<TKey, TValue>> dictionary)
	{
		Writer.WriteLine(',');
	}

	public override void ExitDictionary<TKey, TValue>(IReadOnlyCollection<KeyValuePair<TKey, TValue>> dictionary)
	{
		bool useObjectFormat = m_dictionaryObjectFormat.Pop();
		if (useObjectFormat)
		{
			Writer.WriteLine();
			Writer.Indent--;
			Writer.Write('}');
		}
		else
		{
			Writer.WriteLine();
			Writer.Indent--;
			Writer.Write(']');
		}
	}

	public override bool EnterDictionaryPair<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
	{
		if (m_dictionaryObjectFormat.Peek())
		{
			return true;
		}
		else
		{
			return EnterPair(pair);
		}
	}

	public override void DivideDictionaryPair<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
	{
		if (m_dictionaryObjectFormat.Peek())
		{
			Writer.Write(": ");
		}
		else
		{
			DividePair(pair);
		}
	}

	public override void ExitDictionaryPair<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
	{
		if (m_dictionaryObjectFormat.Peek())
		{
		}
		else
		{
			ExitPair(pair);
		}
	}

	public override bool EnterPair<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
	{
		Writer.WriteLine('{');
		Writer.Indent++;
		Writer.Write("\"Key\": ");
		return true;
	}

	public override void DividePair<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
	{
		Writer.WriteLine(',');
		Writer.Write("\"Value\": ");
	}

	public override void ExitPair<TKey, TValue>(KeyValuePair<TKey, TValue> pair)
	{
		Writer.WriteLine();
		Writer.Indent--;
		Writer.Write('}');
	}

	public override void VisitPrimitive<T>(T value)
	{
		if (value is null)
		{
			Writer.Write("null");
		}
		else if (Nullable.GetUnderlyingType(typeof(T)) is Type underlyingType)
		{
			WriteNullablePrimitive(value, underlyingType);
		}
		else if (typeof(T) == typeof(byte[]))
		{
			Writer.Write('"');
			Writer.Write(Convert.ToBase64String(Unsafe.As<T, byte[]>(ref value), Base64FormattingOptions.None));
			Writer.Write('"');
		}
		else if (typeof(T) == typeof(string))
		{
			WriteJsonString(Unsafe.As<T, string>(ref value));
		}
		else if (typeof(T) == typeof(Utf8String))
		{
			WriteJsonString(Unsafe.As<T, Utf8String>(ref value).String);
		}
		else if (typeof(T) == typeof(bool))
		{
			Writer.Write(Unsafe.As<T, bool>(ref value) ? "true" : "false");
		}
		else if (typeof(T) == typeof(char))
		{
			WriteJsonString(Unsafe.As<T, char>(ref value).ToString());
		}
		else if (typeof(T) == typeof(decimal))
		{
			Writer.Write(Unsafe.As<T, decimal>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(sbyte))
		{
			Writer.Write(Unsafe.As<T, sbyte>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(byte))
		{
			Writer.Write(Unsafe.As<T, byte>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(short))
		{
			Writer.Write(Unsafe.As<T, short>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(ushort))
		{
			Writer.Write(Unsafe.As<T, ushort>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(int))
		{
			Writer.Write(Unsafe.As<T, int>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(uint))
		{
			Writer.Write(Unsafe.As<T, uint>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(long))
		{
			Writer.Write(Unsafe.As<T, long>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(ulong))
		{
			Writer.Write(Unsafe.As<T, ulong>(ref value).ToString(CultureInfo.InvariantCulture));
		}
		else if (typeof(T) == typeof(float))
		{
			WriteFloatingPoint(Unsafe.As<T, float>(ref value));
		}
		else if (typeof(T) == typeof(double))
		{
			WriteFloatingPoint(Unsafe.As<T, double>(ref value));
		}
		else
		{
			WriteJsonString(value?.ToString() ?? "");
		}
	}

	private void WriteNullablePrimitive<T>(T value, Type underlyingType)
	{
		object boxedValue = value!;
		if (underlyingType == typeof(bool))
		{
			Writer.Write((bool)boxedValue ? "true" : "false");
		}
		else if (underlyingType == typeof(char))
		{
			WriteJsonString(((char)boxedValue).ToString());
		}
		else if (underlyingType == typeof(float))
		{
			WriteFloatingPoint((float)boxedValue);
		}
		else if (underlyingType == typeof(double))
		{
			WriteFloatingPoint((double)boxedValue);
		}
		else if (underlyingType == typeof(decimal))
		{
			Writer.Write(((decimal)boxedValue).ToString(CultureInfo.InvariantCulture));
		}
		else if (underlyingType.IsPrimitive)
		{
			Writer.Write(((IFormattable)boxedValue).ToString(null, CultureInfo.InvariantCulture));
		}
		else
		{
			WriteJsonString(boxedValue.ToString() ?? "");
		}
	}

	private void WriteFloatingPoint(float value)
	{
		if (float.IsFinite(value))
		{
			Writer.Write(value.ToString("R", CultureInfo.InvariantCulture));
		}
		else
		{
			WriteJsonString(value.ToString(CultureInfo.InvariantCulture));
		}
	}

	private void WriteFloatingPoint(double value)
	{
		if (double.IsFinite(value))
		{
			Writer.Write(value.ToString("R", CultureInfo.InvariantCulture));
		}
		else
		{
			WriteJsonString(value.ToString(CultureInfo.InvariantCulture));
		}
	}

	protected void WriteJsonString(string value)
	{
		Writer.Write('"');
		for (int i = 0; i < value.Length; i++)
		{
			char character = value[i];
			switch (character)
			{
				case '"':
					Writer.Write("\\\"");
					break;
				case '\\':
					Writer.Write("\\\\");
					break;
				default:
					if (char.IsHighSurrogate(character))
					{
						if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
						{
							Writer.Write(character);
							Writer.Write(value[++i]);
						}
						else
						{
							WriteEscapedCodeUnit(character);
						}
					}
					else if (char.IsLowSurrogate(character) || char.IsControl(character))
					{
						WriteEscapedCodeUnit(character);
					}
					else
					{
						Writer.Write(character);
					}
					break;
			}
		}
		Writer.Write('"');
	}

	private void WriteEscapedCodeUnit(char character)
	{
		Writer.Write("\\u");
		Writer.Write(((int)character).ToString("X4", CultureInfo.InvariantCulture));
	}

	public override void VisitPPtr<TAsset>(PPtr<TAsset> pptr)
	{
		Writer.Write("{ \"m_FileID\": ");
		WriteJsonInteger(pptr.FileID);
		Writer.Write(", \"m_PathID\": ");
		WriteJsonInteger(pptr.PathID);
		Writer.Write(" }");
	}

	protected void WriteJsonInteger(int value) => Writer.Write(value.ToString(CultureInfo.InvariantCulture));

	protected void WriteJsonInteger(long value) => Writer.Write(value.ToString(CultureInfo.InvariantCulture));

	[MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
	private static bool IsString<T>() => typeof(T) == typeof(string) || typeof(T) == typeof(Utf8String);

	private static bool HasDuplicateOrNullKeys<TKey, TValue>(IReadOnlyCollection<KeyValuePair<TKey, TValue>> dictionary)
	{
		HashSet<object?> keys = new();
		foreach (KeyValuePair<TKey, TValue> pair in dictionary)
		{
			if (pair.Key is null || !keys.Add(pair.Key))
			{
				return true;
			}
		}
		return false;
	}

	private readonly Stack<bool> m_dictionaryObjectFormat = new();
}
