using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure.Assembly;
using AssetRipper.Import.Logging;
using AssetRipper.SourceGenerated.Classes.ClassID_1035;
using AssetRipper.SourceGenerated.Classes.ClassID_115;
using AssetRipper.SourceGenerated.Extensions;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace AssetRipper.Export.UnityProjects.Scripts;

public abstract class ScriptExportCollectionBase : ExportCollection
{
	public sealed override ScriptExporter AssetExporter { get; }

	public IMonoScript FirstScript { get; }

	public sealed override AssetCollection File => FirstScript.Collection;

	public sealed override IEnumerable<IMonoScript> Assets => [FirstScript];

	public ScriptExportCollectionBase(ScriptExporter assetExporter, IMonoScript firstScript)
	{
		AssetExporter = assetExporter;
		FirstScript = firstScript;
	}

	public sealed override bool Contains(IUnityObjectBase asset)
	{
		return ReferenceEquals(asset, FirstScript);
	}

	public sealed override MetaPtr CreateExportPointer(IExportContainer container, IUnityObjectBase asset, bool isLocal)
	{
		ThrowIfLocal(isLocal);
		ThrowIfNotAsset(asset);
		return AssetExporter.CreateExportPointer(FirstScript);

		[StackTraceHidden]
		static void ThrowIfLocal(bool isLocal)
		{
			if (isLocal)
			{
				throw new NotSupportedException();
			}
		}
	}

	public sealed override long GetExportID(IExportContainer container, IUnityObjectBase asset)
	{
		ThrowIfNotAsset(asset);
		return CreateExportPointer(container, asset, false).FileID;
	}

	[StackTraceHidden]
	private void ThrowIfNotAsset(IUnityObjectBase asset)
	{
		if (!ReferenceEquals(FirstScript, asset))
		{
			throw new ArgumentException($"The asset must be the same one referenced in this collection.", nameof(asset));
		}
	}

	protected static string GetScriptsFolderName(string assemblyName)
	{
		return assemblyName
			is "Assembly-CSharp-firstpass"
			or "Assembly - CSharp - firstpass"
			or "Assembly-UnityScript-firstpass"
			or "Assembly - UnityScript - firstpass"
			? "Plugins"
			: "Scripts";
	}

	protected static void GetExportSubPath(string assembly, string @namespace, string @class, out string folderPath, out string fileName)
	{
		string assemblyFolder = FixExportPathSegment(SpecialFileNames.RemoveAssemblyFileExtension(assembly));
		GetExportSubPath(assembly, @namespace, @class, assemblyFolder, out folderPath, out fileName);
	}

	private static void GetExportSubPath(string assembly, string @namespace, string @class, string assemblyFolder, out string folderPath, out string fileName)
	{
		string scriptsFolder = GetScriptsFolderName(assembly);
		string namespaceFolder = string.Join(Path.DirectorySeparatorChar, @namespace
			.Split('.', StringSplitOptions.RemoveEmptyEntries)
			.Select(FixExportPathSegment));
		folderPath = Path.Join(scriptsFolder, assemblyFolder, namespaceFolder);
		fileName = $"{FixExportPathSegment(@class)}.cs";
	}

	internal static void GetExportSubPath(IMonoScript script, string assemblyFolder, out string folderPath, out string fileName)
	{
		GetExportSubPath(script.GetAssemblyNameFixed(), script.Namespace.String, script.GetNonGenericClassName(), assemblyFolder, out folderPath, out fileName);
	}

	internal static void GetExportSubPath(MonoScriptInfo script, string assemblyFolder, out string folderPath, out string fileName)
	{
		GetExportSubPath(script.Assembly, script.Namespace, GetNonGenericClassName(script.Class), assemblyFolder, out folderPath, out fileName);
	}

