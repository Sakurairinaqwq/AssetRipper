using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.EngineAssets;
using AssetRipper.Mining.PredefinedAssets;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.Tpk.EngineAssets;

namespace AssetRipper.Tests;

internal sealed class EngineAssetsExporterTests
{
	[Test]
	[Arguments(2018, 0, 100L)]
	[Arguments(2019, 0, 100L)]
	[Arguments(2019, 4, 100L)]
	[Arguments(2020, 0, 200L)]
	[Arguments(2020, 3, 200L)]
	[Arguments(2021, 0, 300L)]
	[Arguments(2022, 0, 300L)]
	public async Task VersionSelectionUsesMatchingEntryOrClosestEarlierEntry(int major, int minor, long expectedFileId)
	{
		TpkEngineAssetsBlob blob = new();
		for (int i = 0; i < 3; i++)
		{
			EngineResourceData data = new();
			data.DefaultResources.Add((i + 1) * 100L, new Texture2D("VersionedEngineTexture", 1, 1));
			blob.Data.Add(new(new UnityVersion((ushort)(2019 + i), 0), data.ToJson()));
		}
		EngineAssetsExporter exporter = EngineAssetsExporter.CreateFromTpkBlob(new UnityVersion((ushort)major, (ushort)minor), blob);
		var collection = AssetCreator.CreateCollection(new UnityVersion(2022, 0));
		var texture = collection.CreateTexture2D();
		texture.Name = "VersionedEngineTexture";
		texture.Width_C28 = 1;
		texture.Height_C28 = 1;

		bool result = exporter.TryCreateCollection(texture, out IExportCollection? exportCollection);

		await Assert.That(result).IsTrue();
		SingleRedirectExportCollection redirect = (SingleRedirectExportCollection)exportCollection!;
		await Assert.That(redirect.Pointer.FileID).IsEqualTo(expectedFileId);
	}
}
