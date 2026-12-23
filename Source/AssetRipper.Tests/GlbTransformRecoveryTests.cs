using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Numerics;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.SubMesh;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using SharpGLTF.Transforms;
using System.Numerics;
using System.Reflection;

namespace AssetRipper.Tests;

internal sealed class GlbTransformRecoveryTests
{
	[Test]
	[Arguments(1f, -1f)]
	[Arguments(-1f, 1f)]
	public async Task MeshTransformPreservesTangentFrameHandedness(float xScale, float expectedHandedness)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMesh mesh = collection.CreateMesh();
		ISubMesh subMesh = mesh.SubMeshes.AddNew();
		new SubMeshData(0, 0, 0, 3, 1, 3, MeshTopology.Triangles, default).CopyTo(subMesh, IndexFormat.UInt16);
		MeshData meshData = CreateTangentTriangle();

		Transformation transform = new(Matrix4x4.CreateScale(xScale, 1, 1));
		SceneBuilder scene = BuildSubMesh(meshData, subMesh, transform, transform.Invert());
		Vector4 tangent = scene.Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => GetTangent(vertex.GetGeometry()))
			.First();

		await Assert.That(tangent.W).IsEqualTo(expectedHandedness);
	}

	[Test]
	[Arguments(1f)]
	[Arguments(-1f)]
	public async Task TriangleStripAndQuadFaceWindingMatchesTransformedNormals(float xScale)
	{
		foreach (MeshTopology topology in new[] { MeshTopology.Triangles, MeshTopology.TriangleStrip, MeshTopology.Quads })
		{
			MeshData meshData = CreateTopologyMesh(topology);
			ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
			ISubMesh subMesh = collection.CreateMesh().SubMeshes.AddNew();
			int triangleCount = topology switch
			{
				MeshTopology.Quads => 2,
				MeshTopology.TriangleStrip => 2,
				_ => 1,
			};
			new SubMeshData(0, 0, 0, meshData.ProcessedIndexBuffer.Length, triangleCount, meshData.Vertices.Length, topology, default)
				.CopyTo(subMesh, IndexFormat.UInt16);

			Transformation transform = new(Matrix4x4.CreateScale(xScale, 1, 1));
			SceneBuilder scene = BuildSubMesh(meshData, subMesh, transform, transform.Invert());
			IPrimitiveReader<MaterialBuilder> primitive = scene.Instances
				.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
				.Single();
			int[] indices = primitive.GetIndices().ToArray();

			for (int i = 0; i < indices.Length; i += 3)
			{
				IVertexGeometry firstGeometry = primitive.Vertices[indices[i]].GetGeometry();
				IVertexGeometry secondGeometry = primitive.Vertices[indices[i + 1]].GetGeometry();
				IVertexGeometry thirdGeometry = primitive.Vertices[indices[i + 2]].GetGeometry();
				if (!firstGeometry.TryGetNormal(out Vector3 normal))
				{
					throw new InvalidOperationException("Expected a triangle normal.");
				}

				Vector3 firstPosition = GetPosition(firstGeometry);
				Vector3 secondPosition = GetPosition(secondGeometry);
				Vector3 thirdPosition = GetPosition(thirdGeometry);
				Vector3 faceNormal = Vector3.Cross(secondPosition - firstPosition, thirdPosition - firstPosition);
				await Assert.That(Vector3.Dot(faceNormal, normal)).IsGreaterThan(0);
			}
		}
	}

	[Test]
	public async Task TriangleStripExportsEveryNonDegenerateTriangle()
	{
		MeshData meshData = CreateTopologyMesh(MeshTopology.TriangleStrip);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ISubMesh subMesh = collection.CreateMesh().SubMeshes.AddNew();
		new SubMeshData(0, 0, 0, 4, 2, meshData.Vertices.Length, MeshTopology.TriangleStrip, default)
			.CopyTo(subMesh, IndexFormat.UInt16);

		SceneBuilder scene = BuildSubMesh(meshData, subMesh, Transformation.Identity, Transformation.Identity);
		IPrimitiveReader<MaterialBuilder> primitive = scene.Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.Single();
		int[] indices = primitive.GetIndices().ToArray();

		await Assert.That(indices.Length).IsEqualTo(6);
		for (int i = 0; i < indices.Length; i += 3)
		{
			await Assert.That(indices[i]).IsNotEqualTo(indices[i + 1]);
			await Assert.That(indices[i]).IsNotEqualTo(indices[i + 2]);
			await Assert.That(indices[i + 1]).IsNotEqualTo(indices[i + 2]);
		}
	}

	[Test]
	public async Task ColorOnlyMeshKeepsPerVertexColors()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMesh mesh = collection.CreateMesh();
		MeshData source = CreateTangentTriangle();
		MeshData colorOnly = source with
		{
			Normals = null,
			Tangents = null,
			UV0 = null,
			UV1 = null,
			UV2 = null,
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = null,
			Skin = null,
		};
		mesh.FillWithCompressedMeshData(colorOnly);

		Vector4[] colors = GlbMeshBuilder.Build(mesh).Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => vertex.GetMaterial().GetColor(0))
			.ToArray();

		await Assert.That(colors.Length).IsEqualTo(3);
		await Assert.That(colors.Contains(new Vector4(1, 0, 0, 1))).IsTrue();
		await Assert.That(colors.Contains(new Vector4(0, 1, 0, 1))).IsTrue();
		await Assert.That(colors.Contains(new Vector4(0, 0, 1, 1))).IsTrue();
	}

	private static SceneBuilder BuildSubMesh(MeshData meshData, ISubMesh subMesh, Transformation transform, Transformation inverseTransform)
	{
		Assembly modelAssembly = typeof(GlbMeshBuilder).Assembly;
		Type subMeshBuilderType = modelAssembly.GetType("AssetRipper.Export.Modules.Models.GlbSubMeshBuilder", throwOnError: true)!;
		MethodInfo buildSubMeshes = subMeshBuilderType.GetMethod("BuildSubMeshes", BindingFlags.Public | BindingFlags.Static)!;
		(ISubMesh, MaterialBuilder)[] entries = [(subMesh, new MaterialBuilder("test"))];
		object meshBuilder = buildSubMeshes.Invoke(null, [new ArraySegment<(ISubMesh, MaterialBuilder)>(entries), true, meshData, transform, inverseTransform])!;

		SceneBuilder scene = new();
		scene.AddRigidMesh((IMeshBuilder<MaterialBuilder>)meshBuilder, new NodeBuilder("mesh"));
		return scene;
	}

	private static MeshData CreateTangentTriangle()
	{
		return new MeshData(
			[Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
			[Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ],
			[new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1), new Vector4(1, 0, 0, 1)],
			[new ColorFloat(1, 0, 0, 1), new ColorFloat(0, 1, 0, 1), new ColorFloat(0, 0, 1, 1)],
			null, null, null, null, null, null, null, null,
			null, null,
			[0, 1, 2],
			[new SubMeshData(0, 0, 0, 3, 1, 3, MeshTopology.Triangles, default)]);
	}

	private static MeshData CreateTopologyMesh(MeshTopology topology)
	{
		Vector3[] vertices = topology switch
		{
			MeshTopology.Triangles => [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
			MeshTopology.TriangleStrip => [Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitX + Vector3.UnitY],
			MeshTopology.Quads => [Vector3.Zero, Vector3.UnitX, Vector3.UnitX + Vector3.UnitY, Vector3.UnitY],
			_ => throw new ArgumentOutOfRangeException(nameof(topology)),
		};
		uint[] indices = topology == MeshTopology.Triangles ? [0, 1, 2] : [0, 1, 2, 3];
		return new MeshData(
			vertices,
			Enumerable.Repeat(Vector3.UnitZ, vertices.Length).ToArray(),
			null, null,
			null, null, null, null, null, null, null, null,
			null, null,
			indices,
			[new SubMeshData(0, 0, 0, indices.Length, topology == MeshTopology.Triangles ? 1 : 2, vertices.Length, topology, default)]);
	}

	private static Vector4 GetTangent(SharpGLTF.Geometry.VertexTypes.IVertexGeometry geometry)
	{
		if (!geometry.TryGetTangent(out Vector4 tangent))
		{
			throw new InvalidOperationException("Expected a tangent-bearing GLB vertex.");
		}
		return tangent;
	}

	private static Vector3 GetPosition(IVertexGeometry geometry)
	{
		object boxedGeometry = geometry;
		object? position = boxedGeometry.GetType().GetProperty("Position")?.GetValue(boxedGeometry)
			?? boxedGeometry.GetType().GetField("Position")?.GetValue(boxedGeometry);
		return position is Vector3 vector
			? vector
			: throw new InvalidOperationException($"Expected a position-bearing GLB vertex, found {boxedGeometry.GetType().Name}.");
	}
}
