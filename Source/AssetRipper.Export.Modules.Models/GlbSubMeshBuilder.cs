using AssetRipper.Numerics;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.SubMesh;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Transforms;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace AssetRipper.Export.Modules.Models;

internal static class GlbSubMeshBuilder
{
	public static IMeshBuilder<MaterialBuilder> BuildSubMeshes(ArraySegment<ValueTuple<ISubMesh, MaterialBuilder>> subMeshes, bool is16BitIndices, MeshData meshData, Transformation transform, Transformation inverseTransform)
	{
		return BuildSubMeshes(subMeshes, is16BitIndices, meshData, transform, inverseTransform, int.MaxValue);
	}

	internal static IMeshBuilder<MaterialBuilder> BuildSubMeshes(ArraySegment<ValueTuple<ISubMesh, MaterialBuilder>> subMeshes, bool is16BitIndices, MeshData meshData, Transformation transform, Transformation inverseTransform, int skinJointCount)
	{
		BuildSubMeshParameters parameters = new BuildSubMeshParameters(subMeshes, is16BitIndices, meshData, transform, inverseTransform, skinJointCount);
		Dictionary<uint, BlendShapeVertexDelta>[]? blendShapeLookups = MakeBlendShapeLookups(meshData.BlendShapes);
		switch (meshData.GetMeshType())
		{
			case GlbMeshType.Position | GlbMeshType.Empty | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexEmpty, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Empty | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexEmpty, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Empty | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexEmpty, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Texture1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexTexture1, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Texture1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexTexture1, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Texture1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexTexture1, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Texture2 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexTexture2, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Texture2 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexTexture2, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Texture2 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexTexture2, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Color1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexColor1, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Color1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Color1Texture1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexColor1Texture1, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Color1Texture1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1Texture1, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1Texture1 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1Texture1, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Color1Texture2 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexColor1Texture2, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Color1Texture2 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1Texture2, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1Texture2 | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1Texture2, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.TextureN | GlbMeshType.Empty:
			case GlbMeshType.Position | GlbMeshType.Color1TextureN | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPosition, VertexColor1Texture8, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.TextureN | GlbMeshType.Empty:
			case GlbMeshType.PositionNormal | GlbMeshType.Color1TextureN | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1Texture8, VertexEmpty>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.TextureN | GlbMeshType.Empty:
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1TextureN | GlbMeshType.Empty:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1Texture8, VertexEmpty>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Empty | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexEmpty, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Empty | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexEmpty, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Empty | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexEmpty, VertexJoints4>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Texture1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexTexture1, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Texture1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexTexture1, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Texture1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexTexture1, VertexJoints4>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Texture2 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexTexture2, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Texture2 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexTexture2, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Texture2 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexTexture2, VertexJoints4>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Color1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexColor1, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Color1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1, VertexJoints4>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Color1Texture1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexColor1Texture1, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Color1Texture1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1Texture1, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1Texture1 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1Texture1, VertexJoints4>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.Color1Texture2 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexColor1Texture2, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.Color1Texture2 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1Texture2, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1Texture2 | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1Texture2, VertexJoints4>(parameters, blendShapeLookups);

			case GlbMeshType.Position | GlbMeshType.TextureN | GlbMeshType.Joints4:
			case GlbMeshType.Position | GlbMeshType.Color1TextureN | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPosition, VertexColor1Texture8, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormal | GlbMeshType.TextureN | GlbMeshType.Joints4:
			case GlbMeshType.PositionNormal | GlbMeshType.Color1TextureN | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormal, VertexColor1Texture8, VertexJoints4>(parameters, blendShapeLookups);
			case GlbMeshType.PositionNormalTangent | GlbMeshType.TextureN | GlbMeshType.Joints4:
			case GlbMeshType.PositionNormalTangent | GlbMeshType.Color1TextureN | GlbMeshType.Joints4:
				return BuildSubMeshes<VertexPositionNormalTangent, VertexColor1Texture8, VertexJoints4>(parameters, blendShapeLookups);

			default:
				throw new ArgumentOutOfRangeException(nameof(meshData), meshData.GetMeshType(), "Mesh type not supported.");
		}
	}

