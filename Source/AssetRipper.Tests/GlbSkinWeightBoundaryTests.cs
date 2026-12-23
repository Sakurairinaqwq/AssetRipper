using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Numerics;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.SubMesh;
using SharpGLTF.Geometry;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using System.Numerics;
using System.Reflection;

namespace AssetRipper.Tests;

internal sealed class GlbSkinWeightBoundaryTests
{
	[Test]
	[Arguments("Unnormalized", .5f)]
	[Arguments("Zero", 1f)]
	[Arguments("Negative", .75f)]
	[Arguments("NaN", .75f)]
	[Arguments("Infinity", .75f)]
	[Arguments("NegativeInfinity", .75f)]
	[Arguments("Overflow", .5f)]
	[Arguments("OverflowRatios", .625f)]
	[Arguments("InvalidBones", 0f)]
	public async Task RawSkinWeightsStayFiniteNormalizedAndWithinSkeleton(string scenario, float expectedFirstBoneWeight)
	{
		BoneWeight4 skin = scenario switch
		{
			"Unnormalized" => new(1, 1, 1, 1, 0, 1, 0, 1),
			"Zero" => new(0, 0, 0, 0, 0, 1, 0, 1),
			"Negative" => new(3, -1, 1, 0, 0, 7, 1, 0),
			"NaN" => new(float.NaN, 3, 1, 0, 1, 0, 1, 0),
			"Infinity" => new(3, float.PositiveInfinity, 1, 0, 0, 7, 1, 0),
			"NegativeInfinity" => new(3, float.NegativeInfinity, 1, 0, 0, 7, 1, 0),
			"Overflow" => new(float.MaxValue, float.MaxValue, float.MaxValue, float.MaxValue, 0, 1, 0, 1),
			"OverflowRatios" => new(float.MaxValue, float.MaxValue * .5f, float.MaxValue * .25f, float.MaxValue * .25f, 0, 1, 0, 1),
			"InvalidBones" => new(.25f, .25f, .5f, 0, -1, int.MaxValue, 1, -1),
			_ => throw new ArgumentOutOfRangeException(nameof(scenario)),
		};
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Skin = [skin, skin, skin],
			BindPose = [Matrix4x4.Identity, Matrix4x4.Identity],
		};
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ISubMesh subMesh = collection.CreateMesh().SubMeshes.AddNew();
		new SubMeshData(0, 0, 0, 3, 1, 3, MeshTopology.Triangles, default).CopyTo(subMesh, IndexFormat.UInt16);

		Type builderType = typeof(GlbMeshBuilder).Assembly.GetType("AssetRipper.Export.Modules.Models.GlbSubMeshBuilder", throwOnError: true)!;
		MethodInfo buildSubMeshes = builderType.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
			.Single(method => method.Name == "BuildSubMeshes" && !method.IsGenericMethod && method.GetParameters().Length == 6);
		(ISubMesh, MaterialBuilder)[] entries = [(subMesh, new MaterialBuilder("test"))];
		IMeshBuilder<MaterialBuilder> meshBuilder = (IMeshBuilder<MaterialBuilder>)buildSubMeshes.Invoke(null,
			[new ArraySegment<(ISubMesh, MaterialBuilder)>(entries), true, meshData, Transformation.Identity, Transformation.Identity, 2])!;

		NodeBuilder skeleton = new("Skeleton");
		NodeBuilder firstBone = skeleton.CreateNode("FirstBone");
		NodeBuilder secondBone = skeleton.CreateNode("SecondBone");
		SceneBuilder scene = new();
		scene.AddSkinnedMesh(meshBuilder, (firstBone, Matrix4x4.Identity), (secondBone, Matrix4x4.Identity));
		var primitive = scene.ToGltf2().LogicalNodes.Single(node => node.Skin is not null).Mesh!.Primitives.Single();
		Vector4[] joints = primitive.GetVertexAccessor("JOINTS_0").AsVector4Array().ToArray();
		Vector4[] weights = primitive.GetVertexAccessor("WEIGHTS_0").AsVector4Array().ToArray();
		await Assert.That(joints.Length).IsEqualTo(3);
		await Assert.That(weights.Length).IsEqualTo(3);
		for (int vertex = 0; vertex < weights.Length; vertex++)
		{
			float sum = 0;
			float firstBoneWeight = 0;
			for (int influence = 0; influence < 4; influence++)
			{
				float joint = joints[vertex][influence];
				float weight = weights[vertex][influence];
				await Assert.That(float.IsFinite(joint) && joint >= 0 && joint < 2 && joint == MathF.Truncate(joint)).IsTrue();
				await Assert.That(float.IsFinite(weight) && weight >= 0).IsTrue();
				sum += weight;
				if (joint == 0)
				{
					firstBoneWeight += weight;
				}
			}
			await Assert.That(Math.Abs(sum - 1)).IsLessThan(1e-5f);
			if (Math.Abs(firstBoneWeight - expectedFirstBoneWeight) >= 1e-5f)
			{
				throw new InvalidOperationException($"{scenario} expected first bone weight {expectedFirstBoneWeight}, got {firstBoneWeight} from joints {joints[vertex]} and weights {weights[vertex]}.");
			}
		}
	}
}
