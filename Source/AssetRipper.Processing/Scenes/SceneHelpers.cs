using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_1001;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Classes.ClassID_141;
using AssetRipper.SourceGenerated.Classes.ClassID_2;
using AssetRipper.SourceGenerated.Classes.ClassID_3;
using AssetRipper.SourceGenerated.Extensions;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AssetRipper.Processing.Scenes;

public static partial class SceneHelpers
{
	private const string AssetsName = "Assets/";
	private const string PackagesName = "Packages/";
	private const string LibraryPackageCacheName = "Library/PackageCache/";
	private const string LevelName = "level";
	private const string MainSceneName = "maindata";

	public static bool TryGetFileNameToSceneIndex(string name, UnityVersion version, out int index)
	{
		bool hasMainData = HasMainData(version);
		if (hasMainData && name == MainSceneName)
		{
			index = 0;
			return true;
		}

		if (SceneNameFormat.IsMatch(name)
			&& int.TryParse(name.AsSpan(LevelName.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int levelIndex)
			&& (!hasMainData || levelIndex < int.MaxValue))
		{
			index = hasMainData ? levelIndex + 1 : levelIndex;
			return true;
		}

		index = -1;
		return false;
	}

	/// <summary>
	/// Less than 5.3.0
	/// </summary>
	public static bool HasMainData(UnityVersion version) => version.LessThan(5, 3);

	/// <summary>
	/// GameObjects, Classes inheriting from LevelGameManager, MonoBehaviours with GameObjects, Components, and PrefabInstances
	/// </summary>
	public static bool IsSceneCompatible(IUnityObjectBase asset)
	{
		return asset switch
		{
			IGameObject => true,
			ILevelGameManager => true,
			IMonoBehaviour monoBeh => monoBeh.IsComponentOnGameObject(),
			IComponent => true,
			IPrefabInstance => true,
			_ => false,
		};
	}

	public static string SceneIndexToFileName(int index, UnityVersion version)
	{
		if (HasMainData(version))
		{
			if (index == 0)
			{
				return MainSceneName;
			}
			return $"{LevelName}{index - 1}";
		}
		return $"{LevelName}{index}";
	}

	public static bool TryGetScenePath(AssetCollection collection, [NotNullWhen(true)] IBuildSettings? buildSettings, [NotNullWhen(true)] out string? result)
	{
		if (buildSettings is not null && TryGetFileNameToSceneIndex(collection.Name, collection.OriginalVersion, out int index)
			&& index < buildSettings.Scenes.Count)
		{
			return TryGetScenePath(buildSettings.Scenes[index].String, out result);
		}
		result = null;
		return false;
	}

	/// <summary>Returns the project-relative path without the .unity extension, independent of the host OS.</summary>
	public static bool TryGetScenePath(string buildSettingsPath, [NotNullWhen(true)] out string? result)
	{
		result = null;
		string path = buildSettingsPath.Replace('\\', '/');
		ReadOnlySpan<char> remaining = path;
		if (remaining.EndsWith(".unity", StringComparison.OrdinalIgnoreCase))
		{
			remaining = remaining[..^".unity".Length];
		}
		if (remaining.IsEmpty || remaining[^1] == '/' || remaining.Contains('\0'))
		{
			return false;
		}

		// Absolute paths can originate on another platform. Only match full directory
		// names, and keep package roots even if the package contains an Assets folder.
		bool rooted = OriginalPathHelper.IsRootedPath(path);
		while (!remaining.IsEmpty)
		{
			string? root = remaining.StartsWith(AssetsName, StringComparison.OrdinalIgnoreCase) ? AssetsName
				: remaining.StartsWith(PackagesName, StringComparison.OrdinalIgnoreCase) ? PackagesName
				: remaining.StartsWith(LibraryPackageCacheName, StringComparison.OrdinalIgnoreCase) ? LibraryPackageCacheName
				: null;
			if (root is not null || !rooted)
			{
				ReadOnlySpan<char> suffix = remaining[(root?.Length ?? 0)..];
				if ((root is PackagesName or LibraryPackageCacheName) && !suffix.Contains('/'))
				{
					return false;
				}
				foreach (Range range in suffix.Split('/'))
				{
					if (suffix[range] is "" or "." or ".." || suffix[range].Contains(':'))
					{
						return false;
					}
				}
				result = string.Concat(root ?? "Assets/Scenes/", suffix);
				return true;
			}
			int slash = remaining.IndexOf('/');
			if (slash < 0)
			{
				break;
			}
			remaining = remaining[(slash + 1)..];
		}
		return false;
	}

	public static bool IsSceneDuplicate(int sceneIndex, IBuildSettings? buildSettings)
	{
		if (buildSettings is null || sceneIndex < 0 || sceneIndex >= buildSettings.Scenes.Count)
		{
			return false;
		}

		string sceneName = buildSettings.Scenes[sceneIndex].String;
		for (int i = 0; i < buildSettings.Scenes.Count; i++)
		{
			if (buildSettings.Scenes[i] == sceneName)
			{
				if (i != sceneIndex)
				{
					return true;
				}
			}
		}
		return false;
	}

	[GeneratedRegex("^level(0|([1-9][0-9]*))$")]
	private static partial Regex SceneNameFormat { get; }
}