	private static Dictionary<uint, BlendShapeVertexDelta>[]? MakeBlendShapeLookups(BlendShapeFrame[]? blendShapes)
	{
		if (blendShapes is null || blendShapes.Length == 0)
		{
			return null;
		}

		Dictionary<uint, BlendShapeVertexDelta>[] lookups = new Dictionary<uint, BlendShapeVertexDelta>[blendShapes.Length];
		for (int i = 0; i < blendShapes.Length; i++)
		{
			BlendShapeVertexDelta[] vertices = blendShapes[i].Vertices;
			Dictionary<uint, BlendShapeVertexDelta> lookup = new(vertices.Length);
			foreach (BlendShapeVertexDelta vertex in vertices)
			{
				// The previous linear search returned the first matching entry.
				lookup.TryAdd(vertex.Index, vertex);
			}
			lookups[i] = lookup;
		}
		return lookups;
	}

	private static MeshBuilder<TvG, TvM, TvS> BuildSubMeshes<TvG, TvM, TvS>(BuildSubMeshParameters parameters, Dictionary<uint, BlendShapeVertexDelta>[]? blendShapeLookups)
		where TvG : unmanaged, IVertexGeometry
		where TvM : unmanaged, IVertexMaterial
		where TvS : unmanaged, IVertexSkinning
	{
		Transformation positionTransform = parameters.Transform;
		Transformation tangentTransform = positionTransform.RemoveTranslation();
		Transformation normalTransform = parameters.InverseTransform.Transpose();
		float transformHandedness = positionTransform.Matrix.GetDeterminant() < 0 ? -1 : 1;
		MeshBuilder<TvG, TvM, TvS> meshBuilder = VertexBuilder<TvG, TvM, TvS>.CreateCompatibleMesh();
		if (parameters.MeshData.BlendShapes is { Length: > 0 } blendShapes)
		{
			// glTF 2.0 has no core morph-target name field. Preserve names in
			// mesh.extras.targetNames, aligned with the morph target indices.
			JsonArray targetNames = [];
			JsonArray targetFrameWeights = [];
			foreach (BlendShapeFrame frame in blendShapes)
			{
				((IList<JsonNode?>)targetNames).Add(JsonValue.Create(frame.Name));
				((IList<JsonNode?>)targetFrameWeights).Add(JsonValue.Create(frame.Weight));
			}
			meshBuilder.Extras = new JsonObject
			{
				["targetNames"] = targetNames,
				// Unity fullWeights are interpolation-frame thresholds, not initial glTF weights.
				["assetRipperTargetFrameWeights"] = targetFrameWeights,
			};
			for (int i = 0; i < blendShapes.Length; i++)
			{
				meshBuilder.UseMorphTarget(i);
			}
		}

		for (int i = 0; i < parameters.SubMeshes.Count; i++)
		{
			(ISubMesh subMesh, MaterialBuilder material) = parameters.SubMeshes[i];
			BuildSubMesh(meshBuilder, subMesh, material, parameters.Is16BitIndices, parameters.MeshData, positionTransform, tangentTransform, normalTransform, transformHandedness, parameters.SkinJointCount, blendShapeLookups);
		}

		return meshBuilder;
	}

