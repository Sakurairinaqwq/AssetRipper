using System.Text.RegularExpressions;

namespace AssetRipper.Yaml;

public abstract partial class YamlScalarNode
{
	private sealed partial class StringNode : YamlScalarNode
	{
		public StringNode(string value)
		{
			Value = value;
			Style = GetStringStyle(value);
		}

		public StringNode(string value, ScalarStyle style)
		{
			Value = value;
			Style = style;
		}

		private protected override void EmitCore(Emitter emitter)
		{
			WriteString(emitter);
		}

		public override string Value { get; }
		public override ScalarStyle Style { get; }

		private void WriteString(Emitter emitter)
		{
			switch (Style)
			{
				case ScalarStyle.Plain:
					if (emitter.IsFormatKeys && emitter.IsKey)
					{
						emitter.WriteFormat(Value);
					}
					else
					{
						emitter.Write(Value);
					}
					break;
				case ScalarStyle.SingleQuoted:
					{
						emitter.WriteDelayed();
						for (int i = 0; i < Value.Length; i++)
						{
							char c = Value[i];
							emitter.WriteRaw(c);
							switch (c)
							{
								case '\'':
									emitter.WriteRaw(c);
									break;
								case '\n':
									emitter.WriteRaw("\n	");
									break;
							}
						}

						break;
					}

				case ScalarStyle.DoubleQuoted:
					{
						emitter.WriteDelayed();
						for (int i = 0; i < Value.Length; i++)
						{
							char c = Value[i];
							switch (c)
							{
								case '\\':
									emitter.WriteRaw('\\').WriteRaw('\\');
									break;
								case '\n':
									emitter.WriteRaw('\\').WriteRaw('n');
									break;
								case '\r':
									emitter.WriteRaw('\\').WriteRaw('r');
									break;
								case '\t':
									emitter.WriteRaw('\\').WriteRaw('t');
									break;
								case '"':
									emitter.WriteRaw('\\').WriteRaw('"');
									break;

								default:
									if (RequiresEscaping(c))
									{
										emitter.WriteRawUnicode(c);
									}
									else
									{
										emitter.WriteRaw(c);
									}
									break;
							}
						}

						break;
					}

				default:
					throw new NotSupportedException(Style.ToString());
			}
		}

		private static ScalarStyle GetStringStyle(string value)
		{
			if (value.Length == 0)
			{
				return ScalarStyle.SingleQuoted;
			}
			else if (ContainsCharacterRequiringEscaping(value))
			{
				return ScalarStyle.DoubleQuoted;
			}
			else if (IsImplicitYamlScalar(value))
			{
				return ScalarStyle.SingleQuoted;
			}
			else if (IllegalStringsRegex().IsMatch(value))
			{
				return value.Contains("\n ") ? ScalarStyle.DoubleQuoted : ScalarStyle.SingleQuoted;
			}

			return ScalarStyle.Plain;
		}

		private static bool ContainsCharacterRequiringEscaping(ReadOnlySpan<char> span)
		{
			foreach (char c in span)
			{
				if (RequiresEscaping(c))
				{
					return true;
				}
			}
			return false;
		}

		private static bool RequiresEscaping(char value) => char.IsControl(value) || value is '\u2028' or '\u2029';

		private static bool IsImplicitYamlScalar(string value)
		{
			if (value is "~" or "---" or "..."
				or "null" or "Null" or "NULL"
				or "true" or "True" or "TRUE"
				or "false" or "False" or "FALSE"
				or "y" or "Y" or "n" or "N"
				or "yes" or "Yes" or "YES"
				or "no" or "No" or "NO"
				or "on" or "On" or "ON"
				or "off" or "Off" or "OFF")
			{
				return true;
			}
			if (value[0] is not (>= '0' and <= '9' or '-' or '+' or '.'))
			{
				return false;
			}
			return ImplicitNumberRegex().IsMatch(value)
				|| ImplicitDateRegex().IsMatch(value);
		}

		[GeneratedRegex("""(^\s)|(^-\s)|(^-$)|(^[\:\[\]'"*&!@#%{}?<>|,\`])|([\[\]{},])|([:@]\s)|(\s#)|([\n\r])|([:\s]$)""", RegexOptions.Compiled)]
		private static partial Regex IllegalStringsRegex();

		[GeneratedRegex("""^[-+]?(?:(?:[0-9][0-9_]*)(?:\.[0-9_]*)?(?:[eE][-+]?[0-9_]+)?|\.[0-9_]+(?:[eE][-+]?[0-9_]+)?|0x[0-9a-fA-F_]+|0b[01_]+|0[0-7_]+|[0-9][0-9_]*(?::[0-5]?[0-9])+(?:\.[0-9_]*)?|\.(?:inf|Inf|INF)|\.(?:nan|NaN|NAN))$""", RegexOptions.Compiled)]
		private static partial Regex ImplicitNumberRegex();

		[GeneratedRegex("""^[0-9]{4}-[0-9]{1,2}-[0-9]{1,2}(?:[Tt]|[ \t]+)[0-9]{1,2}:[0-9]{2}:[0-9]{2}(?:\.[0-9]+)?(?:[ \t]*(?:Z|z|[-+][0-9]{1,2}(?::?[0-9]{2})?))?$|^[0-9]{4}-[0-9]{1,2}-[0-9]{1,2}$""", RegexOptions.Compiled)]
		private static partial Regex ImplicitDateRegex();
	}
}
