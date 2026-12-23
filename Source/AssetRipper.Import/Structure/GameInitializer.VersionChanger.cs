using AssetRipper.Assets;
using AssetRipper.Assets.Cloning;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Generics;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_0;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Classes.ClassID_2;
using AssetRipper.SourceGenerated.Classes.ClassID_25;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.ChannelInfo;
using AssetRipper.SourceGenerated.Subclasses.ComponentPair;
using AssetRipper.SourceGenerated.Subclasses.CompressedMesh;
using AssetRipper.SourceGenerated.Subclasses.VertexData;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace AssetRipper.Import.Structure;

internal sealed partial record class GameInitializer
{
	private static class VersionChanger
	{
		public static void ChangeVersions(IEnumerable<AssetCollection> collections, UnityVersion targetVersion)
		{
			List<IUnityObjectBase> list = new();

			foreach (AssetCollection collection in collections)
			{
				if (collection.Version == targetVersion)
				{
					continue;
				}

				list.Clear();
				list.EnsureCapacity(collection.Count);
				list.AddRange(collection);
				List<(IUnityObjectBase Original, IUnityObjectBase Replacement)> replacements = new(list.Count);
				bool conversionSucceeded = true;
				foreach (IUnityObjectBase original in list)
				{
					if (original is not IObject)
					{
						continue;
					}

					IUnityObjectBase replacement = AssetFactory.Create(original.AssetInfo, targetVersion);
					if (original.GetType() == replacement.GetType())
					{
						continue;
					}

					replacement.CopyValues(original);
					if (!HandleDifferingFields(original, replacement, targetVersion))
					{
						conversionSucceeded = false;
						break;
					}
					replacements.Add((original, replacement));
				}

				if (!conversionSucceeded)
				{
					Logger.Warning(LogCategory.Import, $"Could not fully migrate collection '{collection.Name}' to Unity {targetVersion}. The collection and its original asset versions were preserved.");
					continue;
				}

				foreach ((IUnityObjectBase _, IUnityObjectBase replacement) in replacements)
				{
					collection.ReplaceAsset(replacement);
				}

				Version(collection) = targetVersion;
			}
		}

