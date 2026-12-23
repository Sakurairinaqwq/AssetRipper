using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Numerics;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Classes.ClassID_156;
using AssetRipper.SourceGenerated.Classes.ClassID_25;
using AssetRipper.SourceGenerated.Classes.ClassID_33;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using SharpGLTF.Geometry;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using System.Numerics;
using System.Reflection;

namespace AssetRipper.Tests;

internal class GlbBuilderTests
{
	[Test]
	public async Task TerrainUvCoordinatesSpanUnitSquare()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Resolution = 3;
		terrain.Heightmap.Scale.SetValues(1, 1, 1);
		for (int i = 0; i < 9; i++)
		{
			terrain.Heightmap.Heights.Add(0);
		}

		SceneBuilder sceneBuilder = GlbTerrainBuilder.Build(terrain);
		IPrimitiveReader<MaterialBuilder>[] trianglePrimitives = sceneBuilder.Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.Where(primitive => primitive.Triangles.Count > 0)
			.ToArray();
		await Assert.That(trianglePrimitives.Length).IsGreaterThan(0);

		Vector2[] uvs = trianglePrimitives
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => vertex.GetMaterial().GetTexCoord(0))
			.ToArray();

		await Assert.That(uvs.Contains(new Vector2(0, 0))).IsTrue();
		await Assert.That(uvs.Contains(new Vector2(1, 1))).IsTrue();
	}

	[Test]
	public async Task RectangularTerrainUsesWidthAndHeightForTheirMatchingAxes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 3;
		terrain.Heightmap.Resolution = 1;
		terrain.Heightmap.Scale.SetValues(1, 1, 1);
		for (int i = 0; i < 6; i++)
		{
			terrain.Heightmap.Heights.Add(0);
		}
		await Assert.That(terrain.Heightmap.Width).IsEqualTo(2);
		await Assert.That(terrain.Heightmap.Height).IsEqualTo(3);
		await Assert.That(terrain.Heightmap.Heights.Count).IsEqualTo(6);

		SceneBuilder sceneBuilder = GlbTerrainBuilder.Build(terrain);
		int triangleCount = sceneBuilder.Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.Sum(primitive => primitive.Triangles.Count);

		await Assert.That(triangleCount).IsEqualTo(4);
	}

	[Test]
	public async Task TerrainUsesExplicitDimensionsWhenResolutionDisagrees()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 3;
		terrain.Heightmap.Resolution = 5;
		terrain.Heightmap.Scale.SetValues(1, 1, 1);
		for (int i = 0; i < 6; i++)
		{
			terrain.Heightmap.Heights.Add((short)(i * 1000));
		}

		await Assert.That(terrain.Heightmap.GetWidth()).IsEqualTo(2);
		await Assert.That(terrain.Heightmap.GetHeight()).IsEqualTo(3);
		SceneBuilder sceneBuilder = GlbTerrainBuilder.Build(terrain);
		int triangleCount = sceneBuilder.Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.Sum(primitive => primitive.Triangles.Count);

		await Assert.That(triangleCount).IsEqualTo(4);
	}

	[Test]
	public async Task TerrainPositionsAndHeightsFollowWidthAndHeightAxes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 3;
		terrain.Heightmap.Resolution = 1;
		terrain.Heightmap.Scale.SetValues(2, 1, 3);
		for (short i = 0; i < 6; i++)
		{
			terrain.Heightmap.Heights.Add((short)(i * 1000));
		}

		Vector3[] positions = GlbTerrainBuilder.Build(terrain).Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => GetPosition(vertex.GetGeometry()))
			.Distinct()
			.ToArray();

		await Assert.That(positions.Min(position => position.X)).IsEqualTo(-2);
		await Assert.That(positions.Max(position => position.X)).IsEqualTo(0);
		await Assert.That(positions.Max(position => position.Z)).IsEqualTo(6);
		await Assert.That(positions.Any(position => position == new Vector3(-2, 5000f / 65536f, 6))).IsTrue();
	}

	[Test]
	public async Task TerrainHeightSamplesUseTheirUnsignedSixteenBitRange()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 2;
		terrain.Heightmap.Resolution = 1;
		terrain.Heightmap.Scale.SetValues(1, 10, 1);
		terrain.Heightmap.Heights.Add(0);
		terrain.Heightmap.Heights.Add(short.MinValue); // 0x8000
		terrain.Heightmap.Heights.Add(-1); // 0xFFFF
		terrain.Heightmap.Heights.Add(short.MaxValue); // 0x7FFF

		float[] heights = GlbTerrainBuilder.Build(terrain).Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => GetPosition(vertex.GetGeometry()).Y)
			.Distinct()
			.Order()
			.ToArray();

		await Assert.That(heights.Length).IsEqualTo(4);
		await Assert.That(Math.Abs(heights[0])).IsLessThan(.00001f);
		await Assert.That(Math.Abs(heights[1] - 10f * 32767f / 65536f)).IsLessThan(.00001f);
		await Assert.That(Math.Abs(heights[2] - 10f * 32768f / 65536f)).IsLessThan(.00001f);
		await Assert.That(Math.Abs(heights[3] - 10f * 65535f / 65536f)).IsLessThan(.00001f);
	}

	[Test]
	public async Task FlatTerrainTriangleFacesPointUpInGltfCoordinates()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 3;
		terrain.Heightmap.Resolution = 1;
		terrain.Heightmap.Scale.SetValues(2, 1, 3);
		for (int i = 0; i < 6; i++)
		{
			terrain.Heightmap.Heights.Add(0);
		}

		IPrimitiveReader<MaterialBuilder>[] primitives = GlbTerrainBuilder.Build(terrain).Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.Where(primitive => primitive.Triangles.Count > 0)
			.ToArray();
		Vector3[] faceNormals = primitives.SelectMany(primitive => primitive.GetIndices().Chunk(3).Select(indices =>
		{
			Vector3 a = GetPosition(primitive.Vertices[indices[0]].GetGeometry());
			Vector3 b = GetPosition(primitive.Vertices[indices[1]].GetGeometry());
			Vector3 c = GetPosition(primitive.Vertices[indices[2]].GetGeometry());
			return Vector3.Cross(b - a, c - a);
		})).ToArray();

		await Assert.That(faceNormals.Length).IsEqualTo(4);
		await Assert.That(faceNormals.All(normal => normal.Y > 0)).IsTrue();
		Vector3[] vertexNormals = primitives.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => vertex.GetGeometry())
			.Select(geometry => geometry.TryGetNormal(out Vector3 normal)
				? normal
				: throw new InvalidOperationException("Expected terrain vertices to include normals."))
			.ToArray();
		await Assert.That(vertexNormals.All(normal => Vector3.Distance(normal, Vector3.UnitY) < 1e-5f)).IsTrue();
	}

	[Test]
	public async Task SlopedTerrainExportsSmoothFiniteNormals()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 2;
		terrain.Heightmap.Resolution = 1;
		terrain.Heightmap.Scale.SetValues(1, 1, 1);
		terrain.Heightmap.Heights.Add(0);
		terrain.Heightmap.Heights.Add(0);
		terrain.Heightmap.Heights.Add(short.MinValue);
		terrain.Heightmap.Heights.Add(short.MinValue);

		Vector3[] normals = GlbTerrainBuilder.Build(terrain).Instances
			.SelectMany(instance => instance.Content.GetGeometryAsset().Primitives)
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => vertex.GetGeometry())
			.Select(geometry => geometry.TryGetNormal(out Vector3 normal)
				? normal
				: throw new InvalidOperationException("Expected terrain vertices to include normals."))
			.Distinct()
			.ToArray();

		await Assert.That(normals.Length).IsEqualTo(1);
		await Assert.That(float.IsFinite(normals[0].X) && float.IsFinite(normals[0].Y) && float.IsFinite(normals[0].Z)).IsTrue();
		await Assert.That(normals[0].Y).IsGreaterThan(0);
		await Assert.That(normals[0].Z).IsLessThan(0);
		await Assert.That(MathF.Abs(normals[0].Length() - 1)).IsLessThan(1e-5f);
	}

	[Test]
	public async Task TerrainWithMissingHeightSamplesIsSkipped()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		ITerrainData terrain = collection.CreateTerrainData();
		terrain.Heightmap.Width = 2;
		terrain.Heightmap.Height = 3;
		terrain.Heightmap.Resolution = 1;
		terrain.Heightmap.Heights.Add(0);

		SceneBuilder sceneBuilder = GlbTerrainBuilder.Build(terrain);

		int triangleCount = sceneBuilder.Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Sum(primitive => primitive.Triangles.Count);
		await Assert.That(triangleCount).IsEqualTo(0);
	}

	[Test]
	[Arguments(0)]
	[Arguments(1)]
	[Arguments(2)]
	public async Task ShortTriangleStripDoesNotThrow(int indexCount)
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			ProcessedIndexBuffer = Enumerable.Range(0, indexCount).Select(i => (uint)i).ToArray(),
			SubMeshes =
			[
				new SubMeshData(0, 0, 0, indexCount, 0, 3, MeshTopology.TriangleStrip, default),
			],
		};
		IMesh mesh = CreateMesh(meshData);

		await Assert.That(() => GlbMeshBuilder.Build(mesh)).ThrowsNothing();
	}

	[Test]
	public async Task TriangleSubmeshRangePastIndexBufferIsSkipped()
	{
		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		mesh.SubMeshes[0].IndexCount = 4;

		await AssertThatMeshHasNoExportedIndices(mesh);
	}

	[Test]
	public async Task InvalidSubmeshDoesNotSuppressValidNeighbor()
	{
		MeshData validTriangle = MeshData.CreateTriangleMesh();
		IMesh mesh = CreateMesh(validTriangle);
		mesh.SubMeshes[0].IndexCount = 4;
		validTriangle.SubMeshes[0].CopyTo(mesh.SubMeshes.AddNew(), validTriangle.IndexFormat);

		int indexCount = GetExportedIndexCount(mesh);
		await Assert.That(indexCount).IsEqualTo(3);
	}

	[Test]
	public async Task TriangleSubmeshWithIncompleteIndexGroupIsSkipped()
	{
		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		mesh.CompressedMesh.SetTriangles([0, 1, 2, 0, 1, 2]);
		mesh.SubMeshes[0].IndexCount = 4;

		await AssertThatMeshHasNoExportedIndices(mesh);
	}

	[Test]
	public async Task TriangleSubmeshWithOutOfRangeVertexIndexIsSkipped()
	{
		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		mesh.CompressedMesh.SetTriangles([0, 1, 3]);

		await AssertThatMeshHasNoExportedIndices(mesh);
	}

	[Test]
	public async Task TriangleSubmeshWithMisalignedFirstByteIsSkipped()
	{
		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		mesh.SubMeshes[0].FirstByte = 1;

		await AssertThatMeshHasNoExportedIndices(mesh);
	}

	[Test]
	public async Task SubmeshBaseVertexOffsetsIndicesIntoVertexBuffer()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Vertices =
			[
				new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 1, 0),
				new Vector3(10, 0, 0), new Vector3(11, 0, 0), new Vector3(10, 1, 0),
			],
			Normals = null,
			Tangents = null,
			Colors =
			[
				new ColorFloat(1, 0, 0, 1), new ColorFloat(1, 0, 0, 1), new ColorFloat(1, 0, 0, 1),
				new ColorFloat(0, 1, 0, 1), new ColorFloat(0, 1, 0, 1), new ColorFloat(0, 1, 0, 1),
			],
			UV0 = null,
			UV1 = null,
			UV2 = null,
			UV3 = null,
			UV4 = null,
			UV5 = null,
			UV6 = null,
			UV7 = null,
			Skin = null,
			ProcessedIndexBuffer = [0, 1, 2],
			SubMeshes = [new SubMeshData(3, 0, 0, 3, 1, 3, MeshTopology.Triangles, default)],
		};
		IMesh mesh = CreateMesh(meshData);

		Vector4[] exportedColors = GlbMeshBuilder.Build(mesh).Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.SelectMany(primitive => primitive.Vertices)
			.Select(vertex => vertex.GetMaterial().GetColor(0))
			.ToArray();

		await Assert.That(exportedColors.Length).IsEqualTo(3);
		await Assert.That(exportedColors.All(color => color == new Vector4(0, 1, 0, 1))).IsTrue();
	}

	[Test]
	public async Task SubmeshBaseVertexOutsideVertexBufferIsSkipped()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			SubMeshes = [new SubMeshData(3, 0, 0, 3, 1, 3, MeshTopology.Triangles, default)],
		};

		await AssertThatMeshHasNoExportedIndices(CreateMesh(meshData));
	}

	[Test]
	public async Task StaticBatchRangeSkipsOutOfRangeSubmeshesAndUsesDefaultMaterialWhenMissing()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		transform.InitializeDefault();

		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		IMeshFilter meshFilter = collection.CreateMeshFilter();
		meshFilter.MeshP = mesh;
		gameObject.AddComponent(ClassIDType.MeshFilter, meshFilter);
		meshFilter.GameObject_C2P = gameObject;

		IRenderer renderer = collection.CreateMeshRenderer();
		if (!renderer.Has_StaticBatchInfo_C25())
		{
			throw new InvalidOperationException("The test renderer has no static batch info.");
		}
		renderer.StaticBatchInfo_C25.FirstSubMesh = 0;
		renderer.StaticBatchInfo_C25.SubMeshCount = 2;
		gameObject.AddComponent(ClassIDType.MeshRenderer, renderer);
		renderer.GameObject_C2P = gameObject;

		SceneBuilder scene = GlbLevelBuilder.Build([gameObject], isScene: true);
		int indexCount = scene.Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Sum(primitive => primitive.GetIndices().Count);

		await Assert.That(indexCount).IsEqualTo(3);
	}

	[Test]
	public async Task StaticBatchRangeOutsideMeshIsSkipped()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		transform.InitializeDefault();

		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		IMeshFilter meshFilter = collection.CreateMeshFilter();
		meshFilter.MeshP = mesh;
		gameObject.AddComponent(ClassIDType.MeshFilter, meshFilter);
		meshFilter.GameObject_C2P = gameObject;

		IRenderer renderer = collection.CreateMeshRenderer();
		if (!renderer.Has_StaticBatchInfo_C25())
		{
			throw new InvalidOperationException("The test renderer has no static batch info.");
		}
		renderer.StaticBatchInfo_C25.FirstSubMesh = ushort.MaxValue;
		renderer.StaticBatchInfo_C25.SubMeshCount = ushort.MaxValue;
		gameObject.AddComponent(ClassIDType.MeshRenderer, renderer);
		renderer.GameObject_C2P = gameObject;

		SceneBuilder scene = GlbLevelBuilder.Build([gameObject], isScene: true);
		int indexCount = scene.Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Sum(primitive => primitive.GetIndices().Count);

		await Assert.That(indexCount).IsEqualTo(0);
	}

	[Test]
	public async Task OrdinaryMeshKeepsLocalVerticesWhileStaticBatchMeshBakesRendererTransform()
	{
		var ordinaryModel = BuildTranslatedMeshModel(isStaticBatched: false);
		var ordinaryMeshNode = ordinaryModel.LogicalNodes.Single(node => node.Mesh is not null);
		Vector3[] ordinaryPositions = ordinaryMeshNode.Mesh!.Primitives.Single()
			.GetVertexAccessor("POSITION").AsVector3Array().ToArray();

		var staticBatchModel = BuildTranslatedMeshModel(isStaticBatched: true);
		var staticBatchMeshNode = staticBatchModel.LogicalNodes.Single(node => node.Mesh is not null);
		Vector3[] staticBatchPositions = staticBatchMeshNode.Mesh!.Primitives.Single()
			.GetVertexAccessor("POSITION").AsVector3Array().ToArray();

		await Assert.That(ordinaryPositions.Contains(new Vector3(-5, 0, 0))).IsTrue();
		await Assert.That(staticBatchPositions.Contains(new Vector3(-5, 0, 0))).IsTrue();
	}

	[Test]
	public async Task ExplicitSubsetIndicesSkipOutOfRangeValuesAndKeepValidSubmeshes()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_5_3);
		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		transform.InitializeDefault();

		IMesh mesh = CreateMesh(MeshData.CreateTriangleMesh());
		IMeshFilter meshFilter = collection.CreateMeshFilter();
		meshFilter.MeshP = mesh;
		gameObject.AddComponent(ClassIDType.MeshFilter, meshFilter);
		meshFilter.GameObject_C2P = gameObject;

		IRenderer renderer = collection.CreateMeshRenderer();
		if (!renderer.Has_SubsetIndices_C25())
		{
			throw new InvalidOperationException("The test renderer has no subset indices.");
		}
		renderer.SubsetIndices_C25.Add(uint.MaxValue);
		renderer.SubsetIndices_C25.Add(0);
		gameObject.AddComponent(ClassIDType.MeshRenderer, renderer);
		renderer.GameObject_C2P = gameObject;

		SceneBuilder scene = GlbLevelBuilder.Build([gameObject], isScene: true);
		int indexCount = scene.Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Sum(primitive => primitive.GetIndices().Count);

		await Assert.That(indexCount).IsEqualTo(3);
	}

	private static SharpGLTF.Schema2.ModelRoot BuildTranslatedMeshModel(bool isStaticBatched)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		root.Name = "Root";
		ITransform rootTransform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, rootTransform);
		rootTransform.GameObject_C4P = root;
		rootTransform.InitializeDefault();

		IGameObject meshObject = collection.CreateGameObject();
		meshObject.Name = "Mesh";
		ITransform meshTransform = collection.CreateTransform();
		meshObject.AddComponent(ClassIDType.Transform, meshTransform);
		meshTransform.GameObject_C4P = meshObject;
		meshTransform.InitializeDefault();
		meshTransform.LocalPosition_C4.SetValues(2, 0, 0);
		meshTransform.Father_C4P = rootTransform;
		rootTransform.Children_C4P.Add(meshTransform);

		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			// Ordinary meshes store vertices in renderer-local space. Unity's static
			// batch data stores vertices after the renderer transform has been applied.
			Vertices = isStaticBatched
				? [new Vector3(7, 0, 0), new Vector3(8, 0, 0), new Vector3(7, 1, 0)]
				: [new Vector3(5, 0, 0), new Vector3(6, 0, 0), new Vector3(5, 1, 0)],
		};
		IMesh mesh = CreateMesh(meshData);
		IMeshFilter meshFilter = collection.CreateMeshFilter();
		meshFilter.MeshP = mesh;
		meshObject.AddComponent(ClassIDType.MeshFilter, meshFilter);
		meshFilter.GameObject_C2P = meshObject;

		IRenderer renderer = collection.CreateMeshRenderer();
		if (isStaticBatched)
		{
			if (!renderer.Has_StaticBatchInfo_C25())
			{
				throw new InvalidOperationException("The test renderer has no static batch info.");
			}
			renderer.StaticBatchInfo_C25.SubMeshCount = 1;
		}
		meshObject.AddComponent(ClassIDType.MeshRenderer, renderer);
		renderer.GameObject_C2P = meshObject;

		return GlbLevelBuilder.Build([root], isScene: true).ToGltf2();
	}

	private static IMesh CreateMesh(MeshData meshData)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(meshData);
		return mesh;
	}

	private static async Task AssertThatMeshHasNoExportedIndices(IMesh mesh)
	{
		await Assert.That(GetExportedIndexCount(mesh)).IsEqualTo(0);
	}

	private static int GetExportedIndexCount(IMesh mesh)
	{
		int indexCount = 0;
		foreach (var instance in GlbMeshBuilder.Build(mesh).Instances)
		{
			var geometry = instance.Content.GetGeometryAsset();
			if (geometry is null)
			{
				continue;
			}

			foreach (var primitive in geometry.Primitives)
			{
				indexCount += primitive.GetIndices().Count;
			}
		}
		return indexCount;
	}

	private static Vector3 GetPosition(SharpGLTF.Geometry.VertexTypes.IVertexGeometry geometry)
	{
		object boxedGeometry = geometry;
		object? position = boxedGeometry.GetType().GetProperty("Position")?.GetValue(boxedGeometry)
			?? boxedGeometry.GetType().GetField("Position")?.GetValue(boxedGeometry);
		return position is Vector3 vector
			? vector
			: throw new InvalidOperationException($"Expected a position-bearing GLB vertex, found {boxedGeometry.GetType().Name}.");
	}
}
