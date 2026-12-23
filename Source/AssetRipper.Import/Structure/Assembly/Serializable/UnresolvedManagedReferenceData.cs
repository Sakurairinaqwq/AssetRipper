using AssetRipper.Assets;
using AssetRipper.Assets.Cloning;
using AssetRipper.Assets.IO.Writing;
using AssetRipper.IO.Endian;
using AssetRipper.IO.Files.SerializedFiles;

namespace AssetRipper.Import.Structure.Assembly.Serializable;

/// <summary>
/// Preserves a framed managed reference whose type layout is unavailable.
/// The bytes include record padding and can only be written with their original endianness.
/// </summary>
/// <remarks>
/// No fields can be emitted to Unity YAML without a type layout. Project export
/// saves this payload separately so that losing the layout does not discard the bytes.
/// </remarks>
public sealed class UnresolvedManagedReferenceData : UnityAssetBase, IDeepCloneable
{
	private byte[] rawData;

	internal UnresolvedManagedReferenceData(ReadOnlySpan<byte> rawData, EndianType endianType, UnityVersion version, TransferInstructionFlags flags, string failureReason)
	{
		this.rawData = rawData.ToArray();
		EndianType = endianType;
		Version = version;
		Flags = flags;
		FailureReason = failureReason;
	}

	public ReadOnlyMemory<byte> RawData => rawData;
	public EndianType EndianType { get; private set; }
	public UnityVersion Version { get; private set; }
	public TransferInstructionFlags Flags { get; private set; }
	public string FailureReason { get; private set; }

	private void Write(AssetWriter writer)
	{
		if (writer.AssetCollection.EndianType != EndianType)
		{
			throw new NotSupportedException("Unresolved managed reference data cannot be converted to a different endianness.");
		}
		writer.Write(rawData);
	}

	public override void WriteEditor(AssetWriter writer) => Write(writer);
	public override void WriteRelease(AssetWriter writer) => Write(writer);

	public override void CopyValues(IUnityAssetBase? source, PPtrConverter converter)
	{
		if (source is null)
		{
			Reset();
			return;
		}
		UnresolvedManagedReferenceData data = (UnresolvedManagedReferenceData)source;
		rawData = data.rawData.ToArray();
		EndianType = data.EndianType;
		Version = data.Version;
		Flags = data.Flags;
		FailureReason = data.FailureReason;
	}

	public UnresolvedManagedReferenceData DeepClone(PPtrConverter converter) => new(rawData, EndianType, Version, Flags, FailureReason);
	IUnityAssetBase IDeepCloneable.DeepClone(PPtrConverter converter) => DeepClone(converter);

	public override void Reset() => rawData = [];
}
