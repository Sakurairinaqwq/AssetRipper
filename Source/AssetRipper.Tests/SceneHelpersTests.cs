using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Metadata;
using AssetRipper.Processing.Scenes;
using AssetRipper.Processing;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_141;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

public class SceneHelpersTests
{
	[Test]
	[Arguments("level2147483648", 5, 3, false, -1)]
	[Arguments("level2147483647", 5, 2, false, -1)]
	[Arguments("level2147483647", 5, 3, true, int.MaxValue)]
	public async Task TryGetFileNameToSceneIndexHandlesLargeNumbers(string name, ushort major, ushort minor, bool expectedResult, int expectedIndex)
	{
		bool result = SceneHelpers.TryGetFileNameToSceneIndex(name, new UnityVersion(major, minor), out int index);

		await Assert.That(result).IsEqualTo(expectedResult);
		await Assert.That(index).IsEqualTo(expectedIndex);
	}

	[Test]
	public async Task MissingBuildSettingsHasNoDuplicateScene()
	{
		await Assert.That(SceneHelpers.IsSceneDuplicate(0, null)).IsFalse();
	}

	[Test]
	public async Task EmptyBuildSettingsHasNoDuplicateScene()
	{
		IBuildSettings buildSettings = CreateBuildSettings();

		await Assert.That(SceneHelpers.IsSceneDuplicate(0, buildSettings)).IsFalse();
	}

	[Test]
	[Arguments(-1)]
	[Arguments(2)]
	[Arguments(int.MaxValue)]
	public async Task InvalidSceneIndexHasNoDuplicateScene(int index)
	{
		IBuildSettings buildSettings = CreateBuildSettings("Assets/First.unity", "Assets/First.unity");

		await Assert.That(SceneHelpers.IsSceneDuplicate(index, buildSettings)).IsFalse();
	}

	[Test]
	[Arguments(0, true)]
	[Arguments(1, false)]
	[Arguments(2, true)]
	public async Task DuplicateScenePathsAreDetected(int index, bool expected)
	{
		IBuildSettings buildSettings = CreateBuildSettings("Assets/First.unity", "Assets/Second.unity", "Assets/First.unity");

		await Assert.That(SceneHelpers.IsSceneDuplicate(index, buildSettings)).IsEqualTo(expected);
	}

	[Test]
	public async Task PackageBuildSettingsPathIsPreservedWhenRecoveringScenePath()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "level0";
		IBuildSettings buildSettings = CreateBuildSettings("Packages/com.example.game/Scenes/Main.unity");

		bool result = SceneHelpers.TryGetScenePath(collection, buildSettings, out string? path);

		await Assert.That(result).IsTrue();
		await Assert.That(path).IsEqualTo("Packages/com.example.game/Scenes/Main");
	}

	[Test]
	public async Task AbsolutePackageBuildSettingsPathIsReducedToProjectRelativePath()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "level0";
		IBuildSettings buildSettings = CreateBuildSettings("C:/Workspace/Game/Packages/com.example.game/Scenes/Main.unity");

		bool result = SceneHelpers.TryGetScenePath(collection, buildSettings, out string? path);

		await Assert.That(result).IsTrue();
		await Assert.That(path).IsEqualTo("Packages/com.example.game/Scenes/Main");
	}

	[Test]
	public async Task AbsoluteWindowsAssetsBuildSettingsPathIsReducedToProjectRelativePath()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "level0";
		IBuildSettings buildSettings = CreateBuildSettings("C:\\Workspace\\Game\\Assets\\Scenes\\Main.unity");

		bool result = SceneHelpers.TryGetScenePath(collection, buildSettings, out string? path);

		await Assert.That(result).IsTrue();
		await Assert.That(path).IsEqualTo("Assets/Scenes/Main");
	}

	[Test]
	public async Task LowercaseAbsoluteWindowsAssetsBuildSettingsPathIsCanonicalized()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "level0";
		IBuildSettings buildSettings = CreateBuildSettings("C:\\Workspace\\Game\\assets\\Scenes\\Main.unity");

		bool result = SceneHelpers.TryGetScenePath(collection, buildSettings, out string? path);

		await Assert.That(result).IsTrue();
		await Assert.That(path).IsEqualTo("Assets/Scenes/Main");
	}

	[Test]
	public async Task LowercaseAbsoluteWindowsPackageBuildSettingsPathIsCanonicalized()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "level0";
		IBuildSettings buildSettings = CreateBuildSettings("C:\\Workspace\\Game\\packages\\com.example.game\\Scenes\\Main.unity");

		bool result = SceneHelpers.TryGetScenePath(collection, buildSettings, out string? path);

		await Assert.That(result).IsTrue();
		await Assert.That(path).IsEqualTo("Packages/com.example.game/Scenes/Main");
	}

	[Test]
	public async Task LowercaseAbsoluteWindowsLibraryPackagePathIsCanonicalized()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Name = "level0";
		IBuildSettings buildSettings = CreateBuildSettings("C:\\Workspace\\Game\\library\\packagecache\\com.example.game\\Scenes\\Main.unity");

		bool result = SceneHelpers.TryGetScenePath(collection, buildSettings, out string? path);

		await Assert.That(result).IsTrue();
		await Assert.That(path).IsEqualTo("Library/PackageCache/com.example.game/Scenes/Main");
	}

	[Test]
	[Arguments("C:/Workspace/MyAssets/Scenes/Main.unity")]
	[Arguments("/outside/Scenes/Main.unity")]
	[Arguments("Assets/../Outside.unity")]
	[Arguments("Assets/Scenes/.unity")]
	[Arguments("Assets/Main\0.unity")]
	[Arguments("Packages/NoPackage.unity")]
	[Arguments("")]
	public async Task InvalidBuildSettingsPathDoesNotOverrideFallbackSceneName(string path)
	{
		await Assert.That(SceneHelpers.TryGetScenePath(path, out _)).IsFalse();
	}

	[Test]
	public async Task WindowsAbsoluteAssetBundlePathIsReducedToProjectRelativePath()
	{
		string path = OriginalPathHelper.EnsurePathNotRooted("C:\\Workspace\\Game\\Assets\\Scenes\\Main.unity");

		await Assert.That(path).IsEqualTo("Assets/Scenes/Main.unity");
	}

	[Test]
	public async Task WindowsAbsolutePackagePathIsReducedToProjectRelativePath()
	{
		string path = OriginalPathHelper.EnsurePathNotRooted("C:\\Workspace\\Game\\Packages\\com.example.game\\Scenes\\Main.unity");

		await Assert.That(path).IsEqualTo("Packages/com.example.game/Scenes/Main.unity");
	}

	private static IBuildSettings CreateBuildSettings(params string[] scenePaths)
	{
		IBuildSettings buildSettings = AssetCreator.CreateCollection(UnityVersion.V_2022).CreateBuildSettings();
		foreach (string scenePath in scenePaths)
		{
			buildSettings.Scenes.Add(scenePath);
		}
		return buildSettings;
	}
}