	private static void BuildSubMesh<TvG, TvM, TvS>(
		MeshBuilder<TvG, TvM, TvS> meshBuilder,
		ISubMesh subMesh,
		MaterialBuilder material,
		bool is16BitIndices,
		MeshData meshData,
		Transformation positionTransform,
		Transformation tangentTransform,
		Transformation normalTransform,
		float transformHandedness,
		int skinJointCount,
		Dictionary<uint, BlendShapeVertexDelta>[]? blendShapeLookups)
		where TvG : unmanaged, IVertexGeometry
		where TvM : unmanaged, IVertexMaterial
		where TvS : unmanaged, IVertexSkinning
	{
		uint firstIndex = subMesh.GetFirstIndex(is16BitIndices);

		uint indexCount = subMesh.IndexCount;
		MeshTopology topology = subMesh.GetTopology();
		if (!HasValidIndexRange(subMesh, firstIndex, indexCount, is16BitIndices, meshData)
			|| !HasCompletePrimitiveIndices(topology, indexCount))
		{
			return;
		}
		uint baseVertex = subMesh.BaseVertex;
		MaterialVertexSource materialSource = new(meshData);
		VertexBuilder<TvG, TvM, TvS> GetSubMeshVertex(uint index) => GetVertex<TvG, TvM, TvS>(
			meshData,
			checked(index + baseVertex),
			in materialSource,
			positionTransform,
			normalTransform,
			tangentTransform,
			transformHandedness,
			skinJointCount);

		int primitiveVertexCount = topology switch
		{
			MeshTopology.Lines or MeshTopology.LineStrip => 2,
			MeshTopology.Points => 1,
			_ => 3
		};
		PrimitiveBuilder<MaterialBuilder, TvG, TvM, TvS> primitiveBuilder = meshBuilder.UsePrimitive(material, primitiveVertexCount);
		IPrimitiveBuilder morphPrimitiveBuilder = primitiveBuilder;

		// Unity-to-glTF conversion reflects one axis. Triangle winding below accounts for
		// the handedness of any additional transform baked into the vertex positions.
		switch (topology)
		{
			case MeshTopology.Triangles:
				{
					for (int i = 0; i < indexCount; i += 3)
					{
						uint first = meshData.ProcessedIndexBuffer[firstIndex + i];
						uint second = meshData.ProcessedIndexBuffer[firstIndex + i + 1];
						uint third = meshData.ProcessedIndexBuffer[firstIndex + i + 2];
						uint sourceA = transformHandedness < 0 ? first : third;
						uint sourceB = second;
						uint sourceC = transformHandedness < 0 ? third : first;
						(int A, int B, int C) indices = primitiveBuilder.AddTriangle(
							GetSubMeshVertex(sourceA),
							GetSubMeshVertex(sourceB),
							GetSubMeshVertex(sourceC));
						ApplyMorphTargets(morphPrimitiveBuilder, [indices.A, indices.B, indices.C], [sourceA, sourceB, sourceC], baseVertex, blendShapeLookups, tangentTransform, normalTransform);
					}
				}
				break;

			case MeshTopology.TriangleStrip:
				{
					// de-stripify :
					for (uint i = 0; i < indexCount && indexCount - i > 2; i++)
					{
						uint a = meshData.ProcessedIndexBuffer[firstIndex + i + 2];
						uint b = meshData.ProcessedIndexBuffer[firstIndex + i + 1];
						uint c = meshData.ProcessedIndexBuffer[firstIndex + i];

						// skip degenerates
						if (a == b || a == c || b == c)
						{
							continue;
						}

						// Unity-to-glTF conversion reflects one axis. Reverse the strip's source
						// winding only when the baked mesh transform preserves handedness.
						bool reverseWinding = transformHandedness > 0;
						uint sourceA;
						uint sourceB;
						uint sourceC;
						if ((i & 1) == 0)
						{
							sourceA = reverseWinding ? a : c;
							sourceB = b;
							sourceC = reverseWinding ? c : a;
						}
						else
						{
							// Unity alternates the winding of each triangle in a strip.
							// Apply the coordinate/transform reflection after that alternation.
							sourceA = reverseWinding ? a : b;
							sourceB = c;
							sourceC = reverseWinding ? b : a;
						}
						(int A, int B, int C) indices = primitiveBuilder.AddTriangle(
							GetSubMeshVertex(sourceA),
							GetSubMeshVertex(sourceB),
							GetSubMeshVertex(sourceC));
						ApplyMorphTargets(morphPrimitiveBuilder, [indices.A, indices.B, indices.C], [sourceA, sourceB, sourceC], baseVertex, blendShapeLookups, tangentTransform, normalTransform);
					}
				}
				break;

			case MeshTopology.Quads:
				{
					for (int q = 0; q < indexCount; q += 4)
					{
						uint first = meshData.ProcessedIndexBuffer[firstIndex + q];
						uint second = meshData.ProcessedIndexBuffer[firstIndex + q + 1];
						uint third = meshData.ProcessedIndexBuffer[firstIndex + q + 2];
						uint fourth = meshData.ProcessedIndexBuffer[firstIndex + q + 3];
						uint sourceA = transformHandedness < 0 ? first : fourth;
						uint sourceB = transformHandedness < 0 ? second : third;
						uint sourceC = transformHandedness < 0 ? third : second;
						uint sourceD = transformHandedness < 0 ? fourth : first;
						(int A, int B, int C, int D) indices = primitiveBuilder.AddQuadrangle(
							GetSubMeshVertex(sourceA),
							GetSubMeshVertex(sourceB),
							GetSubMeshVertex(sourceC),
							GetSubMeshVertex(sourceD));
						ApplyMorphTargets(morphPrimitiveBuilder, [indices.A, indices.B, indices.C, indices.D], [sourceA, sourceB, sourceC, sourceD], baseVertex, blendShapeLookups, tangentTransform, normalTransform);
					}
				}
				break;

			case MeshTopology.Lines:
				{
					for (int l = 0; l < indexCount; l += 2)
					{
						uint sourceA = meshData.ProcessedIndexBuffer[firstIndex + l + 1];
						uint sourceB = meshData.ProcessedIndexBuffer[firstIndex + l];
						(int A, int B) indices = primitiveBuilder.AddLine(
							GetSubMeshVertex(sourceA),
							GetSubMeshVertex(sourceB));
						ApplyMorphTargets(morphPrimitiveBuilder, [indices.A, indices.B], [sourceA, sourceB], baseVertex, blendShapeLookups, tangentTransform, normalTransform);
						//The vertex order is currently flipped because triangle and quad vertices need their order flipped, but is that still true for lines?
					}
				}
				break;

			case MeshTopology.LineStrip:
				//First two indices form a line, and then each new index connects a new vertex to the existing line strip.
				//https://docs.unity3d.com/ScriptReference/MeshTopology.LineStrip.html
				if (indexCount > 1)
				{
					uint previousSource = meshData.ProcessedIndexBuffer[firstIndex];
					VertexBuilder<TvG, TvM, TvS> previousVertex = GetSubMeshVertex(previousSource);
					for (int l = 1; l < indexCount; l++)
					{
						uint currentSource = meshData.ProcessedIndexBuffer[firstIndex + l];
						VertexBuilder<TvG, TvM, TvS> currentVertex = GetSubMeshVertex(currentSource);
						(int A, int B) indices = primitiveBuilder.AddLine(currentVertex, previousVertex);
						ApplyMorphTargets(morphPrimitiveBuilder, [indices.A, indices.B], [currentSource, previousSource], baseVertex, blendShapeLookups, tangentTransform, normalTransform);
						//The vertex order is currently flipped because triangle and quad vertices need their order flipped, but is that still true for lines?
						previousVertex = currentVertex;
						previousSource = currentSource;
					}
				}
				break;

			case MeshTopology.Points:
				{
					for (int p = 0; p < indexCount; p++)
					{
						uint source = meshData.ProcessedIndexBuffer[firstIndex + p];
						int index = primitiveBuilder.AddPoint(GetSubMeshVertex(source));
						ApplyMorphTargets(morphPrimitiveBuilder, [index], [source], baseVertex, blendShapeLookups, tangentTransform, normalTransform);
					}
				}
				break;
		}
	}