	internal static Dictionary<MonoScriptInfo, ScriptExportPath> CreateUniqueScriptPaths(
		IEnumerable<MonoScriptInfo> scripts,
		IReadOnlyDictionary<string, string> assemblyFolderNames)
	{
		Dictionary<MonoScriptInfo, ScriptExportPath> result = new();
		HashSet<string> usedPaths = new(StringComparer.OrdinalIgnoreCase);
		foreach (MonoScriptInfo script in scripts.Distinct().OrderBy(script => script.Assembly, StringComparer.Ordinal)
			.ThenBy(script => script.Namespace, StringComparer.Ordinal)
			.ThenBy(script => script.Class, StringComparer.Ordinal))
		{
			if (!assemblyFolderNames.TryGetValue(script.Assembly, out string? assemblyFolder))
			{
				throw new ArgumentException($"No export folder was assigned to assembly '{script.Assembly}'.", nameof(assemblyFolderNames));
			}

			GetExportSubPath(script, assemblyFolder, out string folderPath, out string fileName);
			string candidatePath = Path.Join(folderPath, fileName);
			if (!usedPaths.Add(candidatePath))
			{
				string extension = Path.GetExtension(fileName);
				string baseName = Path.GetFileNameWithoutExtension(fileName);
				string suffix = $"_{GetScriptIdentityHash(script)}";
				int collisionIndex = 0;
				do
				{
					string collisionSuffix = collisionIndex++ == 0 ? suffix : $"{suffix}_{collisionIndex - 1}";
					string uniqueName = AddPathSegmentSuffix(
						baseName,
						collisionSuffix,
						FileSystem.MaxFileNameLength - Encoding.UTF8.GetByteCount(extension)) + extension;
					candidatePath = Path.Join(folderPath, uniqueName);
					fileName = uniqueName;
				}
				while (!usedPaths.Add(candidatePath));
			}

			result.Add(script, new ScriptExportPath(folderPath, fileName));
		}
		return result;
	}

	private static string GetNonGenericClassName(string className)
	{
		return AssetRipper.SourceGenerated.Extensions.MonoScriptExtensions.IsGeneric(className, out string genericName, out _) ? genericName : className;
	}

	private static string GetScriptIdentityHash(MonoScriptInfo script)
	{
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		Append(script.Assembly);
		Append(script.Namespace);
		Append(script.Class);
		return Convert.ToHexString(hash.GetHashAndReset())[..12].ToLowerInvariant();

		void Append(string value)
		{
			byte[] bytes = Encoding.UTF8.GetBytes(value);
			Span<byte> length = stackalloc byte[sizeof(int)];
			System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
			hash.AppendData(length);
			hash.AppendData(bytes);
		}
	}

	internal static Dictionary<string, string> CreateUniqueAssemblyFolderNames(IEnumerable<string> assemblyNames)
	{
		Dictionary<string, string> result = new(StringComparer.Ordinal);
		HashSet<string> usedNames = new(StringComparer.OrdinalIgnoreCase);
		foreach (string assemblyName in assemblyNames.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
		{
			GetOrCreateAssemblyFolderName(assemblyName, result, usedNames);
		}
		return result;
	}

	internal static string GetOrCreateAssemblyFolderName(string assemblyName, Dictionary<string, string> assemblyFolderNames, HashSet<string> usedNames)
	{
		if (assemblyFolderNames.TryGetValue(assemblyName, out string? existingName))
		{
			return existingName;
		}

		string baseName = FixExportPathSegment(SpecialFileNames.RemoveAssemblyFileExtension(assemblyName));
		string candidate = baseName;
		if (!usedNames.Add(candidate))
		{
			string suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(assemblyName)))[..12].ToLowerInvariant();
			candidate = AddPathSegmentSuffix(baseName, $"_{suffix}");
			int collisionIndex = 0;
			while (!usedNames.Add(candidate))
			{
				candidate = AddPathSegmentSuffix(baseName, $"_{suffix}_{collisionIndex++}");
			}
		}

