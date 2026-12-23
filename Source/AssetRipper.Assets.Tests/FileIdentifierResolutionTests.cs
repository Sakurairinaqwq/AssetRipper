using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.Primitives;

namespace AssetRipper.Assets.Tests;

public sealed class FileIdentifierResolutionTests
{
	[Test]
	public async Task MetaIdentifierResolvesByGuidInsteadOfPathName()
	{
		GameBundle bundle = new();
		UnityGuid guid = UnityGuid.Parse("0123456789abcdef0123456789abcdef");
		ProcessedAssetCollection guidCollection = AddCollection(bundle, guid.ToString());
		ProcessedAssetCollection pathCollection = AddCollection(bundle, "path-name");
		FileIdentifier identifier = new()
		{
			Type = AssetType.Meta,
			Guid = guid,
			PathName = "path-name",
		};

		await Assert.That(bundle.ResolveCollection(identifier)).IsEqualTo(guidCollection);
		await Assert.That(bundle.ResolveCollection(identifier)).IsNotEqualTo(pathCollection);
	}

	[Test]
	public async Task SerializedIdentifierResolvesByFilePathEvenWhenGuidMatchesAnotherCollection()
	{
		GameBundle bundle = new();
		UnityGuid guid = UnityGuid.Parse("fedcba9876543210fedcba9876543210");
		ProcessedAssetCollection guidCollection = AddCollection(bundle, guid.ToString());
		ProcessedAssetCollection pathCollection = AddCollection(bundle, "path-name");
		FileIdentifier identifier = new()
		{
			Type = AssetType.Serialized,
			Guid = guid,
			PathName = "path-name",
		};

		await Assert.That(bundle.ResolveCollection(identifier)).IsEqualTo(pathCollection);
		await Assert.That(bundle.ResolveCollection(identifier)).IsNotEqualTo(guidCollection);
	}

	private static ProcessedAssetCollection AddCollection(GameBundle bundle, string name)
	{
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection(name, UnityVersion.MinVersion);
		return collection;
	}
}