		private static bool HandleDifferingFields(IUnityObjectBase original, IUnityObjectBase replacement, UnityVersion targetVersion)
		{
			if (original is IRenderer renderer)
			{
				IRenderer newRenderer = (IRenderer)replacement;
				if (renderer.Has_StaticBatchInfo_C25())
				{
					if (newRenderer.Has_SubsetIndices_C25())
					{
						AssetList<uint> list = newRenderer.SubsetIndices_C25;
						list.AddRange(Enumerable.Range(renderer.StaticBatchInfo_C25.FirstSubMesh, renderer.StaticBatchInfo_C25.SubMeshCount).Select(i => (uint)i));
					}
				}
				else
				{
					if (newRenderer.Has_StaticBatchInfo_C25())
					{
						AssetList<uint> list = renderer.SubsetIndices_C25;
						unchecked
						{
							if (list.Count is > 0 and <= ushort.MaxValue && list[0] <= ushort.MaxValue)
							{
								bool compatible = true;
								for (int i = 0; i < list.Count - 1; i++)
								{
									if (list[i] + 1 != list[i + 1])
									{
										compatible = false;
										break;
									}
								}
								if (compatible)
								{
									newRenderer.StaticBatchInfo_C25.FirstSubMesh = (ushort)list[0];
									newRenderer.StaticBatchInfo_C25.SubMeshCount = (ushort)list.Count;
								}
							}
						}
					}
				}
			}
			else if (original is IMonoBehaviour monoBehaviour)
			{
				IMonoBehaviour newMonoBehaviour = (IMonoBehaviour)replacement;
				if (monoBehaviour.Structure is UnloadedStructure unloadedStructure)
				{
					newMonoBehaviour.Structure = new UnloadedStructure(newMonoBehaviour, unloadedStructure.AssemblyManager, unloadedStructure.StructureData, unloadedStructure.HasLeadingManagedReferenceRegistry);
				}
				else
				{
					newMonoBehaviour.Structure = monoBehaviour.Structure;
				}
			}
			else if (original is IGameObject gameObject)
			{
				IGameObject newGameObject = (IGameObject)replacement;
				if (newGameObject.Components.Count > 0 && newGameObject.Components[0].Has_ClassID() && !gameObject.Components[0].Has_ClassID())
				{
					foreach (IComponentPair pair in newGameObject.Components)
					{
						if (pair.Component.TryGetAsset(newGameObject.Collection, out IComponent? component))
						{
							pair.ClassID = component.ClassID;
						}
						else
						{
							pair.ClassID = (int)ClassIDType.Component;
						}
					}
				}
			}
			else if (original is IMesh mesh)
			{
				IMesh newMesh = (IMesh)replacement;
				Debug.Assert(mesh.Collection == newMesh.Collection);

				// Vertex data
				bool hasStreamedVertexData = mesh.Has_StreamData()
					&& mesh.VertexData.IsSet(mesh.StreamData)
					&& mesh.StreamData.Size <= Array.MaxLength
					&& mesh.StreamData.CheckIntegrity(mesh.Collection);
				bool requiresVertexDataMigration = targetVersion.LessThan(2018, 2) || mesh.Collection.Version.LessThan(2018, 2);
				bool hasOversizedStreamedVertexData = mesh.Has_StreamData()
					&& mesh.VertexData.IsSet(mesh.StreamData)
					&& mesh.StreamData.Size > Array.MaxLength;
				if (requiresVertexDataMigration && hasOversizedStreamedVertexData)
				{
					Logger.Warning(LogCategory.Import, $"Could not migrate streamed vertex data for mesh '{mesh.Name}' because its payload exceeds the current array limit.");
					return false;
				}
				if ((mesh.VertexData.Data.Length > 0 || hasStreamedVertexData) && requiresVertexDataMigration)
				{
					// CopyValues has already copied the source data and stream reference. Keep those
					// original fields if malformed vertex metadata prevents a safe conversion.
					if (TryCreateConvertedVertexData(mesh, newMesh, targetVersion, out MeshData meshData, out VertexDataBlob newBlob))
					{
						IVertexData vertexData = newMesh.VertexData;
						vertexData.Data = newBlob.Data;
						vertexData.VertexCount = (uint)newBlob.VertexCount;
						if (vertexData.Has_Channels())
						{
							vertexData.Channels.Clear();
							foreach (ChannelInfo channel in newBlob.Channels)
							{
								vertexData.Channels.AddNew().CopyValues(channel);
							}
						}
						vertexData.SetStreams(newBlob.Streams);

						if (newMesh.Has_MeshMetrics_0_() && !mesh.Has_MeshMetrics_0_())
						{
							newMesh.MeshMetrics_0_ = meshData.CalculateMeshMetric(0);
							newMesh.MeshMetrics_1_ = meshData.CalculateMeshMetric(1);
						}
						if (newMesh.Has_StreamData())
						{
							newMesh.StreamData.ClearValues();
						}
					}
					else
					{
						return false;
					}
				}

				// Compressed mesh data
				{
					ICompressedMesh originalCompressedMesh = mesh.CompressedMesh;
					ICompressedMesh newCompressedMesh = newMesh.CompressedMesh;

					if (originalCompressedMesh.Has_Colors() && newCompressedMesh.Has_FloatColors())
					{
						newCompressedMesh.SetFloatColors(originalCompressedMesh.GetFloatColors());
					}
					else if (originalCompressedMesh.Has_FloatColors() && newCompressedMesh.Has_Colors())
					{
						newCompressedMesh.SetFloatColors(originalCompressedMesh.GetFloatColors());
					}
				}

				// Todo: handle other fields
				newMesh.SetMeshOptimizationFlags(mesh.GetMeshOptimizationFlags());
				newMesh.VertexData.CurrentChannels = mesh.VertexData.CurrentChannels;
			}
			else if (original is ITexture2D texture)
			{
				ITexture2D newTexture = (ITexture2D)replacement;
				if (texture.TextureSettings_C28.Has_WrapMode())
				{
					int wrapMode = texture.TextureSettings_C28.WrapMode;
					if (newTexture.TextureSettings_C28.Has_WrapU())
					{
						newTexture.TextureSettings_C28.WrapU = wrapMode;
					}
					if (newTexture.TextureSettings_C28.Has_WrapV())
					{
						newTexture.TextureSettings_C28.WrapV = wrapMode;
					}
					if (newTexture.TextureSettings_C28.Has_WrapW())
					{
						newTexture.TextureSettings_C28.WrapW = wrapMode;
					}
				}
				else if (newTexture.TextureSettings_C28.Has_WrapMode() && texture.TextureSettings_C28.Has_WrapU())
				{
					newTexture.TextureSettings_C28.WrapMode = texture.TextureSettings_C28.WrapU;
				}

				if (newTexture.Has_CompleteImageSize_C28_UInt32() && texture.Has_CompleteImageSize_C28_Int32() && texture.CompleteImageSize_C28_Int32 > 0)
				{
					newTexture.CompleteImageSize_C28_UInt32 = (uint)texture.CompleteImageSize_C28_Int32;
				}
				else if (newTexture.Has_CompleteImageSize_C28_Int32() && texture.Has_CompleteImageSize_C28_UInt32() && texture.CompleteImageSize_C28_UInt32 <= int.MaxValue)
				{
					newTexture.CompleteImageSize_C28_Int32 = (int)texture.CompleteImageSize_C28_UInt32;
				}

				if (newTexture.Has_MipMap_C28() && texture.Has_MipCount_C28())
				{
					newTexture.MipMap_C28 = texture.MipCount_C28 > 1;
				}
				else if (newTexture.Has_MipCount_C28() && texture.Has_MipMap_C28())
				{
					if (texture.MipMap_C28)
					{
						// Calculate mip count from max dimension
						int size = int.Max(texture.Width_C28, texture.Height_C28);
						int mipCount = 1;
						while (size > 1)
						{
							mipCount++;
							size >>= 1;
						}
						newTexture.MipCount_C28 = mipCount;
					}
					else
					{
						newTexture.MipCount_C28 = 1;
					}
				}
			}
			return true;
		}

