using AssetRipper.Assets;
using AssetRipper.Export.UnityProjects;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using System.Text;

namespace AssetRipper.Tests;

internal sealed class AssetExportPathCacheTests
{
	[Test]
	public async Task ReusesMatchingMetaGuidAndDoesNotReuseDirectoryCandidate()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		UnityGuid guid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		fileSystem.File.WriteAllText("/project/Assets/Panel.asset.meta", $"fileFormatVersion: 2\nguid: {guid}\n");
		fileSystem.Directory.Create("/project/Assets/Panel_0.asset");

		using (AssetExportPathCache cache = AssetExportPathCache.BeginScope())
		{
			await Assert.That(cache.Find(fileSystem, "/project/Assets", "Panel.asset", guid))
				.IsEqualTo("/project/Assets/Panel.asset");
			await Assert.That(cache.DirectoryInventoryCount).IsEqualTo(1);
			await Assert.That(cache.MetaReadCount).IsEqualTo(1);
		}
		await Assert.That(AssetExportPathCache.Current).IsNull();
	}

	[Test]
	public async Task SkipsDifferentMetaDirectoriesAndFiles()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		UnityGuid differentGuid = UnityGuid.Parse("ffeeddccbbaa99887766554433221100");
		UnityGuid requestedGuid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		fileSystem.File.WriteAllText("/project/Assets/Panel.asset.meta", $"guid: {differentGuid}\n");
		fileSystem.Directory.Create("/project/Assets/Panel_0.asset");
		fileSystem.File.WriteAllText("/project/Assets/Panel_1.asset", "occupied");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		await Assert.That(cache.Find(fileSystem, "/project/Assets", "Panel.asset", requestedGuid))
			.IsEqualTo("/project/Assets/Panel_2.asset");
		await Assert.That(cache.DirectoryInventoryCount).IsEqualTo(1);
		await Assert.That(cache.MetaReadCount).IsEqualTo(1);
	}

	[Test]
	public async Task RechecksFreshExternalOccupancyAndReusesReservedPathOnlyWhenSafe()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		UnityGuid firstGuid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		UnityGuid secondGuid = UnityGuid.Parse("ffeeddccbbaa99887766554433221100");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		string firstPath = cache.Find(fileSystem, "/project/Assets", "Panel.asset", firstGuid);
		fileSystem.File.WriteAllText(firstPath, "external writer");
		string secondPath = cache.Find(fileSystem, "/project/Assets", "Panel.asset", secondGuid);
		await Assert.That(secondPath).IsEqualTo("/project/Assets/Panel_0.asset");

		fileSystem.File.WriteAllText($"{secondPath}.meta", $"guid: {secondGuid}\n");
		await Assert.That(cache.Find(fileSystem, "/project/Assets", "Other.asset", secondGuid))
			.IsEqualTo(secondPath);
		await Assert.That(cache.DirectoryInventoryCount).IsEqualTo(1);
		await Assert.That(cache.MetaReadCount).IsEqualTo(0);
	}

	[Test]
	public async Task StartsAtTheNextSuffixAndPreservesDiskHoles()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		fileSystem.File.WriteAllText("/project/Assets/Panel.asset", "occupied");
		fileSystem.File.WriteAllText("/project/Assets/Panel_0.asset", "occupied");
		fileSystem.File.WriteAllText("/project/Assets/Panel_2.asset", "occupied");
		UnityGuid firstGuid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		UnityGuid secondGuid = UnityGuid.Parse("ffeeddccbbaa99887766554433221100");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		await Assert.That(cache.Find(fileSystem, "/project/Assets", "Panel.asset", firstGuid))
			.IsEqualTo("/project/Assets/Panel_1.asset");
		await Assert.That(cache.Find(fileSystem, "/project/Assets", "Panel.asset", secondGuid))
			.IsEqualTo("/project/Assets/Panel_3.asset");
		await Assert.That(cache.CandidateProbeCount).IsEqualTo(5);
	}

	[Test]
	public async Task RepeatedSameNameAllocationsProbeEachSuffixOnce()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		for (int i = 0; i < 64; i++)
		{
			string guidText = i.ToString("x32");
			UnityGuid guid = UnityGuid.Parse(guidText);
			await Assert.That(cache.Find(fileSystem, "/project/Assets", "Panel.asset", guid))
				.IsEqualTo($"/project/Assets/Panel{(i == 0 ? string.Empty : $"_{i - 1}")}.asset");
		}

		await Assert.That(cache.CandidateProbeCount).IsEqualTo(64);
	}

	[Test]
	public async Task DifferentlyCasedNamesFollowTheUnderlyingFileSystemSemantics()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		fileSystem.File.WriteAllText("/project/Assets/Panel.asset", "occupied");
		UnityGuid guid = UnityGuid.Parse("00112233445566778899aabbccddeeff");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		await Assert.That(cache.Find(fileSystem, "/project/Assets", "panel.asset", guid))
			.IsEqualTo("/project/Assets/panel.asset");
		await Assert.That(cache.CandidateProbeCount).IsEqualTo(1);
	}

	[Test]
	public async Task PendingReservationsDoNotCollideByCase()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		UnityGuid firstGuid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		UnityGuid secondGuid = UnityGuid.Parse("ffeeddccbbaa99887766554433221100");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		string firstPath = cache.Find(fileSystem, "/project/Assets", "Foo.asset", firstGuid);
		string secondPath = cache.Find(fileSystem, "/project/Assets", "foo.asset", secondGuid);

		await Assert.That(firstPath).IsEqualTo("/project/Assets/Foo.asset");
		await Assert.That(secondPath).IsEqualTo("/project/Assets/foo_0.asset");
		await Assert.That(cache.CandidateProbeCount).IsEqualTo(3);
	}

	[Test]
	public async Task TruncatedNamesShareTheirSuffixSequence()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Assets");
		string sharedPrefix = new('a', FileSystem.MaxFileNameLength + 20);
		string firstName = sharedPrefix + "First.asset";
		string secondName = sharedPrefix + "Second.asset";
		UnityGuid firstGuid = UnityGuid.Parse("00112233445566778899aabbccddeeff");
		UnityGuid secondGuid = UnityGuid.Parse("ffeeddccbbaa99887766554433221100");

		using AssetExportPathCache cache = AssetExportPathCache.BeginScope();
		string firstPath = cache.Find(fileSystem, "/project/Assets", firstName, firstGuid);
		string secondPath = cache.Find(fileSystem, "/project/Assets", secondName, secondGuid);
		string expectedFirstFileName = ExportCollection.GetUniqueFileNameCandidate(firstName, FileSystem.MaxFileNameLength - ".meta".Length, -1);
		string expectedSecondFileName = ExportCollection.GetUniqueFileNameCandidate(secondName, FileSystem.MaxFileNameLength - ".meta".Length, 0);

		await Assert.That(firstPath).IsEqualTo(fileSystem.Path.Join("/project/Assets", expectedFirstFileName));
		await Assert.That(secondPath).IsEqualTo(fileSystem.Path.Join("/project/Assets", expectedSecondFileName));
		await Assert.That(cache.CandidateProbeCount).IsEqualTo(2);
	}

	[Test]
	public async Task LongCollisionCandidateIncludesSuffixAndExtensionWithinUtf8Limit()
	{
		string baseFileName = new string('界', 20) + ".asset";
		const int maxNameLength = 24;

		string candidate = ExportCollection.GetUniqueFileNameCandidate(baseFileName, maxNameLength, 12345);

		await Assert.That(candidate).IsEqualTo("界界界界_12345.asset");
		await Assert.That(Encoding.UTF8.GetByteCount(candidate)).IsEqualTo(maxNameLength);
	}
}
