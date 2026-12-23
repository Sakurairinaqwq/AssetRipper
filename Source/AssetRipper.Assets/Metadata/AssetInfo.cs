using AssetRipper.Assets.Collections;

namespace AssetRipper.Assets.Metadata;

/// <summary>
/// Identifies an asset within an asset collection.
/// </summary>
/// <param name="Collection">The collection containing the asset.</param>
/// <param name="PathID">The asset's path ID.</param>
/// <param name="ClassID">The asset's native class ID.</param>
public readonly record struct AssetInfo(AssetCollection Collection, long PathID, int ClassID)
{
	public AssetInfo(AssetCollection collection, long pathID, int classID, bool isStripped)
		: this(collection, pathID, classID)
	{
		IsStripped = isStripped;
	}

	/// <summary>
	/// Whether the serialized object is marked as stripped.
	/// </summary>
	public bool IsStripped { get; init; }

	// IsStripped describes the serialized representation, not the asset's identity.
	// Keep equality compatible with the original three-field AssetInfo identity.
	public bool Equals(AssetInfo other) =>
		EqualityComparer<AssetCollection>.Default.Equals(Collection, other.Collection)
		&& PathID == other.PathID
		&& ClassID == other.ClassID;

	public override int GetHashCode() => HashCode.Combine(Collection, PathID, ClassID);
}