	private static void ApplyMorphTargets(
		IPrimitiveBuilder primitiveBuilder,
		ReadOnlySpan<int> primitiveIndices,
		ReadOnlySpan<uint> sourceIndices,
		uint baseVertex,
		Dictionary<uint, BlendShapeVertexDelta>[]? blendShapeLookups,
		Transformation tangentTransform,
		Transformation normalTransform)
	{
		if (blendShapeLookups is null || primitiveIndices.Length != sourceIndices.Length)
		{
			return;
		}

		for (int targetIndex = 0; targetIndex < blendShapeLookups.Length; targetIndex++)
		{
			Dictionary<uint, BlendShapeVertexDelta> lookup = blendShapeLookups[targetIndex];
			for (int i = 0; i < primitiveIndices.Length; i++)
			{
				// Submesh indices are relative to BaseVertex, while Unity blend-shape
				// entries address the complete mesh vertex buffer.
				if (!lookup.TryGetValue(sourceIndices[i] + baseVertex, out BlendShapeVertexDelta delta))
				{
					continue;
				}

				Vector3 position = ReplaceNonFiniteComponents(GlbCoordinateConversion.ToGltfVector3Convert(delta.Vertex * tangentTransform), Vector3.Zero);
				Vector3 normal = ReplaceNonFiniteComponents(GlbCoordinateConversion.ToGltfVector3Convert(delta.Normal * normalTransform), Vector3.Zero);
				Vector3 tangent = ReplaceNonFiniteComponents(GlbCoordinateConversion.ToGltfVector3Convert(delta.Tangent * tangentTransform), Vector3.Zero);
				primitiveBuilder.SetVertexDelta(
					targetIndex,
					primitiveIndices[i],
					new VertexGeometryDelta(position, normal, tangent),
					default);
			}
		}
	}

