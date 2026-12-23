using AssetRipper.Assets.Bundles;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;

namespace AssetRipper.Assets.Tests;

public class NestedBundleResolutionTests
{
	[Test]
	public async Task CollectionResolutionFindsNestedSiblingBundle()
	{
		(GameBundle root, ProcessedBundle source, ProcessedBundle destination) = CreateNestedSiblingBundles();
		var expectedCollection = destination.AddNewProcessedCollection("nested-collection", UnityVersion.MinVersion);

		await Assert.That(root.ResolveCollection("nested-collection")).IsEqualTo(expectedCollection);
		await Assert.That(source.ResolveCollection("nested-collection")).IsEqualTo(expectedCollection);
	}

	[Test]
	public async Task ResourceResolutionFindsNestedSiblingBundle()
	{
		(GameBundle root, ProcessedBundle source, ProcessedBundle destination) = CreateNestedSiblingBundles();
		ResourceFile expectedResource = new(SmartStream.CreateMemory(), "nested-resource.resS", "nested-resource.resS");
		destination.AddResource(expectedResource);

		await Assert.That(root.ResolveResource("nested-resource.resS")).IsEqualTo(expectedResource);
		await Assert.That(source.ResolveResource("nested-resource.resS")).IsEqualTo(expectedResource);
	}

	[Test]
	public async Task BundleCannotBeItsOwnChild()
	{
		ProcessedBundle bundle = new("bundle");

		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => bundle.AddBundle(bundle)));

		await Assert.That(bundle.Parent).IsNull();
		await Assert.That(bundle.Bundles.Count).IsEqualTo(0);
	}

	[Test]
	public async Task ChildCannotAttachItsParent()
	{
		ProcessedBundle parent = new("parent");
		ProcessedBundle child = new("child");
		parent.AddBundle(child);

		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => child.AddBundle(parent)));

		await Assert.That(parent.Parent).IsNull();
		await Assert.That(child.Parent).IsEqualTo(parent);
		await Assert.That(parent.Bundles.Count).IsEqualTo(1);
		await Assert.That(child.Bundles.Count).IsEqualTo(0);
	}

	[Test]
	public async Task DescendantCannotAttachAnAncestor()
	{
		ProcessedBundle root = new("root");
		ProcessedBundle middle = new("middle");
		ProcessedBundle leaf = new("leaf");
		root.AddBundle(middle);
		middle.AddBundle(leaf);

		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => leaf.AddBundle(root)));

		await Assert.That(root.Parent).IsNull();
		await Assert.That(middle.Parent).IsEqualTo(root);
		await Assert.That(leaf.Parent).IsEqualTo(middle);
		await Assert.That(leaf.Bundles.Count).IsEqualTo(0);
	}

	[Test]
	public async Task AddingTheSameChildTwiceKeepsOneChild()
	{
		ProcessedBundle parent = new("parent");
		ProcessedBundle child = new("child");
		parent.AddBundle(child);

		parent.AddBundle(child);

		await Assert.That(parent.Bundles.Count).IsEqualTo(1);
		await Assert.That(child.Parent).IsEqualTo(parent);
	}

	[Test]
	public async Task ChildCannotBeMovedToADifferentParent()
	{
		ProcessedBundle parent = new("parent");
		ProcessedBundle otherParent = new("other-parent");
		ProcessedBundle child = new("child");
		parent.AddBundle(child);

		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => otherParent.AddBundle(child)));

		await Assert.That(parent.Bundles.Count).IsEqualTo(1);
		await Assert.That(otherParent.Bundles.Count).IsEqualTo(0);
		await Assert.That(child.Parent).IsEqualTo(parent);
	}

	private static (GameBundle Root, ProcessedBundle Source, ProcessedBundle Destination) CreateNestedSiblingBundles()
	{
		GameBundle root = new();
		ProcessedBundle sourceParent = new("source-parent");
		ProcessedBundle source = new("source");
		ProcessedBundle destinationParent = new("destination-parent");
		ProcessedBundle destination = new("destination");
		root.AddBundle(sourceParent);
		sourceParent.AddBundle(source);
		root.AddBundle(destinationParent);
		destinationParent.AddBundle(destination);
		return (root, source, destination);
	}
}
