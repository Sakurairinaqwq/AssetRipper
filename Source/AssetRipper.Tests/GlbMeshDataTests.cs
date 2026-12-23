using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Import.AssetCreation;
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
using System.Reflection;
using System.Numerics;
using System.Text.Json.Nodes;

namespace AssetRipper.Tests;

internal class GlbMeshDataTests
{
	[Test]
	public async Task TriangleBlendShapeDeltasAreExportedAsMorphTargets()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			BlendShapes = [new BlendShapeFrame("Raise", 100f, [new BlendShapeVertexDelta(1, new Vector3(0, 0, 2), Vector3.Zero, Vector3.Zero)])],
		};
		IPrimitiveReader<MaterialBuilder> primitive = BuildPrimitive(meshData);
		await Assert.That(primitive.MorphTargets.Count).IsEqualTo(1);
		Vector3 delta = ((VertexBuilder<VertexGeometryDelta, VertexMaterialDelta, VertexEmpty>)primitive.MorphTargets[0].GetVertexDelta(1)).Geometry.GetPosition();
		await Assert.That(delta).IsEqualTo(new Vector3(0, 0, 2));
	}

	[Test]
	public async Task BlendShapeIndicesIncludeSubmeshBaseVertex()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Vertices = [
				new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0),
				new Vector3(10, 0, 0), new Vector3(11, 0, 0), new Vector3(10, 1, 0),
			],
			BlendShapes = [new BlendShapeFrame("Raise", 100f, [new BlendShapeVertexDelta(4, Vector3.UnitY, Vector3.Zero, Vector3.Zero)])],
		};

		IPrimitiveReader<MaterialBuilder> primitive = BuildPrimitive(meshData, baseVertex: 3);
		await Assert.That(primitive.MorphTargets.Count).IsEqualTo(1);
		Vector3 delta = ((VertexBuilder<VertexGeometryDelta, VertexMaterialDelta, VertexEmpty>)primitive.MorphTargets[0].GetVertexDelta(1)).Geometry.GetPosition();
		await Assert.That(delta).IsEqualTo(Vector3.UnitY);
	}

	[Test]
	public async Task ZeroNormalsAndTangentsExportAsFiniteOrthonormalDirections()
	{
		Vector3[] zeroNormals = [Vector3.Zero, Vector3.Zero, Vector3.Zero];
		MeshData normalMesh = MeshData.CreateTriangleMesh() with
		{
			Normals = zeroNormals,
			Tangents = null,
			Colors = null,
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
		IPrimitiveReader<MaterialBuilder> normalPrimitive = BuildPrimitive(normalMesh);
		Vector3[] normals = normalPrimitive.Vertices
			.Select(vertex => ((VertexBuilder<VertexPositionNormal, VertexEmpty, VertexEmpty>)vertex).Geometry.Normal)
			.ToArray();
		await Assert.That(normals.All(IsFinite)).IsTrue();
		await Assert.That(normals.All(normal => MathF.Abs(normal.Length() - 1) < 1e-5f)).IsTrue();

		MeshData tangentMesh = MeshData.CreateTriangleMesh() with
		{
			Normals = [Vector3.UnitY, Vector3.UnitY, Vector3.UnitY],
			Tangents = [Vector4.Zero, Vector4.Zero, Vector4.Zero],
			Colors = null,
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
		IPrimitiveReader<MaterialBuilder> tangentPrimitive = BuildPrimitive(tangentMesh);
		VertexPositionNormalTangent[] vertices = tangentPrimitive.Vertices
			.Select(vertex => (VertexBuilder<VertexPositionNormalTangent, VertexEmpty, VertexEmpty>)vertex)
			.Select(vertex => vertex.Geometry)
			.ToArray();
		await Assert.That(vertices.All(vertex => IsFinite(vertex.Normal) && IsFinite(vertex.Tangent))).IsTrue();
		await Assert.That(vertices.All(vertex => MathF.Abs(Vector3.Dot(vertex.Normal, vertex.Tangent.AsVector3())) < 1e-5f)).IsTrue();
		await Assert.That(vertices.All(vertex => vertex.Tangent.W is -1 or 1)).IsTrue();
	}

	[Test]
	public async Task NonFiniteVertexMaterialAndBlendShapeDataExportsAsFiniteValues()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Vertices = [new Vector3(float.NaN, 1, float.PositiveInfinity), Vector3.UnitX, Vector3.UnitY],
			Normals = null,
			Tangents = null,
			Colors =
			[
				new ColorFloat(float.NaN, .5f, float.PositiveInfinity, float.NegativeInfinity),
				new ColorFloat(1, 1, 1, 1),
				new ColorFloat(1, 1, 1, 1),
			],
			UV0 = [new Vector2(float.NaN, float.PositiveInfinity), Vector2.Zero, Vector2.UnitX],
			UV1 = null,
			UV2 = null,
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = null,
			Skin = null,
			BlendShapes =
			[
				new BlendShapeFrame("Invalid", 100, [new BlendShapeVertexDelta(0,
					new Vector3(float.NaN, 1, float.PositiveInfinity),
					new Vector3(float.NegativeInfinity, 0, 1),
					new Vector3(0, float.NaN, 1))]),
			],
		};

		IPrimitiveReader<MaterialBuilder> primitive = BuildPrimitive(meshData);
		VertexBuilder<VertexPosition, VertexColor1Texture1, VertexEmpty>[] vertices = primitive.Vertices
			.Select(vertex => (VertexBuilder<VertexPosition, VertexColor1Texture1, VertexEmpty>)vertex)
			.ToArray();

		await Assert.That(vertices.All(vertex => IsFinite(vertex.Geometry.Position))).IsTrue();
		await Assert.That(vertices.All(vertex => IsFinite(vertex.Material.Color))).IsTrue();
		await Assert.That(vertices.All(vertex => IsFinite(vertex.Material.TexCoord))).IsTrue();
		await Assert.That(vertices[^1].Geometry.Position).IsEqualTo(Vector3.Zero);
		await Assert.That(vertices[^1].Material.Color).IsEqualTo(new Vector4(1, .5f, 1, 1));
		await Assert.That(vertices[^1].Material.TexCoord).IsEqualTo(Vector2.UnitY);

		await Assert.That(primitive.MorphTargets.Count).IsEqualTo(1);
		VertexGeometryDelta[] deltas = Enumerable.Range(0, vertices.Length)
			.Select(index => ((VertexBuilder<VertexGeometryDelta, VertexMaterialDelta, VertexEmpty>)primitive.MorphTargets[0].GetVertexDelta(index)).Geometry)
			.ToArray();
		await Assert.That(deltas.All(IsFinite)).IsTrue();
	}

	[Test]
	public async Task BlendShapeLookupPreservesFirstDuplicateAndLeavesMissingVerticesUnchanged()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			BlendShapes =
			[
				new BlendShapeFrame("Raise", 100f,
				[
					new BlendShapeVertexDelta(0, new Vector3(1, 0, 0), Vector3.Zero, Vector3.Zero),
					new BlendShapeVertexDelta(1, new Vector3(0, 2, 0), Vector3.Zero, Vector3.Zero),
					new BlendShapeVertexDelta(1, new Vector3(0, 9, 0), Vector3.Zero, Vector3.Zero),
				]),
			],
		};

		IPrimitiveReader<MaterialBuilder> primitive = BuildPrimitive(meshData);
		await Assert.That(primitive.MorphTargets.Count).IsEqualTo(1);
		Vector3 firstDelta = ((VertexBuilder<VertexGeometryDelta, VertexMaterialDelta, VertexEmpty>)primitive.MorphTargets[0].GetVertexDelta(2)).Geometry.GetPosition();
		Vector3 secondDelta = ((VertexBuilder<VertexGeometryDelta, VertexMaterialDelta, VertexEmpty>)primitive.MorphTargets[0].GetVertexDelta(1)).Geometry.GetPosition();
		Vector3 missingDelta = ((VertexBuilder<VertexGeometryDelta, VertexMaterialDelta, VertexEmpty>)primitive.MorphTargets[0].GetVertexDelta(0)).Geometry.GetPosition();
		await Assert.That(firstDelta).IsEqualTo(new Vector3(-1, 0, 0));
		await Assert.That(secondDelta).IsEqualTo(new Vector3(0, 2, 0));
		await Assert.That(missingDelta).IsEqualTo(Vector3.Zero);
	}

	[Test]
	public async Task BlendShapeNamesAndFrameWeightsArePreservedInGltfMeshExtras()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			BlendShapes =
			[
				new BlendShapeFrame("Raise", 50f, [new BlendShapeVertexDelta(1, new Vector3(0, 0, 1), Vector3.Zero, Vector3.Zero)]),
				new BlendShapeFrame("Squint", 100f, [new BlendShapeVertexDelta(2, new Vector3(0, 1, 0), Vector3.Zero, Vector3.Zero)]),
			],
		};
		JsonObject extras = (JsonObject)BuildScene(meshData).ToGltf2().LogicalMeshes.Single().Extras!;
		JsonArray targetNames = (JsonArray)extras["targetNames"]!;
		await Assert.That(targetNames.Count).IsEqualTo(2);
		await Assert.That(targetNames[0]!.GetValue<string>()).IsEqualTo("Raise");
		await Assert.That(targetNames[1]!.GetValue<string>()).IsEqualTo("Squint");
		JsonArray targetFrameWeights = (JsonArray)extras["assetRipperTargetFrameWeights"]!;
		await Assert.That(targetFrameWeights.Count).IsEqualTo(2);
		await Assert.That(targetFrameWeights[0]!.GetValue<float>()).IsEqualTo(50f);
		await Assert.That(targetFrameWeights[1]!.GetValue<float>()).IsEqualTo(100f);
	}

	[Test]
	public async Task MeshWithColorsAndNoUvChannelsExportsVertexColors()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			UV0 = null,
			UV1 = null,
			UV2 = null,
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = null,
		};
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(meshData);

		IPrimitiveReader<MaterialBuilder>[] primitives = GlbMeshBuilder.Build(mesh).Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.ToArray();

		await Assert.That(primitives.Length).IsEqualTo(1);
		await Assert.That(primitives[0].Triangles.Count).IsEqualTo(1);
		Vector4[] exportedColors = primitives[0].Vertices
			.Select(vertex => vertex.GetMaterial().GetColor(0))
			.ToArray();
		await Assert.That(exportedColors.Contains(new Vector4(1, 0, 0, 1))).IsTrue();
	}

	[Test]
	public async Task SparseUvChannelsPreserveOriginalChannelIndices()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			UV0 = [new Vector2(.125f, .25f), new Vector2(.25f, .5f), new Vector2(.5f, .75f)],
			UV1 = null,
			UV2 = [new Vector2(.25f, .75f), new Vector2(.5f, .25f), new Vector2(.75f, .5f)],
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = null,
		};
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(meshData);

		IPrimitiveReader<MaterialBuilder> primitive = GlbMeshBuilder.Build(mesh).Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Single();
		IVertexMaterial[] materials = primitive.Vertices.Select(vertex => vertex.GetMaterial()).ToArray();

		await Assert.That(materials.All(material => material.GetTexCoord(1) == Vector2.UnitY)).IsTrue();
		await Assert.That(materials.Any(material => material.GetTexCoord(0) == new Vector2(.125f, .75f))).IsTrue();
		await Assert.That(materials.Any(material => material.GetTexCoord(2) == new Vector2(.25f, .25f))).IsTrue();
		await Assert.That(materials.Any(material => material.GetColor(0) == new Vector4(1, 0, 0, 1))).IsTrue();
	}

	[Test]
	public async Task ShortUvAndColorChannelsUseSafeDefaults()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Colors = [new ColorFloat(.2f, .3f, .4f, 1), new ColorFloat(.5f, .6f, .7f, 1)],
			UV0 = [new Vector2(.1f, .2f)],
			UV1 = null,
			UV2 = [new Vector2(.3f, .4f)],
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = [new Vector2(.6f, .4f), new Vector2(.7f, .3f), new Vector2(.8f, .2f)],
		};
		IPrimitiveReader<MaterialBuilder> primitive = BuildPrimitive(meshData);
		IVertexMaterial[] materials = primitive.Vertices.Select(vertex => vertex.GetMaterial()).ToArray();

		await Assert.That(materials.All(material => material.GetColor(0) == Vector4.One)).IsTrue();
		await Assert.That(materials.All(material => material.GetTexCoord(0) == Vector2.UnitY)).IsTrue();
		await Assert.That(materials.All(material => material.GetTexCoord(1) == Vector2.UnitY)).IsTrue();
		await Assert.That(materials.All(material => material.GetTexCoord(2) == Vector2.UnitY)).IsTrue();
		await Assert.That(materials.Any(material => material.GetTexCoord(7) == new Vector2(.6f, .6f))).IsTrue();
	}

	[Test]
	[Arguments(1)]
	[Arguments(2)]
	public async Task ShortColorsAreOmittedForOneAndTwoUvLayouts(int uvChannelCount)
	{
		Vector2[] uv0 = [new Vector2(.1f, .2f), new Vector2(.3f, .4f), new Vector2(.5f, .6f)];
		Vector2[] uv1 = [new Vector2(.2f, .3f), new Vector2(.4f, .5f), new Vector2(.6f, .7f)];
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Colors = [new ColorFloat(.2f, .3f, .4f, 1), new ColorFloat(.5f, .6f, .7f, 1)],
			UV0 = uv0,
			UV1 = uvChannelCount > 1 ? uv1 : null,
			UV2 = null,
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = null,
		};
		IPrimitiveReader<MaterialBuilder> primitive = BuildPrimitive(meshData);
		IVertexMaterial[] materials = primitive.Vertices.Select(vertex => vertex.GetMaterial()).ToArray();

		await Assert.That(materials.All(material => material.MaxColors == 0)).IsTrue();
		await Assert.That(materials.Any(material => material.GetTexCoord(0) == new Vector2(.1f, .8f))).IsTrue();
		if (uvChannelCount > 1)
		{
			await Assert.That(materials.Any(material => material.GetTexCoord(1) == new Vector2(.2f, .7f))).IsTrue();
		}
	}

	private static IPrimitiveReader<MaterialBuilder> BuildPrimitive(MeshData meshData, uint baseVertex = 0)
	{
		return BuildScene(meshData, baseVertex).Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Single();
	}

	private static SceneBuilder BuildScene(MeshData meshData, uint baseVertex = 0)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ISubMesh subMesh = collection.CreateMesh().SubMeshes.AddNew();
		new SubMeshData(baseVertex, 0, 0, 3, 1, 3, MeshTopology.Triangles, default).CopyTo(subMesh, IndexFormat.UInt16);

		Type subMeshBuilderType = typeof(GlbMeshBuilder).Assembly.GetType("AssetRipper.Export.Modules.Models.GlbSubMeshBuilder", throwOnError: true)!;
		MethodInfo buildSubMeshes = subMeshBuilderType.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(method => method.Name == "BuildSubMeshes" && method.GetParameters().Length == 5);
		(ISubMesh, MaterialBuilder)[] entries = [(subMesh, new MaterialBuilder("test"))];
		IMeshBuilder<MaterialBuilder> meshBuilder = (IMeshBuilder<MaterialBuilder>)buildSubMeshes.Invoke(null,
		[
			new ArraySegment<(ISubMesh, MaterialBuilder)>(entries),
			true,
			meshData,
			Transformation.Identity,
			Transformation.Identity,
		])!;

		SceneBuilder scene = new();
		scene.AddRigidMesh(meshBuilder, new NodeBuilder("mesh"));
		return scene;
	}

	private static bool IsFinite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
	private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);
	private static bool IsFinite(Vector4 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);

	private static bool IsFinite(VertexGeometryDelta value)
	{
		bool normalIsFinite = value.TryGetNormal(out Vector3 normal);
		bool tangentIsFinite = value.TryGetTangent(out Vector4 tangent);
		return IsFinite(value.GetPosition())
			&& (!normalIsFinite || IsFinite(normal))
			&& (!tangentIsFinite || IsFinite(tangent));
	}
}
