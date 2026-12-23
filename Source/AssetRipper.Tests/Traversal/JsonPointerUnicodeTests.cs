using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Metadata;
using AssetRipper.Assets.Traversal;
using AssetRipper.Export.PrimaryContent;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using System.Text.Json;

namespace AssetRipper.Tests.Traversal;

internal sealed class JsonPointerUnicodeTests
{
	[Test]
	public async Task ResolvedPointerCollectionNamePreservesEscapedUnpairedSurrogate()
	{
		ProcessedAssetCollection source = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ProcessedAssetCollection target = AssetCreator.CreateCollection(UnityVersion.V_2022);
		target.Name = "left" + (char)0xD800 + "right";
		int dependency = source.AddDependency(target);
		PointerObject asset = new(new AssetInfo(source, 1, 0), dependency);
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project");

		bool exported = new JsonContentExtractor().Export(asset, "/project/pointer.json", fileSystem);
		string json = fileSystem.File.ReadAllText("/project/pointer.json");

		await Assert.That(exported).IsTrue();
		await Assert.That(json.Contains("\"m_Collection\": \"left\\uD800right\"", StringComparison.Ordinal)).IsTrue();
		await Assert.That(json.Contains('\uFFFD')).IsFalse();
		using JsonDocument document = JsonDocument.Parse(json);
		await Assert.That(document.RootElement.GetProperty("pointer").GetProperty("m_Collection").ValueKind).IsEqualTo(JsonValueKind.String);
	}

	private sealed class PointerObject(AssetInfo assetInfo, int dependency) : UnityObjectBase(assetInfo)
	{
		public override void WalkStandard(AssetWalker walker)
		{
			if (walker.EnterAsset(this))
			{
				if (walker.EnterField(this, "pointer"))
				{
					walker.VisitPPtr(new PPtr<IUnityObjectBase>(dependency, long.MaxValue));
					walker.ExitField(this, "pointer");
				}
				walker.ExitAsset(this);
			}
		}
	}
}
