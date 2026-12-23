using AssetRipper.Assets;
using AssetRipper.Assets.IO.Writing;
using AssetRipper.IO.Endian;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.SerializationLogic;

namespace AssetRipper.Import.Structure.Assembly.Serializable;

/// <summary>
/// Reads the <see cref="ManagedReferenceTypes.Registry"/> containing the objects referenced by an asset's [SerializeReference] fields.
/// </summary>
/// <remarks>
/// The first two registry formats are described by type tree nodes.
/// In the first, the objects are terminated by an entry with the terminus type and an object's identifier is its index.
/// In the second, the objects are preceded by a count and each object stores its own identifier.
/// The third stores type and record tables followed by separately sized data blobs in a frame.
/// All are read into <see cref="ManagedReferenceTypes.Registry"/>.
/// </remarks>
internal static class ManagedReferenceRegistryReader
{
	private const int TerminatedFormat = 1;
	private const int CountedFormat = 2;
	internal const int FramedFormat = 3;

	private const string TerminusClassName = "Terminus";
	private const string TerminusNamespace = "UnityEngine.DMAT";
	private const string TerminusAssemblyName = "FAKE_ASM";

	/// <summary>
	/// The identifier of a reference to an object that could not be deserialized.
	/// </summary>
	private const long UnknownReferenceId = -1;

	/// <summary>
	/// The identifier of a null reference.
	/// </summary>
	private const long NullReferenceId = -2;

	public static SerializableStructure Read(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver)
	{
		SerializableStructure registry = new(ManagedReferenceTypes.Registry, depth, version);
		int format = reader.ReadInt32();
		registry[ManagedReferenceTypes.VersionFieldName].AsInt32 = format;
		registry[ManagedReferenceTypes.ReferenceIdsFieldName].AsAssetArray = format switch
		{
			TerminatedFormat => ReadTerminatedObjects(ref reader, version, flags, depth + 1, resolver),
			CountedFormat => ReadCountedObjects(ref reader, version, flags, depth + 1, resolver),
			FramedFormat => ReadFrame(ref reader, version, flags, depth + 1, resolver),
			_ => throw new NotSupportedException($"Managed reference registry format {format} is not supported."),
		};

		//The array of referenced objects is aligned, which is not necessarily true of the objects themselves.
		reader.Align();

		return registry;
	}

