using AssetRipper.Import.Structure;
using AssetRipper.Mining.PredefinedAssets;
using AssetRipper.SourceGenerated;
using AssetRipper.Tpk;
using AssetRipper.Tpk.EngineAssets;
using System.Reflection;

namespace AssetRipper.Tests;

internal class EngineResourceDataSelectionTests
{
	[Test]
	public async Task ExactEmbeddedVersionKeysSelectTheirMatchingEngineResourceData()
	{
		TpkFile tpk = TpkFile.FromStream(EngineAssetsTpk.GetStream());
		TpkEngineAssetsBlob blob = (TpkEngineAssetsBlob)tpk.GetDataBlob();
		Type injectorType = typeof(GameStructure).Assembly.GetType(
			"AssetRipper.Import.Structure.GameInitializer+EngineResourceInjector",
			throwOnError: true)!;
		MethodInfo getData = injectorType.GetMethod("GetData", BindingFlags.NonPublic | BindingFlags.Static)!;

		for (int i = 0; i < blob.Data.Count; i++)
		{
			EngineResourceData expected = EngineResourceData.FromJson(blob.Data[i].Value);
			EngineResourceData actual = (EngineResourceData)getData.Invoke(null, [blob.Data[i].Key])!;

			await Assert.That(actual.ToJson()).IsEqualTo(expected.ToJson());
		}
	}
}
