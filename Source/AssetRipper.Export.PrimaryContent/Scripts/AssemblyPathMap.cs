using AssetRipper.IO.Files;
using System.Security.Cryptography;
using System.Text;

namespace AssetRipper.Export.PrimaryContent.Scripts;

internal static class AssemblyPathMap
{
	private static readonly AsyncLocal<AssemblyPathMappings?> Current = new();

	public static IDisposable Configure(IEnumerable<string> assemblyNames)
	{
		ArgumentNullException.ThrowIfNull(assemblyNames);
		AssemblyPathMappings? previous = Current.Value;
		string[] names = assemblyNames.Where(name => !string.IsNullOrEmpty(name)).Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
		Dictionary<string, string> exactNames = new(StringComparer.Ordinal);
		Dictionary<string, string> caseInsensitiveNames = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> ambiguousNames = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> used = new(StringComparer.OrdinalIgnoreCase);
		foreach (string name in names)
		{
			string candidate = CreateSafeSegment(name);
			if (!used.Add(candidate))
			{
				string suffix = GetHash(name);
				candidate = Limit(string.Concat(candidate, "_", suffix));
				int index = 2;
				while (!used.Add(candidate))
				{
					candidate = Limit(string.Concat(CreateSafeSegment(name), "_", suffix, "_", index++));
				}
			}
			exactNames.Add(name, candidate);
			if (!caseInsensitiveNames.TryAdd(name, candidate))
			{
				ambiguousNames.Add(name);
			}
		}
		foreach (string ambiguousName in ambiguousNames)
		{
			caseInsensitiveNames.Remove(ambiguousName);
		}
		Current.Value = new AssemblyPathMappings(exactNames, caseInsensitiveNames);
		return new RestoreScope(previous);
	}

	private sealed class RestoreScope(AssemblyPathMappings? previous) : IDisposable
	{
		private int _disposed;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) == 0)
			{
				Current.Value = previous;
			}
		}
	}

	public static string GetPathSegment(string assemblyName)
	{
		ArgumentException.ThrowIfNullOrEmpty(assemblyName);
		AssemblyPathMappings? current = Current.Value;
		return current is not null && current.TryGetPathSegment(assemblyName, out string? segment) ? segment : CreateSafeSegment(assemblyName);
	}

	public static bool TryGetPathSegment(string assemblyName, [NotNullWhen(true)] out string? segment)
	{
		ArgumentException.ThrowIfNullOrEmpty(assemblyName);
		AssemblyPathMappings? current = Current.Value;
		if (current is not null && current.TryGetPathSegment(assemblyName, out segment))
		{
			return true;
		}
		segment = null;
		return false;
	}

	private static string CreateSafeSegment(string assemblyName)
	{
		string normalized = assemblyName.Replace('/', '_').Replace('\\', '_');
		// Windows rejects path segments that end in whitespace or a period. Trim
		// those characters before applying the identity hash so the physical name
		// remains valid while still retaining a deterministic distinction from the
		// original assembly identity.
		string safe = FileSystem.FixInvalidFileNameCharacters(normalized).Trim().TrimEnd('.');
		if (string.IsNullOrWhiteSpace(safe) || safe is "." or "..") safe = "Assembly";
		if (!string.Equals(safe, assemblyName, StringComparison.Ordinal)) safe = string.Concat(safe, "_", GetHash(assemblyName));
		return Limit(safe);
	}

	private static string Limit(string value)
	{
		if (Encoding.UTF8.GetByteCount(value) <= FileSystem.MaxFileNameLength) return value;
		string suffix = string.Concat("_", GetHash(value));
		int maxBytes = FileSystem.MaxFileNameLength - Encoding.UTF8.GetByteCount(suffix);
		StringBuilder builder = new();
		int prefixBytes = 0;
		foreach (Rune rune in value.EnumerateRunes())
		{
			if (prefixBytes + rune.Utf8SequenceLength > maxBytes) break;
			builder.Append(rune.ToString());
			prefixBytes += rune.Utf8SequenceLength;
		}
		return builder.Append(suffix).ToString();
	}

	private static string GetHash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..10].ToLowerInvariant();

	private sealed class AssemblyPathMappings(
		IReadOnlyDictionary<string, string> exactNames,
		IReadOnlyDictionary<string, string> caseInsensitiveNames)
	{
		public bool TryGetPathSegment(string assemblyName, [NotNullWhen(true)] out string? segment) =>
			exactNames.TryGetValue(assemblyName, out segment)
			|| caseInsensitiveNames.TryGetValue(assemblyName, out segment);
	}
}
