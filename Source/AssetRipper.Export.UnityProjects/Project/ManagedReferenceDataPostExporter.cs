using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.Processing;
using AssetRipper.SerializationLogic;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using System.Text.Json;

namespace AssetRipper.Export.UnityProjects.Project;

/// <summary>
/// Saves unresolved managed reference payloads outside the Unity project, along
/// with their source identities and layouts needed for a later recovery attempt.
/// </summary>
public sealed class ManagedReferenceDataPostExporter : IPostExporter
{
	public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
	{
		string manifestPath = fileSystem.Path.Join(settings.AuxiliaryFilesPath, "managed_reference_data.json");
		string dataPath = fileSystem.Path.Join(settings.AuxiliaryFilesPath, "managed_reference_data.bin");
		if (!PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, manifestPath, "the managed reference manifest")
			|| !PostExporterPathGuard.IsSafeOutputPath(fileSystem, settings, dataPath, "the managed reference payloads"))
		{
			return;
		}

		fileSystem.Directory.Create(settings.AuxiliaryFilesPath);
		string temporaryManifest = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, manifestPath);
		string temporaryData = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, dataPath);
		int count = 0;
		try
		{
			using (Stream manifest = fileSystem.File.Create(temporaryManifest))
			using (Stream payload = fileSystem.File.Create(temporaryData))
			using (Utf8JsonWriter writer = new(manifest, new JsonWriterOptions { Indented = true }))
			{
				writer.WriteStartObject();
				writer.WriteNumber("FormatVersion", 1);
				writer.WriteString("DataFile", fileSystem.Path.GetFileName(dataPath));
				writer.WriteString("Description", "Original framed managed reference bytes whose field layouts could not be resolved. These fields are absent from the exported Unity YAML. Offsets and lengths refer to DataFile. Embedded object pointers retain their source file IDs and path IDs.");
				writer.WriteStartArray("References");
				int collectionIndex = 0;
				foreach (AssetCollection collection in gameData.GameBundle.FetchAssetCollections())
				{
					foreach (IMonoBehaviour behaviour in collection.OfType<IMonoBehaviour>())
					{
						if (behaviour.Structure is not SerializableStructure structure)
						{
							continue;
						}
						for (int fieldIndex = 0; fieldIndex < structure.Fields.Length; fieldIndex++)
						{
							if (structure.Type.Fields[fieldIndex].Type != ManagedReferenceTypes.Registry)
							{
								continue;
							}
							SerializableStructure registry = structure.Fields[fieldIndex].AsStructure;
							IUnityAssetBase[] entries = registry[ManagedReferenceTypes.ReferenceIdsFieldName].AsAssetArray;
							for (int recordIndex = 0; recordIndex < entries.Length; recordIndex++)
							{
								SerializableStructure entry = (SerializableStructure)entries[recordIndex];
								if (entry[ManagedReferenceTypes.DataFieldName].AsAsset is not UnresolvedManagedReferenceData data)
								{
									continue;
								}
								WriteReference(writer, collection, collectionIndex, behaviour, structure.Type.Fields[fieldIndex].Name, recordIndex, entry, data, payload.Position);
								payload.Write(data.RawData.Span);
								count++;
							}
						}
					}
					collectionIndex++;
				}
				writer.WriteEndArray();
				writer.WriteEndObject();
			}

			using AtomicExportFileSet outputs = new(fileSystem, [manifestPath, dataPath]);
			fileSystem.File.Move(temporaryData, dataPath, overwrite: false);
			fileSystem.File.Move(temporaryManifest, manifestPath, overwrite: false);
			outputs.Commit();
		}
		finally
		{
			AtomicExportFile.TryDelete(fileSystem, temporaryManifest);
			AtomicExportFile.TryDelete(fileSystem, temporaryData);
		}
		if (count > 0)
		{
			Logger.Warning(LogCategory.Export, $"Preserved {count} unresolved managed reference records in {manifestPath}. Their field layouts could not be reconstructed for Unity YAML.");
		}
	}

	private static void WriteReference(Utf8JsonWriter writer, AssetCollection collection, int collectionIndex,
		IMonoBehaviour behaviour, string registryField, int index,
		SerializableStructure entry, UnresolvedManagedReferenceData data, long offset)
	{
		SerializableStructure type = entry[ManagedReferenceTypes.TypeFieldName].AsStructure;
		writer.WriteStartObject();
		writer.WriteNumber("CollectionIndex", collectionIndex);
		writer.WriteString("CollectionName", collection.Name);
		writer.WriteString("CollectionPath", collection.FilePath);
		writer.WriteStartArray("Dependencies");
		foreach (AssetCollection? dependency in collection.Dependencies)
		{
			if (dependency is null)
			{
				writer.WriteNullValue();
			}
			else
			{
				writer.WriteStartObject();
				writer.WriteString("Name", dependency.Name);
				writer.WriteString("Path", dependency.FilePath);
				writer.WriteEndObject();
			}
		}
		writer.WriteEndArray();
		writer.WriteNumber("HostPathID", behaviour.PathID);
		writer.WriteString("HostName", behaviour.Name.String);
		writer.WriteString("HostOriginalPath", behaviour.OriginalPath);
		writer.WriteString("RegistryField", registryField);
		writer.WriteNumber("RecordIndex", index);
		writer.WriteNumber("ReferenceID", entry[ManagedReferenceTypes.ReferenceIdFieldName].AsInt64);
		writer.WriteString("Class", type[ManagedReferenceTypes.ClassFieldName].AsString.String);
		writer.WriteString("Namespace", type[ManagedReferenceTypes.NamespaceFieldName].AsString.String);
		writer.WriteString("Assembly", type[ManagedReferenceTypes.AssemblyFieldName].AsString.String);
		writer.WriteString("UnityVersion", data.Version.ToString());
		writer.WriteString("EndianType", data.EndianType.ToString());
		writer.WriteString("TransferFlags", data.Flags.ToString());
		writer.WriteString("FailureReason", data.FailureReason);
		writer.WriteNumber("Offset", offset);
		writer.WriteNumber("Length", data.RawData.Length);
		writer.WriteEndObject();
	}
}
