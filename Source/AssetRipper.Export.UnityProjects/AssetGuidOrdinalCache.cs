using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;

namespace AssetRipper.Export.UnityProjects;

/// <summary>
/// Indexes stable GUID ordinals during synchronous export collection creation.
/// Existing collection identities stay unchanged in this phase. Appending collections
/// or bundles preserves earlier ordinals and indexes only the new list entries.
/// </summary>
/// <remarks>
/// Each thread has an independent scope. Scopes do not flow to asynchronous work
/// and must be disposed on the creating thread in nesting order.
/// </remarks>
internal sealed class AssetGuidOrdinalCache : IDisposable
{
	[ThreadStatic]
	private static AssetGuidOrdinalCache? current;

	private readonly AssetGuidOrdinalCache? previous;
	private readonly Dictionary<AssetCollection, int> collectionOrdinals = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<Bundle, int> bundleOrdinals = new(ReferenceEqualityComparer.Instance);
	private readonly Dictionary<Bundle, BundleIndex> bundleIndices = new(ReferenceEqualityComparer.Instance);
	private bool disposed;

	private AssetGuidOrdinalCache(Bundle root)
	{
		previous = current;
		IndexBundle(root, 0);
		current = this;
	}

	internal int IndexedCollectionCount => collectionOrdinals.Count;
	internal int IndexedBundleCount => bundleOrdinals.Count;
	internal int CollectionEntryVisits { get; private set; }
	internal int BundleEntryVisits { get; private set; }

	internal static AssetGuidOrdinalCache BeginScope(Bundle root) => new(root);

	internal static int GetCollectionDisambiguationIndex(AssetCollection collection)
	{
		if (current is { } cache && cache.EnsureBundleIndexed(collection.Bundle))
		{
			cache.EnsureCollectionIndexCurrent(collection.Bundle, cache.bundleIndices[collection.Bundle]);
			if (cache.collectionOrdinals.TryGetValue(collection, out int ordinal))
			{
				return ordinal;
			}
		}

		int matchingCollectionIndex = 0;
		foreach (AssetCollection candidate in collection.Bundle.Collections)
		{
			if (candidate.Name == collection.Name
				&& candidate.FilePath == collection.FilePath
				&& candidate.GetType() == collection.GetType())
			{
				if (ReferenceEquals(candidate, collection))
				{
					return matchingCollectionIndex;
				}
				matchingCollectionIndex++;
			}
		}
		return -1;
	}

	internal static int GetBundleDisambiguationIndex(Bundle bundle)
	{
		if (current is { } cache && cache.EnsureBundleIndexed(bundle))
		{
			return cache.bundleOrdinals[bundle];
		}

		if (bundle.Parent is not { } parent)
		{
			return 0;
		}
		int matchingBundleIndex = 0;
		foreach (Bundle candidate in parent.Bundles)
		{
			bool isSameIdentity = bundle is ProcessedBundle
				? candidate is ProcessedBundle
				: candidate.GetType() == bundle.GetType() && candidate.Name == bundle.Name;
			if (isSameIdentity)
			{
				if (ReferenceEquals(candidate, bundle))
				{
					return matchingBundleIndex;
				}
				matchingBundleIndex++;
			}
		}
		return -1;
	}

	private bool EnsureBundleIndexed(Bundle bundle)
	{
		if (bundleIndices.ContainsKey(bundle))
		{
			return true;
		}
		if (bundle.Parent is not { } parent || !EnsureBundleIndexed(parent))
		{
			return false;
		}

		IndexNewBundles(parent, bundleIndices[parent]);
		return bundleIndices.ContainsKey(bundle);
	}

	private void IndexBundle(Bundle bundle, int ordinal)
	{
		BundleIndex index = new();
		bundleIndices.Add(bundle, index);
		bundleOrdinals.Add(bundle, ordinal);
		IndexNewCollections(bundle, index);
		IndexNewBundles(bundle, index);
	}