		assemblyFolderNames.Add(assemblyName, candidate);
		return candidate;
	}

	internal static string GetUniqueAssemblyFileName(FileSystem fileSystem, string directory, string assemblyName)
	{
		string requestedName = GetAssemblyBaseFileName(assemblyName);
		string candidateName = fileSystem.GetUniqueName(directory, requestedName, FileSystem.MaxFileNameLength - ".meta".Length);
		if (!fileSystem.Directory.Exists(fileSystem.Path.Join(directory, candidateName)))
		{
			return candidateName;
		}

		string nameWithoutExtension = fileSystem.Path.GetFileNameWithoutExtension(requestedName);
		string extension = fileSystem.Path.GetExtension(requestedName);
		for (int counter = 0; counter < int.MaxValue; counter++)
		{
			string proposedName = $"{nameWithoutExtension}_{counter}{extension}";
			candidateName = fileSystem.GetUniqueName(directory, proposedName, FileSystem.MaxFileNameLength - ".meta".Length);
			if (!fileSystem.Directory.Exists(fileSystem.Path.Join(directory, candidateName)))
			{
				return candidateName;
			}
		}
		throw new IOException($"Can't generate a unique assembly file name for '{assemblyName}'.");
	}

	internal static string GetAssemblyFileName(FileSystem fileSystem, string projectDirectory, string directory, string assemblyFolderName, string assemblyName)
	{
		if (fileSystem.Directory.HasReparsePointInPath(projectDirectory, directory))
		{
			throw new IOException($"Assembly output directory '{directory}' contains a reparse point.");
		}
		string expectedGuid = $"{Meta.GuidName}: {ScriptHashing.CalculateAssemblyGuid(assemblyName)}";
		string requestedName = GetAssemblyBaseFileName(assemblyFolderName);
		string baseName = fileSystem.Path.GetFileNameWithoutExtension(requestedName);
		string extension = fileSystem.Path.GetExtension(requestedName);
		int maximumBaseNameBytes = FileSystem.MaxFileNameLength - ".meta".Length - Encoding.UTF8.GetByteCount(extension);
		for (int suffix = -1; suffix < int.MaxValue; suffix++)
		{
			string fileName = suffix < 0
				? requestedName
				: AddPathSegmentSuffix(baseName, $"_{suffix}", maximumBaseNameBytes) + extension;
			string filePath = fileSystem.Path.Join(directory, fileName);
			string metaPath = $"{filePath}.meta";
			if (IsSafeOutputPath(fileSystem, projectDirectory, filePath))
			{
				if (!fileSystem.Directory.Exists(filePath) && fileSystem.File.Exists(metaPath))
				{
					if (fileSystem.File.ReadAllText(metaPath).Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
						.Any(line => line.Trim().Equals(expectedGuid, StringComparison.OrdinalIgnoreCase)))
					{
						return fileName;
					}
				}
				else if (!fileSystem.File.Exists(filePath) && !fileSystem.Directory.Exists(filePath) && !fileSystem.Directory.Exists(metaPath))
				{
					return fileName;
				}
			}
		}
		throw new IOException($"Can't generate a safe assembly file name for '{assemblyName}'.");
	}

	private static string GetAssemblyBaseFileName(string assemblyName)
	{
		string safeAssemblyName = FixExportPathSegment(SpecialFileNames.RemoveAssemblyFileExtension(assemblyName));
		return NormalizeAssemblyFileName(SpecialFileNames.AddAssemblyFileExtension(safeAssemblyName));

		static string NormalizeAssemblyFileName(string fileName)
		{
			string extension = Path.GetExtension(fileName);
			int maximumFileNameBytes = FileSystem.MaxFileNameLength - ".meta".Length;
			int maximumNameBytes = maximumFileNameBytes - Encoding.UTF8.GetByteCount(extension);
			if (Encoding.UTF8.GetByteCount(fileName) <= maximumFileNameBytes)
			{
				return fileName;
			}

			StringBuilder result = new();
			int byteCount = 0;
			foreach (Rune rune in fileName.EnumerateRunes())
			{
				if (byteCount + rune.Utf8SequenceLength > maximumNameBytes)
				{
					break;
				}
				result.Append(rune.ToString());
				byteCount += rune.Utf8SequenceLength;
			}
			return result.Append(extension).ToString();
		}
	}

	internal static bool IsSafeOutputPath(FileSystem fileSystem, string projectDirectory, string path) =>
		!fileSystem.Directory.HasReparsePointInPath(projectDirectory, path)
		&& !fileSystem.Directory.HasReparsePointInPath(projectDirectory, $"{path}.meta");

	internal static string FixExportPathSegment(string value)
	{
		string fixedValue = FileSystem.FixInvalidFileNameCharacters(value.Replace('/', '_').Replace('\\', '_')).Trim().TrimEnd('.');
		if (string.IsNullOrEmpty(fixedValue) || fixedValue is "." or "..")
		{
			return "_";
		}

		if (Encoding.UTF8.GetByteCount(fixedValue) <= FileSystem.MaxFileNameLength)
		{
			return fixedValue;
		}

		string suffix = $"_{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..12].ToLowerInvariant()}";
		return AddPathSegmentSuffix(fixedValue, suffix);
	}

	internal static bool ExportScriptIfMissing(IExportContainer container, IMonoScript script, string filePath, string content, FileSystem fileSystem, string projectDirectory)
	{
		// This helper is also used for recovered scripts, so protect both code and meta
		// before testing for existing files or creating their directories.
		string? directory = fileSystem.Path.GetDirectoryName(filePath);
		if (string.IsNullOrEmpty(directory) || !IsSafeOutputPath(fileSystem, projectDirectory, filePath))
		{
			Logger.Warning(LogCategory.Export, $"Script output '{filePath}' has a reparse point in its path. Skipping");
			return false;
		}
		bool createdContent = !fileSystem.File.Exists(filePath);
		if (createdContent)
		{
			if (!string.IsNullOrEmpty(directory))
			{
				fileSystem.Directory.Create(directory);
			}
			fileSystem.File.WriteAllText(filePath, content);
		}

		if (!fileSystem.File.Exists($"{filePath}.meta"))
		{
			OnScriptExported(container, script, filePath, fileSystem);
		}
		return createdContent;
	}

	internal readonly record struct ScriptExportPath(string FolderPath, string FileName);

	private static string AddPathSegmentSuffix(string value, string suffix)
	{
		return AddPathSegmentSuffix(value, suffix, FileSystem.MaxFileNameLength);
	}

	private static string AddPathSegmentSuffix(string value, string suffix, int maximumByteCount)
	{
		int maximumPrefixBytes = maximumByteCount - Encoding.UTF8.GetByteCount(suffix);
		if (maximumPrefixBytes <= 0)
		{
			int suffixStart = Math.Max(0, suffix.Length - maximumByteCount);
			return suffix[suffixStart..];
		}

		StringBuilder prefix = new();
		int prefixBytes = 0;
		foreach (Rune rune in value.EnumerateRunes())
		{
			int runeBytes = rune.Utf8SequenceLength;
			if (prefixBytes + runeBytes > maximumPrefixBytes)
			{
				break;
			}
			prefix.Append(rune.ToString());
			prefixBytes += runeBytes;
		}
		return prefix.Append(suffix).ToString();
	}

	protected static void GetExportSubPath(IMonoScript script, out string folderPath, out string fileName)
	{
		GetExportSubPath(script.GetAssemblyNameFixed(), script.Namespace.String, script.GetNonGenericClassName(), out folderPath, out fileName);
	}

	private protected static void GetExportSubPath(MonoScriptInfo script, out string folderPath, out string fileName)
	{
		GetExportSubPath(script.Assembly, script.Namespace, script.Class, out folderPath, out fileName);
	}

	protected static void OnScriptExported(IExportContainer container, IMonoScript script, string path, FileSystem fileSystem)
	{
		IMonoImporter importer = MonoImporter.Create(script.Collection, container.ExportVersion);
		importer.ExecutionOrder = (short)script.ExecutionOrder;
		Meta meta = new Meta(ScriptHashing.CalculateScriptGuid(script), importer);
		ExportMeta(container, meta, path, fileSystem);
	}
}