	private static IUnityAssetBase[] ReadFrame(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver)
	{
		EndianSpanReader frame = new(reader.ReadBytesExact(checked((int)reader.ReadUInt32())), reader.Type);
		int typeCount = ReadCount(ref frame, 3 * sizeof(int));
		SerializableStructure[] types = new SerializableStructure[typeCount];
		for (int i = 0; i < types.Length; i++)
		{
			types[i] = ReadManagedType(ref frame, version, flags, depth + 1, resolver);
		}

		int count = ReadCount(ref frame, 16);
		EndianSpanReader records = new(frame.ReadBytesExact(16 * count), reader.Type);
		IUnityAssetBase[] entries = new IUnityAssetBase[count];
		ManagedReferenceTypeResolution?[] resolvedTypes = new ManagedReferenceTypeResolution?[types.Length];
		for (int i = 0; i < entries.Length; i++)
		{
			long rid = records.ReadInt64();
			int typeIndex = records.ReadInt32();
			int size = records.ReadInt32();
			if (typeIndex < -1 || typeIndex >= types.Length || size < 0 || (typeIndex == -1 && size != 0))
			{
				throw new InvalidDataException($"Invalid managed reference record for rid {rid}: type {typeIndex}, size {size}.");
			}
			ReadOnlySpan<byte> blobData = frame.ReadBytesExact(size);
			EndianSpanReader blob = new(blobData, reader.Type);
			SerializableStructure type = typeIndex < 0 ? new(ManagedReferenceTypes.ReferencedManagedType, depth + 1, version) : types[typeIndex];
			try
			{
				ManagedReferenceTypeResolution? resolvedType = null;
				if (typeIndex >= 0)
				{
					resolvedType = resolvedTypes[typeIndex];
					if (resolvedType is null)
					{
						try
						{
							resolvedType = ResolveReferencedObjectType(type, version, resolver);
						}
						catch (Exception exception) when (exception is not OutOfMemoryException)
						{
							resolvedType = new ManagedReferenceTypeResolution(null, exception.Message);
						}
						resolvedTypes[typeIndex] = resolvedType;
					}
				}
				entries[i] = ReadReferencedObject(ref blob, version, flags, depth, resolver, type, rid, isFramed: true, resolvedType);
				blob.Align();
				if (blob.Position != size)
				{
					throw new InvalidDataException($"Managed reference {rid} does not match its declared size of {size}.");
				}
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// The record's explicit frame boundary allows us to preserve its bytes
				// and continue reading the host even when a stale or incomplete type
				// layout cannot consume the record safely.
				SerializableStructure entry = new(ManagedReferenceTypes.ReferencedObject, depth, version);
				entry[ManagedReferenceTypes.ReferenceIdFieldName].AsInt64 = rid;
				entry[ManagedReferenceTypes.TypeFieldName].AsAsset = type;
				entry[ManagedReferenceTypes.DataFieldName].AsAsset = new UnresolvedManagedReferenceData(
					blobData, reader.Type, version, flags,
					$"Could not deserialize framed managed reference {rid} as {type[ManagedReferenceTypes.ClassFieldName].AsString.String}. Reason: {exception.Message}");
				entries[i] = entry;
			}
		}
		if (frame.Position != frame.Length)
		{
			throw new InvalidDataException("Managed reference records do not cover the registry frame.");
		}
		return entries;

		static int ReadCount(ref EndianSpanReader frame, int minimumSize)
		{
			int count = frame.ReadInt32();
			if (count < 0 || count > (frame.Length - frame.Position) / minimumSize)
			{
				throw new InvalidDataException($"Invalid managed reference table count: {count}.");
			}
			return count;
		}
	}

	internal static void WriteFrame(AssetWriter writer, IUnityAssetBase[] entries)
	{
		using MemoryStream frame = new();
		using AssetWriter payload = new(frame, writer.AssetCollection);
		Dictionary<(string, string, string), int> types = [];
		List<SerializableStructure> typeTable = [];
		int[] typeIndices = new int[entries.Length];
		for (int i = 0; i < entries.Length; i++)
		{
			SerializableStructure entry = (SerializableStructure)entries[i];
			SerializableStructure type = entry[ManagedReferenceTypes.TypeFieldName].AsStructure;
			string name = type[ManagedReferenceTypes.ClassFieldName].AsString.String;
			bool hasUnresolvedData = entry[ManagedReferenceTypes.DataFieldName].AsAsset is UnresolvedManagedReferenceData;
			if (name.Length == 0 && !hasUnresolvedData)
			{
				typeIndices[i] = -1;
				continue;
			}
			(string, string, string) key = (name, type[ManagedReferenceTypes.NamespaceFieldName].AsString.String, type[ManagedReferenceTypes.AssemblyFieldName].AsString.String);
			if (!types.TryGetValue(key, out int index))
			{
				index = typeTable.Count;
				typeTable.Add(type);
				types.Add(key, index);
			}
			typeIndices[i] = index;
		}
		payload.Write(typeTable.Count);
		foreach (SerializableStructure type in typeTable)
		{
			type.Write(payload);
		}
		payload.Write(entries.Length);
		long recordPosition = frame.Position;
		frame.Position += entries.Length * 16L;
		for (int i = 0; i < entries.Length; i++)
		{
			SerializableStructure entry = (SerializableStructure)entries[i];
			long start = frame.Position;
			entry[ManagedReferenceTypes.DataFieldName].AsAsset.Write(payload);
			payload.AlignStream();
			long end = frame.Position;
			frame.Position = recordPosition;
			payload.Write(entry[ManagedReferenceTypes.ReferenceIdFieldName].AsInt64);
			payload.Write(typeIndices[i]);
			payload.Write(checked((int)(end - start)));
			recordPosition = frame.Position;
			frame.Position = end;
		}
		writer.Write(FramedFormat);
		writer.Write(checked((int)frame.Length));
		frame.WriteTo(writer.BaseStream);
	}