	private static bool HasValidIndexRange(ISubMesh subMesh, uint firstIndex, uint indexCount, bool is16BitIndices, MeshData meshData)
	{
		uint bytesPerIndex = is16BitIndices ? 2u : 4u;
		if (subMesh.FirstByte % bytesPerIndex != 0)
		{
			return false;
		}

		uint indexBufferLength = (uint)meshData.ProcessedIndexBuffer.Length;
		uint vertexCount = (uint)meshData.Vertices.Length;
		if (firstIndex > indexBufferLength || indexCount > indexBufferLength - firstIndex)
		{
			return false;
		}

		for (uint i = 0; i < indexCount; i++)
		{
			uint index = meshData.ProcessedIndexBuffer[firstIndex + i];
			if (index > uint.MaxValue - subMesh.BaseVertex || index + subMesh.BaseVertex >= vertexCount)
			{
				return false;
			}
		}

		return true;
	}

	private static bool HasCompletePrimitiveIndices(MeshTopology topology, uint indexCount)
	{
		return topology switch
		{
			MeshTopology.Triangles => indexCount % 3 == 0,
			MeshTopology.Quads => indexCount % 4 == 0,
			MeshTopology.Lines => indexCount % 2 == 0,
			_ => true,
		};
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
	private static VertexBuilder<TvG, TvM, TvS> GetVertex<TvG, TvM, TvS>(MeshData meshData, uint index,
		in MaterialVertexSource materialSource, Transformation positionTransform, Transformation normalTransform, Transformation tangentTransform, float transformHandedness, int skinJointCount)
		where TvG : unmanaged, IVertexGeometry
		where TvM : unmanaged, IVertexMaterial
		where TvS : unmanaged, IVertexSkinning
	{
		TvG geometry = GetGeometry<TvG>(meshData, index, positionTransform, normalTransform, tangentTransform, transformHandedness);
		TvM material = GetMaterial<TvM>(in materialSource, index);
		TvS skin = GetSkin<TvS>(meshData, index, skinJointCount);
		return new VertexBuilder<TvG, TvM, TvS>(geometry, material, skin);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
	private static TvG GetGeometry<TvG>(MeshData meshData, uint index, Transformation positionTransform, Transformation normalTransform, Transformation tangentTransform, float transformHandedness)
		where TvG : unmanaged, IVertexGeometry
	{
		Vector3 position = ReplaceNonFiniteComponents(
			GlbCoordinateConversion.ToGltfVector3Convert(meshData.TryGetVertexAtIndex(index) * positionTransform), Vector3.Zero);
		if (typeof(TvG) == typeof(VertexPosition))
		{
			return Cast<VertexPosition, TvG>(new VertexPosition(position));
		}
		else if (typeof(TvG) == typeof(VertexPositionNormal))
		{
			Vector3 normal = NormalizeOrFallback(
				GlbCoordinateConversion.ToGltfVector3Convert(meshData.TryGetNormalAtIndex(index) * normalTransform), Vector3.UnitY);
			return Cast<VertexPositionNormal, TvG>(new VertexPositionNormal(position, normal));
		}
		else if (typeof(TvG) == typeof(VertexPositionNormalTangent))
		{
			Vector3 normal = NormalizeOrFallback(
				GlbCoordinateConversion.ToGltfVector3Convert(meshData.TryGetNormalAtIndex(index) * normalTransform), Vector3.UnitY);
			Vector4 originalTangent = meshData.TryGetTangentAtIndex(index);
			Vector3 transformedTangent = GlbCoordinateConversion.ToGltfVector3Convert(originalTangent.AsVector3() * tangentTransform);
			transformedTangent = NormalizeOrFallback(transformedTangent, CreateOrthogonalTangent(normal));
			// Tangent handedness changes under a reflection. The final Unity-to-glTF conversion
			// already accounts for the handedness flip of the coordinate-system conversion, so
			// also account for reflections in the mesh transform before applying that conversion.
			float handedness = float.IsFinite(originalTangent.W) && originalTangent.W < 0 ? -1 : 1;
			float transformSign = float.IsFinite(transformHandedness) && transformHandedness < 0 ? -1 : 1;
			Vector4 tangent = new(transformedTangent, -handedness * transformSign);
			return Cast<VertexPositionNormalTangent, TvG>(new VertexPositionNormalTangent(position, normal, tangent));
		}
		else
		{
			return default;
		}
	}

	private static Vector3 NormalizeOrFallback(Vector3 value, Vector3 fallback)
	{
		float lengthSquared = value.LengthSquared();
		if (!float.IsFinite(lengthSquared) || lengthSquared <= 1e-20f)
		{
			return fallback;
		}

		Vector3 normalized = value / MathF.Sqrt(lengthSquared);
		return float.IsFinite(normalized.X) && float.IsFinite(normalized.Y) && float.IsFinite(normalized.Z)
			? normalized
			: fallback;
	}

	private static Vector3 CreateOrthogonalTangent(Vector3 normal)
	{
		Vector3 reference = MathF.Abs(normal.X) <= MathF.Abs(normal.Y) && MathF.Abs(normal.X) <= MathF.Abs(normal.Z)
			? Vector3.UnitX
			: MathF.Abs(normal.Y) <= MathF.Abs(normal.Z) ? Vector3.UnitY : Vector3.UnitZ;
		return NormalizeOrFallback(Vector3.Cross(normal, reference), Vector3.UnitX);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
	private static TvM GetMaterial<TvM>(in MaterialVertexSource materialSource, uint index) where TvM : unmanaged, IVertexMaterial
	{
		if (typeof(TvM) == typeof(VertexTexture1))
		{
			return Cast<VertexTexture1, TvM>(new VertexTexture1(GetTextureCoordinateAtIndex(materialSource.UV0, index)));
		}
		else if (typeof(TvM) == typeof(VertexTexture2))
		{
			return Cast<VertexTexture2, TvM>(new VertexTexture2(
				GetTextureCoordinateAtIndex(materialSource.UV0, index),
				GetTextureCoordinateAtIndex(materialSource.UV1, index)));
		}
		else if (typeof(TvM) == typeof(VertexColor1Texture1))
		{
			return Cast<VertexColor1Texture1, TvM>(new VertexColor1Texture1(
				GetColorAtIndex(materialSource.Colors, index),
				GetTextureCoordinateAtIndex(materialSource.UV0, index)));
		}
		else if (typeof(TvM) == typeof(VertexColor1Texture2))
		{
			return Cast<VertexColor1Texture2, TvM>(new VertexColor1Texture2(
				GetColorAtIndex(materialSource.Colors, index),
				GetTextureCoordinateAtIndex(materialSource.UV0, index),
				GetTextureCoordinateAtIndex(materialSource.UV1, index)));
		}
		else if (typeof(TvM) == typeof(VertexColor1Texture8))
		{
			VertexColor1Texture8 result = new()
			{
				Color = GetColorAtIndex(materialSource.Colors, index),
				TexCoord0 = GetTextureCoordinateAtIndex(materialSource.UV0, index),
				TexCoord1 = GetTextureCoordinateAtIndex(materialSource.UV1, index),
				TexCoord2 = GetTextureCoordinateAtIndex(materialSource.UV2, index),
				TexCoord3 = GetTextureCoordinateAtIndex(materialSource.UV3, index),
				TexCoord4 = GetTextureCoordinateAtIndex(materialSource.UV4, index),
				TexCoord5 = GetTextureCoordinateAtIndex(materialSource.UV5, index),
				TexCoord6 = GetTextureCoordinateAtIndex(materialSource.UV6, index),
				TexCoord7 = GetTextureCoordinateAtIndex(materialSource.UV7, index),
			};
			return Cast<VertexColor1Texture8, TvM>(result);
		}
		else
		{
			return default;
		}
	}

	private static Vector4 GetColorAtIndex(ColorFloat[]? colors, uint index)
	{
		Vector4 color = colors is not null ? colors[index].Vector : Vector4.One;
		return ReplaceNonFiniteComponents(color, Vector4.One);
	}

	private static Vector2 GetTextureCoordinateAtIndex(Vector2[]? uv, uint index)
	{
		if (uv is null)
		{
			// Match MeshData's Unity-to-glTF UV conversion for a missing zero-valued coordinate.
			return Vector2.UnitY;
		}

		Vector2 coordinate = uv[index];
		if (!float.IsFinite(coordinate.X) || !float.IsFinite(coordinate.Y))
		{
			return Vector2.UnitY;
		}
		return new Vector2(coordinate.X, 1 - coordinate.Y);
	}

	private readonly struct MaterialVertexSource
	{
		public MaterialVertexSource(MeshData meshData)
		{
			int vertexCount = meshData.Vertices.Length;
			Colors = meshData.Colors is { } colors && colors.Length == vertexCount ? colors : null;
			UV0 = GetValidChannel(meshData.UV0, vertexCount);
			UV1 = GetValidChannel(meshData.UV1, vertexCount);
			UV2 = GetValidChannel(meshData.UV2, vertexCount);
			UV3 = GetValidChannel(meshData.UV3, vertexCount);
			UV4 = GetValidChannel(meshData.UV4, vertexCount);
			UV5 = GetValidChannel(meshData.UV5, vertexCount);
			UV6 = GetValidChannel(meshData.UV6, vertexCount);
			UV7 = GetValidChannel(meshData.UV7, vertexCount);
		}

		public ColorFloat[]? Colors { get; }
		public Vector2[]? UV0 { get; }
		public Vector2[]? UV1 { get; }
		public Vector2[]? UV2 { get; }
		public Vector2[]? UV3 { get; }
		public Vector2[]? UV4 { get; }
		public Vector2[]? UV5 { get; }
		public Vector2[]? UV6 { get; }
		public Vector2[]? UV7 { get; }

		private static Vector2[]? GetValidChannel(Vector2[]? channel, int vertexCount) =>
			channel is not null && channel.Length == vertexCount ? channel : null;
	}

	private static Vector3 ReplaceNonFiniteComponents(Vector3 value, Vector3 fallback) => new(
		float.IsFinite(value.X) ? value.X : fallback.X,
		float.IsFinite(value.Y) ? value.Y : fallback.Y,
		float.IsFinite(value.Z) ? value.Z : fallback.Z);

	private static Vector4 ReplaceNonFiniteComponents(Vector4 value, Vector4 fallback) => new(
		float.IsFinite(value.X) ? value.X : fallback.X,
		float.IsFinite(value.Y) ? value.Y : fallback.Y,
		float.IsFinite(value.Z) ? value.Z : fallback.Z,
		float.IsFinite(value.W) ? value.W : fallback.W);

	[MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
	private static TvS GetSkin<TvS>(MeshData meshData, uint index, int skinJointCount) where TvS : unmanaged, IVertexSkinning
	{
		if (typeof(TvS) == typeof(VertexJoints4))
		{
			// Read the original influences so malformed values cannot corrupt the valid
			// weights before this export-specific validation and normalization.
			BoneWeight4 skin = meshData.Skin![index];
			Vector4 indices = new(skin.Index0, skin.Index1, skin.Index2, skin.Index3);
			Vector4 weights = new(skin.Weight0, skin.Weight1, skin.Weight2, skin.Weight3);
			SanitizeSkinInfluences(ref indices, ref weights, skinJointCount);
			SparseWeight8 sparseWeight = SparseWeight8.Create(indices, weights);
			return Cast<VertexJoints4, TvS>(new(sparseWeight));
		}
		else
		{
			return default;
		}
	}

	private static void SanitizeSkinInfluences(ref Vector4 indices, ref Vector4 weights, int skinJointCount)
	{
		float maximumWeight = 0;
		for (int i = 0; i < 4; i++)
		{
			float weight = weights[i];
			float joint = indices[i];
			if (skinJointCount <= 0 || !float.IsFinite(weight) || weight <= 0 || !float.IsFinite(joint)
				|| joint < 0 || joint >= skinJointCount || joint != MathF.Truncate(joint))
			{
				SetComponent(ref weights, i, 0);
				SetComponent(ref indices, i, 0);
			}
			else
			{
				maximumWeight = Math.Max(maximumWeight, weight);
			}
		}

		if (maximumWeight <= 0)
		{
			indices = Vector4.Zero;
			weights = new Vector4(1, 0, 0, 0);
			return;
		}

		// Scaling first keeps both large and subnormal finite input weights from
		// overflowing or underflowing while preserving their relative influence.
		weights /= maximumWeight;
		float totalWeight = weights.X + weights.Y + weights.Z + weights.W;
		weights /= totalWeight;
	}

	private static void SetComponent(ref Vector4 vector, int index, float value)
	{
		switch (index)
		{
			case 0: vector.X = value; break;
			case 1: vector.Y = value; break;
			case 2: vector.Z = value; break;
			case 3: vector.W = value; break;
			default: throw new ArgumentOutOfRangeException(nameof(index));
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
	private static TTo Cast<TFrom, TTo>(TFrom value) where TFrom : unmanaged where TTo : unmanaged
	{
		//Protect against accidental misuse
		//Branches will get optimized away by JIT
		if (typeof(TFrom) == typeof(TTo))
		{
			return Unsafe.As<TFrom, TTo>(ref value);
		}
		else
		{
#if DEBUG
			throw new InvalidCastException();
#else
			return default;
#endif
		}
	}

	private readonly record struct BuildSubMeshParameters(
		ArraySegment<ValueTuple<ISubMesh, MaterialBuilder>> SubMeshes,
		bool Is16BitIndices,
		MeshData MeshData,
		Transformation Transform,
		Transformation InverseTransform,
		int SkinJointCount)
	{
	}
}
