using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Metadata;

namespace AssetRipper.Assets.Tests;

internal sealed class DependencyIndexTests
{
	[Test]
	public async Task AddDependencyPreservesFirstIndexWhenDependencySlotsRepeat()
	{
		GameBundle bundle = new();
		TestCollection source = new(bundle);
		TestCollection first = new(bundle);
		TestCollection second = new(bundle);
		TestCollection third = new(bundle);
		TestCollection repeated = new(bundle);

		source.AddDependency(first);
		source.AddDependency(second);
		source.AddDependency(third);
		source.AddDependency(repeated);
		source.ReplaceDependency(2, repeated);

		await Assert.That(source.AddDependency(repeated)).IsEqualTo(2);
		await Assert.That(source.Dependencies[2]).IsSameReferenceAs(repeated);
		await Assert.That(source.Dependencies[4]).IsSameReferenceAs(repeated);
	}

	[Test]
	public async Task AddDependencyIndexIsInvalidatedWhenDependencySlotChanges()
	{
		GameBundle bundle = new();
		TestCollection source = new(bundle);
		TestCollection first = new(bundle);
		TestCollection second = new(bundle);
		TestCollection third = new(bundle);
		TestCollection replacement = new(bundle);

		source.AddDependency(first);
		source.AddDependency(second);
		source.AddDependency(third);
		source.AddDependency(replacement);
		source.ReplaceDependency(1, replacement);

		await Assert.That(source.AddDependency(replacement)).IsEqualTo(1);
	}

	[Test]
	public async Task CreatePPtrUsesTheFirstIndexedSlotAfterDependenciesRepeat()
	{
		GameBundle bundle = new();
		TestCollection source = new(bundle);
		TestCollection first = new(bundle);
		TestCollection second = new(bundle);
		TestCollection third = new(bundle);
		TestCollection target = new(bundle);

		source.AddDependency(first);
		source.AddDependency(second);
		source.AddDependency(third);
		source.AddDependency(target);
		source.ReplaceDependency(2, target);
		TestAsset asset = target.CreateTestAsset();

		PPtr<TestAsset> pointer = source.CreatePPtr(asset);

		await Assert.That(pointer.FileID).IsEqualTo(2);
		await Assert.That(pointer.PathID).IsEqualTo(asset.PathID);
	}

	[Test]
	public async Task ExposedDependencyListCannotBypassIndexInvalidation()
	{
		GameBundle bundle = new();
		TestCollection source = new(bundle);
		TestCollection first = new(bundle);
		TestCollection second = new(bundle);
		TestCollection third = new(bundle);
		TestCollection target = new(bundle);

		source.AddDependency(first);
		source.AddDependency(second);
		source.AddDependency(third);
		source.AddDependency(target);
		TestAsset asset = target.CreateTestAsset();
		await Assert.That(source.CreatePPtr(asset).FileID).IsEqualTo(4);

		IList<AssetCollection?> exposedDependencies = (IList<AssetCollection?>)source.Dependencies;
		await Assert.ThrowsAsync<NotSupportedException>(() => Task.Run(() => exposedDependencies[4] = first));

		await Assert.That(source.CreatePPtr(asset).FileID).IsEqualTo(4);
		await Assert.That(source.Dependencies[4]).IsSameReferenceAs(target);
	}

	private sealed class TestCollection(Bundle bundle) : AssetCollection(bundle)
	{
		public void ReplaceDependency(int index, AssetCollection? collection) => SetDependency(index, collection);

		public TestAsset CreateTestAsset()
		{
			TestAsset asset = new(new AssetInfo(this, 1, -1));
			AddAsset(asset);
			return asset;
		}
	}

	private sealed class TestAsset(AssetInfo assetInfo) : NullObject(assetInfo);
}