	internal static void WriteTerminated(AssetWriter writer, IUnityAssetBase[] entries)
	{
		writer.Write(TerminatedFormat);
		foreach (IUnityAssetBase entryAsset in entries)
		{
			SerializableStructure entry = (SerializableStructure)entryAsset;
			SerializableStructure managedType = entry[ManagedReferenceTypes.TypeFieldName].AsStructure;
			managedType.Write(writer);

			string className = managedType[ManagedReferenceTypes.ClassFieldName].AsString.String;
			string assemblyName = managedType[ManagedReferenceTypes.AssemblyFieldName].AsString.String;
			if (className.Length > 0 && assemblyName.Length > 0)
			{
				entry[ManagedReferenceTypes.DataFieldName].AsAsset.Write(writer);
			}
		}

		SerializableStructure terminus = new(ManagedReferenceTypes.ReferencedManagedType, 0);
		terminus[ManagedReferenceTypes.ClassFieldName].AsString = TerminusClassName;
		terminus[ManagedReferenceTypes.NamespaceFieldName].AsString = TerminusNamespace;
		terminus[ManagedReferenceTypes.AssemblyFieldName].AsString = TerminusAssemblyName;
		terminus.Write(writer);
		writer.AlignStream();
	}

	private static IUnityAssetBase[] ReadTerminatedObjects(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver)
	{
		List<IUnityAssetBase> referencedObjects = [];
		while (true)
		{
			if (reader.Position >= reader.Length)
			{
				throw new EndOfStreamException($"The managed reference registry ended after {referencedObjects.Count} objects without a terminus.");
			}

			SerializableStructure managedType = ReadManagedType(ref reader, version, flags, depth + 1, resolver);
			if (IsTerminus(managedType))
			{
				return referencedObjects.ToArray();
			}

			referencedObjects.Add(ReadReferencedObject(ref reader, version, flags, depth, resolver, managedType, referencedObjects.Count));
		}
	}

	private static IUnityAssetBase[] ReadCountedObjects(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver)
	{
		int count = reader.ReadInt32();
		if (count < 0)
		{
			throw new InvalidDataException($"The managed reference registry has a negative object count: {count}.");
		}

		long remainingBytes = reader.Length - reader.Position;
		const int MinimumEntrySize = sizeof(long) + 3 * sizeof(int); // ReferenceId + ClassName + Namespace + AssemblyName
		if (count > remainingBytes / MinimumEntrySize)
		{
			throw new EndOfStreamException($"The stream only has {remainingBytes} bytes remaining, so {count} referenced objects cannot be read.");
		}

		IUnityAssetBase[] referencedObjects = new IUnityAssetBase[count];
		for (int i = 0; i < count; i++)
		{
			long referenceId = reader.ReadInt64();
			SerializableStructure managedType = ReadManagedType(ref reader, version, flags, depth + 1, resolver);
			referencedObjects[i] = ReadReferencedObject(ref reader, version, flags, depth, resolver, managedType, referenceId);
		}
		return referencedObjects;
	}

	private static SerializableStructure ReadManagedType(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver)
	{
		SerializableStructure managedType = new(ManagedReferenceTypes.ReferencedManagedType, depth);
		managedType.Read(ref reader, version, flags, resolver);
		return managedType;
	}