		private static bool TryCreateConvertedVertexData(IMesh mesh, IMesh newMesh, UnityVersion targetVersion, out MeshData meshData, out VertexDataBlob newBlob)
		{
			try
			{
				meshData = VertexDataBlob.Create(mesh).ToMeshData();
				if (meshData.Vertices.Length == 0)
				{
					newBlob = default;
					return false;
				}

				if (mesh.Has_Skin() && !newMesh.Has_Skin())
				{
					meshData = meshData with { Skin = mesh.Skin.Select(b => b.ToCommonClass()).ToArray() };
				}
				newBlob = VertexDataBlob.Create(meshData, targetVersion, newMesh.Collection.EndianType);
				return true;
			}
			catch (ArgumentException exception)
			{
				return PreserveOriginalVertexData(mesh, exception, out meshData, out newBlob);
			}
			catch (IndexOutOfRangeException exception)
			{
				return PreserveOriginalVertexData(mesh, exception, out meshData, out newBlob);
			}
			catch (OverflowException exception)
			{
				return PreserveOriginalVertexData(mesh, exception, out meshData, out newBlob);
			}
			catch (InvalidDataException exception)
			{
				return PreserveOriginalVertexData(mesh, exception, out meshData, out newBlob);
			}
			catch (EndOfStreamException exception)
			{
				return PreserveOriginalVertexData(mesh, exception, out meshData, out newBlob);
			}
			catch (NotSupportedException exception)
			{
				return PreserveOriginalVertexData(mesh, exception, out meshData, out newBlob);
			}
		}

		private static bool PreserveOriginalVertexData(IMesh mesh, Exception exception, out MeshData meshData, out VertexDataBlob newBlob)
		{
			meshData = MeshData.Empty;
			newBlob = default;
			Logger.Warning(LogCategory.Import, $"Could not convert vertex data for mesh '{mesh.Name}'. The original vertex data and stream reference were preserved. Reason: {exception.Message}");
			return false;
		}

		// We use an unsafe accessor to avoid the need for public access to the property backing field.
		[UnsafeAccessor(UnsafeAccessorKind.Field, Name = $"<{nameof(AssetCollection.Version)}>k__BackingField")]
		private static extern ref UnityVersion Version(AssetCollection collection);
	}
}
