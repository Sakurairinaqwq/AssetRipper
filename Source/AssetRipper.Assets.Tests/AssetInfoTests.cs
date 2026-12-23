using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Metadata;

namespace AssetRipper.Assets.Tests;

internal sealed class AssetInfoTests
{
	[Test]
	public async Task EqualityPreservesCollectionEqualityAndIgnoresStrippedFlag()
	{
		GameBundle bundle = new();
		ValueEqualCollection firstCollection = new(bundle, "same");
		ValueEqualCollection secondCollection = new(bundle, "same");
		AssetInfo first = new(firstCollection, 42, 114, false);
		AssetInfo second = new(secondCollection, 42, 114, true);

		await Assert.That(first).IsEqualTo(second);
		await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
	}

	private sealed class ValueEqualCollection(Bundle bundle, string identity) : AssetCollection(bundle)
	{
		private string Identity { get; } = identity;

		public override bool Equals(object? obj) => obj is ValueEqualCollection other && Identity == other.Identity;
		public override int GetHashCode() => Identity.GetHashCode(StringComparison.Ordinal);
	}
}
