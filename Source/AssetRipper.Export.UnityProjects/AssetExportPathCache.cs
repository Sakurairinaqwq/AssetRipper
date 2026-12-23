using System.IO;

namespace AssetRipper.Export.UnityProjects;

/// <summary>
/// Keeps one directory inventory for the synchronous export pass. Existing meta
/// files are parsed once and newly selected names are reserved in memory so a
/// large export does not repeatedly rescan the same suffix candidates.
/// </summary>
internal sealed class AssetExportPathCache : IDisposable
{
	[ThreadStatic]
	private static AssetExportPathCache? current;

	private readonly AssetExportPathCache? previous;
	private readonly Dictionary<string, DirectoryState> directories = new(StringComparer.Ordinal);
	private bool disposed;

	private AssetExportPathCache()
	{
		previous = current;
		current = this;
	}

	internal static AssetExportPathCache? Current => current;
	internal int DirectoryInventoryCount { get; private set; }
	internal int MetaReadCount { get; private set; }
	internal int CandidateProbeCount { get; private set; }

	internal static AssetExportPathCache BeginScope() => new();

	internal string Find(FileSystem fileSystem, string directoryPath, string baseFileName, UnityGuid guid)
	{
		DirectoryState state = GetDirectoryState(fileSystem, directoryPath);
		string guidText = guid.ToString();
		string sequenceKey = GetCandidateSequenceKey(baseFileName);
		if (state.GuidToPath.TryGetValue(guidText, out string? knownPath)
			&& IsPathStillReusable(fileSystem, knownPath, guidText))
		{
			return knownPath;
		}

		int firstSuffix = state.NextSuffixByBaseName.TryGetValue(sequenceKey, out int nextSuffix) ? nextSuffix : -1;
		for (int suffix = firstSuffix; suffix < int.MaxValue; suffix++)
		{
			CandidateProbeCount++;
			string fileName = ExportCollection.GetUniqueFileNameCandidate(baseFileName, FileSystem.MaxFileNameLength - ".meta".Length, suffix);
			string assetPath = fileSystem.Path.Join(directoryPath, fileName);
			string metaPath = $"{assetPath}.meta";
			bool hasDirectory = state.DirectoryNames.Contains(fileName);
			bool hasMatchingGuid = state.MetaGuids.TryGetValue(fileName, out string? existingGuid)
				&& string.Equals(existingGuid, guidText, StringComparison.OrdinalIgnoreCase)
				&& !hasDirectory;
			if (!hasMatchingGuid && !state.InventoryMetaNames.Contains(fileName) && fileSystem.File.Exists(metaPath) && !hasDirectory
				&& !fileSystem.Directory.Exists(assetPath))
			{
				existingGuid = ReadGuid(fileSystem, metaPath);
				hasMatchingGuid = string.Equals(existingGuid, guidText, StringComparison.OrdinalIgnoreCase);
			}

			if (hasMatchingGuid && IsPathStillReusable(fileSystem, assetPath, guidText))
			{
				Reserve(state, assetPath, fileName, sequenceKey, suffix);
				state.GuidToPath[guidText] = assetPath;
				return assetPath;
			}

			if (hasDirectory
				|| state.DirectoryNames.Contains($"{fileName}.meta")
				|| state.OccupiedNames.Contains(fileName)
				|| state.OccupiedNames.Contains($"{fileName}.meta")
				|| state.ReservedNames.Contains(fileName))
			{
				continue;
			}

			// The cache is an optimization only. Recheck a candidate that was free
			// during inventory creation in case another writer appeared meanwhile.
			if (fileSystem.File.Exists(assetPath)
				|| fileSystem.Directory.Exists(assetPath)
				|| fileSystem.File.Exists(metaPath)
				|| fileSystem.Directory.Exists(metaPath))
			{
				state.OccupiedNames.Add(fileName);
				if (fileSystem.File.Exists(metaPath))
				{
					state.OccupiedNames.Add($"{fileName}.meta");
				}
				continue;
			}

			Reserve(state, assetPath, fileName, sequenceKey, suffix);
			state.GuidToPath[guidText] = assetPath;
			return assetPath;
		}

		throw new IOException($"Can't generate a safe export file name for '{baseFileName}'.");
	}

	internal void Register(FileSystem fileSystem, string assetPath, UnityGuid guid)
	{
		string? directoryPath = fileSystem.Path.GetDirectoryName(assetPath);
		if (directoryPath is null)
		{
			return;
		}
		DirectoryState state = GetDirectoryState(fileSystem, directoryPath);
		string fileName = fileSystem.Path.GetFileName(assetPath);
		state.OccupiedNames.Add(fileName);
		state.OccupiedNames.Add($"{fileName}.meta");
		state.ReservedNames.Remove(fileName);
		state.CandidateReservations.Remove(assetPath);
		state.GuidToPath[guid.ToString()] = assetPath;
		state.MetaGuids[fileName] = guid.ToString();
	}