	private static SerializableStructure ReadReferencedObject(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver, SerializableStructure managedType, long referenceId, bool isFramed = false, ManagedReferenceTypeResolution? resolvedType = null)
	{
		SerializableStructure referencedObject = new(ManagedReferenceTypes.ReferencedObject, depth, version);
		referencedObject[ManagedReferenceTypes.ReferenceIdFieldName].AsInt64 = referenceId;
		referencedObject[ManagedReferenceTypes.TypeFieldName].AsAsset = managedType;
		referencedObject[ManagedReferenceTypes.DataFieldName].AsAsset = ReadReferencedObjectData(ref reader, version, flags, depth + 1, resolver, managedType, referenceId, isFramed, resolvedType);
		return referencedObject;
	}

	private static IUnityAssetBase ReadReferencedObjectData(ref EndianSpanReader reader, UnityVersion version, TransferInstructionFlags flags, int depth, ITypeResolver resolver, SerializableStructure managedType, long referenceId, bool isFramed, ManagedReferenceTypeResolution? resolvedType)
	{
		string className = managedType[ManagedReferenceTypes.ClassFieldName].AsString.String;
		string assemblyName = managedType[ManagedReferenceTypes.AssemblyFieldName].AsString.String;
		if (referenceId is UnknownReferenceId or NullReferenceId || className.Length == 0 || assemblyName.Length == 0)
		{
			//Null and unknown references have no content.
			return new SerializableStructure(ManagedReferenceTypes.ReferencedObjectData, depth, version);
		}

		string namespaceName = managedType[ManagedReferenceTypes.NamespaceFieldName].AsString.String;
		SerializableType? serializableType;
		string? failureReason;
		if (resolvedType is { } cachedType)
		{
			serializableType = cachedType.Type;
			failureReason = cachedType.FailureReason;
		}
		else
		{
			ManagedReferenceTypeResolution resolution = ResolveReferencedObjectType(managedType, version, resolver);
			serializableType = resolution.Type;
			failureReason = resolution.FailureReason;
		}

		if (serializableType is null)
		{
			ScriptIdentifier scriptID = new(SpecialFileNames.RemoveAssemblyFileExtension(assemblyName), namespaceName, className);
			string message = $"Could not resolve the referenced type {scriptID.UniqueName}. Reason: {failureReason}";
			if (isFramed)
			{
				return new UnresolvedManagedReferenceData(reader.ReadBytesExact(reader.Length - reader.Position), reader.Type, version, flags, message);
			}
			throw new InvalidDataException(message);
		}

		SerializableStructure data = new(serializableType, depth);
		data.Read(ref reader, version, flags, resolver);
		return data;
	}

	private static ManagedReferenceTypeResolution ResolveReferencedObjectType(SerializableStructure managedType, UnityVersion version, ITypeResolver resolver)
	{
		string className = managedType[ManagedReferenceTypes.ClassFieldName].AsString.String;
		string namespaceName = managedType[ManagedReferenceTypes.NamespaceFieldName].AsString.String;
		string assemblyName = managedType[ManagedReferenceTypes.AssemblyFieldName].AsString.String;
		ScriptIdentifier scriptID = new(SpecialFileNames.RemoveAssemblyFileExtension(assemblyName), namespaceName, className);
		return resolver.TryGetSerializableType(scriptID, version, out SerializableType? type, out string? failureReason)
			? new ManagedReferenceTypeResolution(type, null)
			: new ManagedReferenceTypeResolution(null, failureReason);
	}

	private readonly record struct ManagedReferenceTypeResolution(SerializableType? Type, string? FailureReason);

	private static bool IsTerminus(SerializableStructure managedType)
	{
		return managedType[ManagedReferenceTypes.ClassFieldName].AsString.String == TerminusClassName
			&& managedType[ManagedReferenceTypes.NamespaceFieldName].AsString.String == TerminusNamespace
			&& managedType[ManagedReferenceTypes.AssemblyFieldName].AsString.String == TerminusAssemblyName;
	}
}