	private void EnsureCollectionIndexCurrent(Bundle bundle, BundleIndex index)
	{
		if (index.IdentityRevision == bundle.CollectionIdentityRevision
			&& index.CollectionEntries.Count == bundle.Collections.Count)
		{
			return;
		}

		bool needsRebuild = index.CollectionEntries.Count > bundle.Collections.Count;
		int existingCount = Math.Min(index.CollectionEntries.Count, bundle.Collections.Count);
		for (int i = 0; i < existingCount && !needsRebuild; i++)
		{
			AssetCollection indexed = index.CollectionEntries[i];
			AssetCollection currentCollection = bundle.Collections[i];
			needsRebuild = !ReferenceEquals(indexed, currentCollection)
				|| !index.CollectionIdentities.TryGetValue(indexed, out CollectionIdentity identity)
				|| identity != GetCollectionIdentity(currentCollection);
		}

		if (needsRebuild)
		{
			foreach (AssetCollection oldCollection in index.CollectionEntries)
			{
				collectionOrdinals.Remove(oldCollection);
			}
			index.CollectionEntries.Clear();
			index.CollectionIdentities.Clear();
			index.CollectionIdentityCounts.Clear();
			index.CollectionCount = 0;
		}
		IndexNewCollections(bundle, index);
	}

	private void IndexNewCollections(Bundle bundle, BundleIndex index)
	{
		while (index.CollectionCount < bundle.Collections.Count)
		{
			AssetCollection collection = bundle.Collections[index.CollectionCount++];
			CollectionEntryVisits++;
			CollectionIdentity identity = GetCollectionIdentity(collection);
			index.CollectionIdentityCounts.TryGetValue(identity, out int ordinal);
			index.CollectionIdentityCounts[identity] = ordinal + 1;
			// Bundle.AddCollection permits repeated references. The original scan uses
			// the first occurrence when a collection is registered more than once.
			collectionOrdinals.TryAdd(collection, ordinal);
			index.CollectionEntries.Add(collection);
			index.CollectionIdentities[collection] = identity;
		}
		index.IdentityRevision = bundle.CollectionIdentityRevision;
	}

	private static CollectionIdentity GetCollectionIdentity(AssetCollection collection)
	{
		return new(collection.GetType(), collection.Name, collection.FilePath);
	}

	private void IndexNewBundles(Bundle bundle, BundleIndex index)
	{
		while (index.ChildBundleCount < bundle.Bundles.Count)
		{
			Bundle child = bundle.Bundles[index.ChildBundleCount++];
			BundleEntryVisits++;
			BundleIdentity identity = new(child.GetType(), child is ProcessedBundle ? null : child.Name);
			index.BundleIdentityCounts.TryGetValue(identity, out int ordinal);
			index.BundleIdentityCounts[identity] = ordinal + 1;
			if (!bundleIndices.ContainsKey(child))
			{
				IndexBundle(child, ordinal);
			}
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		if (!ReferenceEquals(current, this))
		{
			throw new InvalidOperationException("GUID ordinal scopes must be disposed on their creating thread in nesting order.");
		}
		current = previous;
		disposed = true;
	}

	private sealed class BundleIndex
	{
		public int CollectionCount { get; set; }
		public int ChildBundleCount { get; set; }
		public Dictionary<CollectionIdentity, int> CollectionIdentityCounts { get; } = new();
		public Dictionary<BundleIdentity, int> BundleIdentityCounts { get; } = new();
		public List<AssetCollection> CollectionEntries { get; } = [];
		public Dictionary<AssetCollection, CollectionIdentity> CollectionIdentities { get; } = new(ReferenceEqualityComparer.Instance);
		public int IdentityRevision { get; set; }
	}

	private readonly record struct CollectionIdentity(Type Type, string Name, string FilePath);
	private readonly record struct BundleIdentity(Type Type, string? Name);
}