	internal void ReleaseIfUnused(FileSystem fileSystem, string assetPath, UnityGuid guid)
	{
		string? directoryPath = fileSystem.Path.GetDirectoryName(assetPath);
		if (directoryPath is null)
		{
			return;
		}
		string fileName = fileSystem.Path.GetFileName(assetPath);
		if (fileSystem.File.Exists(assetPath)
			|| fileSystem.Directory.Exists(assetPath)
			|| fileSystem.File.Exists($"{assetPath}.meta")
			|| fileSystem.Directory.Exists($"{assetPath}.meta"))
		{
			return;
		}
		DirectoryState state = GetDirectoryState(fileSystem, directoryPath);
		state.ReservedNames.Remove(fileName);
		if (state.CandidateReservations.Remove(assetPath, out CandidateReservation? reservation)
			&& reservation.Suffix is int suffix
			&& (!state.NextSuffixByBaseName.TryGetValue(reservation.SequenceKey, out int currentSuffix) || suffix < currentSuffix))
		{
			state.NextSuffixByBaseName[reservation.SequenceKey] = suffix;
		}
		if (state.GuidToPath.TryGetValue(guid.ToString(), out string? reservedPath)
			&& string.Equals(reservedPath, assetPath, StringComparison.Ordinal))
		{
			state.GuidToPath.Remove(guid.ToString());
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		if (!ReferenceEquals(current, this))
		{
			throw new InvalidOperationException("Export path scopes must be disposed on their creating thread in nesting order.");
		}
		current = previous;
		disposed = true;
	}

	private DirectoryState GetDirectoryState(FileSystem fileSystem, string directoryPath)
	{
		if (directories.TryGetValue(directoryPath, out DirectoryState? state))
		{
			return state;
		}

		state = new DirectoryState();
		DirectoryInventoryCount++;
		foreach (string directory in fileSystem.Directory.GetDirectories(directoryPath, "*", SearchOption.TopDirectoryOnly))
		{
			state.DirectoryNames.Add(fileSystem.Path.GetFileName(directory));
		}
		foreach (string file in fileSystem.Directory.GetFiles(directoryPath, "*", SearchOption.TopDirectoryOnly))
		{
			string fileName = fileSystem.Path.GetFileName(file);
			state.OccupiedNames.Add(fileName);
			if (!fileName.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			string assetName = fileName[..^".meta".Length];
			state.InventoryMetaNames.Add(assetName);
			string? guid = ReadGuid(fileSystem, file);
			if (guid is not null)
			{
				state.MetaGuids[assetName] = guid;
				state.GuidToPath.TryAdd(guid, fileSystem.Path.Join(directoryPath, assetName));
			}
		}
		directories.Add(directoryPath, state);
		return state;
	}

	private static string? TryReadGuid(FileSystem fileSystem, string path)
	{
		try
		{
			foreach (string line in fileSystem.File.ReadAllText(path).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
			{
				string trimmed = line.Trim();
				if (trimmed.StartsWith($"{Meta.GuidName}: ", StringComparison.OrdinalIgnoreCase))
				{
					return trimmed[Meta.GuidName.Length..].TrimStart(':', ' ');
				}
			}
		}
		catch (IOException)
		{
			// A disappearing or unreadable meta is conservatively treated as occupied.
		}
		return null;
	}

	private string? ReadGuid(FileSystem fileSystem, string path)
	{
		MetaReadCount++;
		return TryReadGuid(fileSystem, path);
	}

	private static string GetCandidateSequenceKey(string baseFileName) =>
		ExportCollection.GetUniqueFileNameCandidate(baseFileName, FileSystem.MaxFileNameLength - ".meta".Length, -1);

	private static bool IsPathStillReusable(FileSystem fileSystem, string path, string expectedGuid)
	{
		if (fileSystem.Directory.Exists(path))
		{
			return false;
		}
		string metaPath = $"{path}.meta";
		if (fileSystem.File.Exists(metaPath))
		{
			return string.Equals(TryReadGuid(fileSystem, metaPath), expectedGuid, StringComparison.OrdinalIgnoreCase);
		}
		return !fileSystem.File.Exists(path);
	}

	private static void Reserve(DirectoryState state, string assetPath, string fileName, string sequenceKey, int? suffix)
	{
		state.ReservedNames.Add(fileName);
		state.CandidateReservations[assetPath] = new CandidateReservation(sequenceKey, suffix);
		if (suffix is int value)
		{
			state.NextSuffixByBaseName[sequenceKey] = value == int.MaxValue ? int.MaxValue : value + 1;
		}
	}

	private sealed class DirectoryState
	{
		public HashSet<string> OccupiedNames { get; } = new(StringComparer.Ordinal);
		public HashSet<string> DirectoryNames { get; } = new(StringComparer.Ordinal);
		public HashSet<string> ReservedNames { get; } = new(StringComparer.OrdinalIgnoreCase);
		public HashSet<string> InventoryMetaNames { get; } = new(StringComparer.Ordinal);
		public Dictionary<string, string> MetaGuids { get; } = new(StringComparer.Ordinal);
		public Dictionary<string, string> GuidToPath { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, int> NextSuffixByBaseName { get; } = new(StringComparer.Ordinal);
		public Dictionary<string, CandidateReservation> CandidateReservations { get; } = new(StringComparer.Ordinal);
	}

	private sealed record CandidateReservation(string SequenceKey, int? Suffix);
}
