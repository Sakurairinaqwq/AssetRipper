using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Numerics;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_25;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Classes.ClassID_137;
using AssetRipper.SourceGenerated.Extensions;
using SharpGLTF.Schema2;
using SharpGLTF.Scenes;
using System.Numerics;

namespace AssetRipper.Tests;

internal sealed class GlbNodeTransformTests
{
	private static readonly Matrix4x4 CoordinateConversion = Matrix4x4.CreateScale(-1, 1, 1);

	[Test]
	[Arguments(false, false)]
	[Arguments(false, true)]
	[Arguments(true, false)]
	[Arguments(true, true)]
	public async Task RotatedNonuniformMeshTransformsPreserveWorldPositions(bool isStaticBatched, bool isScene)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "Root");
		SetTransform(root, new(4, -3, 2), new(.3f, -.7f, .2f), new(2, 3, .75f));
		ITransform rendererTransform = CreateTransform(collection, "Mesh", root);
		SetTransform(rendererTransform, new(-2, 1, 3), new(-.4f, .2f, .6f), new(.5f, 1.25f, 2));
		Matrix4x4 sourceWorld = rendererTransform.ToTransformation().Matrix * root.ToTransformation().Matrix;
		Matrix4x4 exportedWorld = isScene ? sourceWorld : rendererTransform.ToTransformation().Matrix;
		Vector3[] localPositions = [new(1, 2, 3), new(2, 2, 3), new(1, 3, 3)];
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh() with
		{
			Vertices = isStaticBatched ? localPositions.Select(position => Vector3.Transform(position, sourceWorld)).ToArray() : localPositions,
		});
		IGameObject meshGameObject = rendererTransform.GameObject_C4P
			?? throw new InvalidOperationException("Expected the mesh transform to have a GameObject.");
		var meshFilter = collection.CreateMeshFilter();
		meshFilter.MeshP = mesh;
		meshGameObject.AddComponent(ClassIDType.MeshFilter, meshFilter);
		meshFilter.GameObject_C2P = meshGameObject;
		IRenderer renderer = collection.CreateMeshRenderer();
		if (isStaticBatched)
		{
			if (!renderer.Has_StaticBatchInfo_C25())
			{
				throw new InvalidOperationException("Expected static batch info on the test renderer.");
			}
			renderer.StaticBatchInfo_C25.SubMeshCount = 1;
		}
		meshGameObject.AddComponent(ClassIDType.MeshRenderer, renderer);
		renderer.GameObject_C2P = meshGameObject;

		ModelRoot model = GlbLevelBuilder.Build([root.GameObject_C4P!], isScene).ToGltf2();
		Node meshNode = model.LogicalNodes.Single(node => node.Mesh is not null);
		Vector3[] actual = meshNode.Mesh!.Primitives.Single().GetVertexAccessor("POSITION").AsVector3Array()
			.Select(position => Vector3.Transform(position, meshNode.WorldMatrix)).ToArray();
		Vector3[] expected = localPositions.Select(position => ToGltf(Vector3.Transform(position, exportedWorld))).ToArray();

		await AssertPositionsNear(actual, expected);
		await AssertMatrixNear(meshNode.WorldMatrix, ToGltf(exportedWorld));
	}

	[Test]
	public async Task NonFiniteNodeTransformComponentsExportAsFiniteDefaults()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "MalformedTransform");
		root.LocalPosition_C4.SetValues(float.NaN, 2, float.PositiveInfinity);
		root.LocalRotation_C4.SetValues(float.NaN, .5f, .25f, .5f);
		root.LocalScale_C4.SetValues(0, float.NegativeInfinity, 2);

		ModelRoot model = GlbLevelBuilder.Build([root.GameObject_C4P!], isScene: true).ToGltf2();
		Node node = model.LogicalNodes.Single();

		await Assert.That(IsFinite(node.WorldMatrix)).IsTrue();
		await Assert.That(node.WorldMatrix.M41).IsEqualTo(0f);
		await Assert.That(node.WorldMatrix.M42).IsEqualTo(2f);
		Quaternion expectedRotation = Quaternion.Normalize(new Quaternion(0, .5f, .25f, .5f));
		Matrix4x4 expected = ToGltf(Transformation.Create(new Vector3(0, 2, 0), expectedRotation, new Vector3(0, 1, 2)).Matrix);
		await AssertMatrixNear(node.WorldMatrix, expected);

		using MemoryStream stream = new();
		await Assert.That(GlbWriter.TryWrite(GlbLevelBuilder.Build([root.GameObject_C4P!], isScene: true), stream, out string? errorMessage)).IsTrue();
		await Assert.That(errorMessage).IsNull();
		await Assert.That(stream.Length).IsGreaterThan(20);
	}

	[Test]
	public async Task ZeroScaleStaticBatchExportsFinitePositions()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "CollapsedBatch");
		SetTransform(root, new(5, 2, 3), Vector3.Zero, new(0, 1, 1));
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh() with
		{
			Vertices = [new(5, 2, 3), new(5, 3, 3), new(5, 2, 4)],
		});
		IGameObject gameObject = root.GameObject_C4P!;
		var meshFilter = collection.CreateMeshFilter();
		meshFilter.MeshP = mesh;
		meshFilter.GameObject_C2P = gameObject;
		gameObject.AddComponent(ClassIDType.MeshFilter, meshFilter);
		IRenderer renderer = collection.CreateMeshRenderer();
		if (!renderer.Has_StaticBatchInfo_C25())
		{
			throw new InvalidOperationException("Expected static batch info on the test renderer.");
		}
		renderer.StaticBatchInfo_C25.SubMeshCount = 1;
		renderer.GameObject_C2P = gameObject;
		gameObject.AddComponent(ClassIDType.MeshRenderer, renderer);

		ModelRoot model = GlbLevelBuilder.Build([gameObject], isScene: true).ToGltf2();
		Node meshNode = model.LogicalNodes.Single(node => node.Mesh is not null);
		Vector3[] positions = meshNode.Mesh!.Primitives.Single().GetVertexAccessor("POSITION").AsVector3Array()
			.Select(position => Vector3.Transform(position, meshNode.WorldMatrix)).ToArray();

		await Assert.That(positions.Length).IsEqualTo(3);
		await Assert.That(positions.All(IsFinite)).IsTrue();
		Vector3[] expected = [new(-5, 2, 3), new(-5, 3, 3), new(-5, 2, 4)];
		foreach (Vector3 position in expected)
		{
			await Assert.That(positions.Any(candidate => Vector3.Distance(position, candidate) < .001f)).IsTrue();
		}
	}

	[Test]
	[Arguments(false)]
	[Arguments(true)]
	public async Task RotatedNonuniformSkinBindPosesPreserveBindPositions(bool isScene)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "Root");
		SetTransform(root, new(5, 2, -4), new(.2f, -.5f, .4f), new(1.5f, 2, .75f));
		ITransform rendererTransform = CreateTransform(collection, "SkinnedMesh", root);
		SetTransform(rendererTransform, new(-2, 1, 3), new(-.4f, .3f, .6f), new(.5f, 1.25f, 2));
		ITransform firstBone = CreateTransform(collection, "FirstBone", root);
		SetTransform(firstBone, new(2, 3, -1), new(.7f, -.1f, -.3f), new(2, .75f, 1.5f));
		ITransform secondBone = CreateTransform(collection, "SecondBone", firstBone);
		SetTransform(secondBone, new(-1, 2, 1), new(-.2f, .6f, .1f), new(.75f, 1.5f, .5f));
		Matrix4x4 rootWorld = root.ToTransformation().Matrix;
		Matrix4x4 meshWorld = rendererTransform.ToTransformation().Matrix * rootWorld;
		Matrix4x4 firstBoneWorld = firstBone.ToTransformation().Matrix * rootWorld;
		Matrix4x4 secondBoneWorld = secondBone.ToTransformation().Matrix * firstBoneWorld;
		Matrix4x4[] bindPoses = [meshWorld * Invert(firstBoneWorld), meshWorld * Invert(secondBoneWorld)];
		BoneWeight4 weight = new(.25f, .75f, 0, 0, 0, 1, 0, 0);
		MeshData sourceMeshData = MeshData.CreateTriangleMesh() with
		{
			Skin = [weight, weight, weight],
			BindPose = bindPoses,
		};
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(sourceMeshData);
		ISkinnedMeshRenderer renderer = collection.CreateSkinnedMeshRenderer();
		renderer.MeshP = mesh;
		renderer.BonesP.Add(firstBone);
		renderer.BonesP.Add(secondBone);
		renderer.GameObject_C2P = rendererTransform.GameObject_C4P;
		rendererTransform.GameObject_C4P!.AddComponent(ClassIDType.SkinnedMeshRenderer, renderer);

		ModelRoot model = GlbLevelBuilder.Build([root.GameObject_C4P!], isScene).ToGltf2();
		Node meshNode = model.LogicalNodes.Single(node => node.Skin is not null);
		Skin skin = meshNode.Skin!;
		Matrix4x4 rootAdjustment = isScene ? Matrix4x4.Identity : Invert(rootWorld);
		await AssertMatrixNear(skin.GetJoint(0).Item2, ToGltf(bindPoses[0]));
		await AssertMatrixNear(skin.GetJoint(1).Item2, ToGltf(bindPoses[1]));
		await AssertMatrixNear(skin.GetJoint(0).Item1.WorldMatrix, ToGltf(firstBoneWorld * rootAdjustment));
		await AssertMatrixNear(skin.GetJoint(1).Item1.WorldMatrix, ToGltf(secondBoneWorld * rootAdjustment));
		await AssertMatrixNear(model.LogicalNodes.Single(node => node.Name == "SkinnedMesh" && node.Skin is null).WorldMatrix, ToGltf(meshWorld * rootAdjustment));
		await AssertMatrixNear(meshNode.WorldMatrix, Matrix4x4.Identity);
		await AssertPositionsNear(
			EvaluateSkinPositions(meshNode),
			sourceMeshData.Vertices
				.Select(position => ToGltf(Vector3.Transform(position, meshWorld * rootAdjustment)))
				.ToArray());

	}

	[Test]
	public async Task NonFiniteBindPoseComponentsFallBackIndividuallyAndPreserveOtherJoints()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform root = CreateTransform(collection, "Root");
		ITransform meshTransform = CreateTransform(collection, "Mesh", root);
		ITransform firstBone = CreateTransform(collection, "FirstBone", root);
		ITransform secondBone = CreateTransform(collection, "SecondBone", root);
		BoneWeight4 weight = new(1, 0, 0, 0, 0, 0, 0, 0);
		Matrix4x4 malformedBindPose = Matrix4x4.CreateTranslation(3, 4, 5);
		malformedBindPose.M11 = float.NaN;
		Matrix4x4 validBindPose = Matrix4x4.CreateTranslation(-7, 8, 9);
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh() with
		{
			Skin = [weight, weight, weight],
			BindPose = [malformedBindPose, validBindPose],
		});
		ISkinnedMeshRenderer renderer = collection.CreateSkinnedMeshRenderer();
		renderer.MeshP = mesh;
		renderer.BonesP.Add(firstBone);
		renderer.BonesP.Add(secondBone);
		renderer.GameObject_C2P = meshTransform.GameObject_C4P;
		meshTransform.GameObject_C4P!.AddComponent(ClassIDType.SkinnedMeshRenderer, renderer);

		ModelRoot model = GlbLevelBuilder.Build([root.GameObject_C4P!], isScene: true).ToGltf2();
		Node meshNode = model.LogicalNodes.Single(node => node.Skin is not null);
		Skin skin = meshNode.Skin ?? throw new InvalidOperationException("Expected the mesh node to have a skin.");
		Matrix4x4 recoveredFirstBindPose = skin.GetJoint(0).Item2;
		Matrix4x4 recoveredSecondBindPose = skin.GetJoint(1).Item2;

		await Assert.That(IsFinite(recoveredFirstBindPose)).IsTrue();
		await Assert.That(IsFinite(recoveredSecondBindPose)).IsTrue();
		await AssertMatrixNear(recoveredFirstBindPose, ToGltf(Matrix4x4.CreateTranslation(3, 4, 5)));
		await AssertMatrixNear(recoveredSecondBindPose, ToGltf(validBindPose));

		SceneBuilder scene = GlbLevelBuilder.Build([root.GameObject_C4P!], isScene: true);
		using MemoryStream stream = new();
		await Assert.That(GlbWriter.TryWrite(scene, stream, out string? errorMessage)).IsTrue();
		await Assert.That(errorMessage).IsNull();
	}

	private static Vector3[] EvaluateSkinPositions(Node meshNode)
	{
		MeshPrimitive primitive = meshNode.Mesh!.Primitives.Single();
		Vector3[] positions = primitive.GetVertexAccessor("POSITION").AsVector3Array().ToArray();
		Vector4[] joints = primitive.GetVertexAccessor("JOINTS_0").AsVector4Array().ToArray();
		Vector4[] weights = primitive.GetVertexAccessor("WEIGHTS_0").AsVector4Array().ToArray();
		for (int vertex = 0; vertex < positions.Length; vertex++)
		{
			Vector3 transformed = default;
			for (int influence = 0; influence < 4; influence++)
			{
				(Node joint, Matrix4x4 inverseBind) = meshNode.Skin!.GetJoint((int)joints[vertex][influence]);
				transformed += Vector3.Transform(positions[vertex], inverseBind * joint.WorldMatrix) * weights[vertex][influence];
			}
			positions[vertex] = transformed;
		}
		return positions;
	}

	private static ITransform CreateTransform(ProcessedAssetCollection collection, string name, ITransform? parent = null)
	{
		IGameObject gameObject = collection.CreateGameObject();
		gameObject.Name = name;
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		transform.InitializeDefault();
		if (parent is not null)
		{
			transform.Father_C4P = parent;
			parent.Children_C4P.Add(transform);
		}
		return transform;
	}

	private static void SetTransform(ITransform transform, Vector3 position, Vector3 rotationAngles, Vector3 scale)
	{
		transform.LocalPosition_C4.SetValues(position.X, position.Y, position.Z);
		Quaternion rotation = Quaternion.CreateFromYawPitchRoll(rotationAngles.X, rotationAngles.Y, rotationAngles.Z);
		transform.LocalRotation_C4.SetValues(rotation.X, rotation.Y, rotation.Z, rotation.W);
		transform.LocalScale_C4.SetValues(scale.X, scale.Y, scale.Z);
	}

	private static Matrix4x4 Invert(Matrix4x4 matrix) => Matrix4x4.Invert(matrix, out Matrix4x4 inverse) ? inverse : throw new InvalidOperationException("Expected an invertible test matrix.");
	private static bool IsFinite(Matrix4x4 matrix) =>
		float.IsFinite(matrix.M11) && float.IsFinite(matrix.M12) && float.IsFinite(matrix.M13) && float.IsFinite(matrix.M14)
		&& float.IsFinite(matrix.M21) && float.IsFinite(matrix.M22) && float.IsFinite(matrix.M23) && float.IsFinite(matrix.M24)
		&& float.IsFinite(matrix.M31) && float.IsFinite(matrix.M32) && float.IsFinite(matrix.M33) && float.IsFinite(matrix.M34)
		&& float.IsFinite(matrix.M41) && float.IsFinite(matrix.M42) && float.IsFinite(matrix.M43) && float.IsFinite(matrix.M44);
	private static bool IsFinite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
	private static Matrix4x4 ToGltf(Matrix4x4 matrix) => CoordinateConversion * matrix * CoordinateConversion;
	private static Vector3 ToGltf(Vector3 position) => new(-position.X, position.Y, position.Z);

	private static async Task AssertPositionsNear(Vector3[] actual, Vector3[] expected, float tolerance = .001f)
	{
		await Assert.That(actual.Length).IsEqualTo(expected.Length);
		foreach (Vector3 position in expected)
		{
			await Assert.That(actual.Any(candidate => Vector3.Distance(position, candidate) <= tolerance)).IsTrue();
		}
	}

	private static async Task AssertMatrixNear(Matrix4x4 actual, Matrix4x4 expected)
	{
		float[] actualValues = [actual.M11, actual.M12, actual.M13, actual.M14, actual.M21, actual.M22, actual.M23, actual.M24, actual.M31, actual.M32, actual.M33, actual.M34, actual.M41, actual.M42, actual.M43, actual.M44];
		float[] expectedValues = [expected.M11, expected.M12, expected.M13, expected.M14, expected.M21, expected.M22, expected.M23, expected.M24, expected.M31, expected.M32, expected.M33, expected.M34, expected.M41, expected.M42, expected.M43, expected.M44];
		await Assert.That(actualValues.Zip(expectedValues).Max(pair => Math.Abs(pair.First - pair.Second))).IsLessThan(.0001f);
	}
}
