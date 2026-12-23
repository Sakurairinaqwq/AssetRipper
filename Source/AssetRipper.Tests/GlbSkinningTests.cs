using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Numerics;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Classes.ClassID_137;
using AssetRipper.SourceGenerated.Enums;
using AssetRipper.SourceGenerated.Extensions;
using SharpGLTF.Scenes;
using System.Numerics;

namespace AssetRipper.Tests;

internal sealed class GlbSkinningTests
{
	[Test]
	public async Task OrphanedComponentDoesNotAbortGlbExport()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITransform orphanedTransform = collection.CreateTransform();

		SceneBuilder scene = GlbLevelBuilder.Build([orphanedTransform], isScene: true);
		await Assert.That(scene.ToGltf2().LogicalNodes.Count).IsEqualTo(0);
	}

	[Test]
	[Arguments(0)]
	[Arguments(2)]
	public async Task SkinnedMeshRendererProducesGltfSkinAndJointAttributes(int staticBatchSubMeshCount)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		root.Name = "Root";
		ITransform rootTransform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, rootTransform);
		rootTransform.GameObject_C4P = root;
		rootTransform.InitializeDefault();

		IGameObject meshObject = collection.CreateGameObject();
		meshObject.Name = "SkinnedMesh";
		ITransform meshTransform = collection.CreateTransform();
		meshObject.AddComponent(ClassIDType.Transform, meshTransform);
		meshTransform.GameObject_C4P = meshObject;
		meshTransform.InitializeDefault();
		meshTransform.Father_C4P = rootTransform;
		rootTransform.Children_C4P.Add(meshTransform);

		IGameObject boneObject = collection.CreateGameObject();
		boneObject.Name = "Bone";
		ITransform boneTransform = collection.CreateTransform();
		boneObject.AddComponent(ClassIDType.Transform, boneTransform);
		boneTransform.GameObject_C4P = boneObject;
		boneTransform.InitializeDefault();
		boneTransform.Father_C4P = rootTransform;
		rootTransform.Children_C4P.Add(boneTransform);

		IGameObject secondBoneObject = collection.CreateGameObject();
		secondBoneObject.Name = "SecondBone";
		ITransform secondBoneTransform = collection.CreateTransform();
		secondBoneObject.AddComponent(ClassIDType.Transform, secondBoneTransform);
		secondBoneTransform.GameObject_C4P = secondBoneObject;
		secondBoneTransform.InitializeDefault();
		secondBoneTransform.Father_C4P = rootTransform;
		rootTransform.Children_C4P.Add(secondBoneTransform);
		// Corrupt child references must not create a cycle in the exported node graph.
		secondBoneTransform.Children_C4P.Add(rootTransform);

		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Skin =
			[
				new BoneWeight4(1, 0, 0, 0, 0, 0, 0, 0),
				new BoneWeight4(1, 0, 0, 0, 1, 0, 0, 0),
				new BoneWeight4(.25f, .75f, 0, 0, 0, 1, 0, 0),
			],
			BindPose = [Matrix4x4.CreateTranslation(-2, 3, -4), Matrix4x4.CreateTranslation(5, -6, 7)],
		};
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(meshData);
		if (!MeshData.TryMakeFromMesh(mesh, out MeshData recoveredMeshData))
		{
			throw new InvalidOperationException("The test mesh could not be read back.");
		}
		await Assert.That(recoveredMeshData.HasSkin).IsTrue();

		ISkinnedMeshRenderer renderer = collection.CreateSkinnedMeshRenderer();
		renderer.MeshP = mesh;
		renderer.BonesP.Add(boneTransform);
		renderer.BonesP.Add(secondBoneTransform);
		if (renderer.Has_StaticBatchInfo_C25())
		{
			renderer.StaticBatchInfo_C25.SubMeshCount = (ushort)staticBatchSubMeshCount;
		}
		meshObject.AddComponent(ClassIDType.SkinnedMeshRenderer, renderer);
		renderer.GameObject_C2P = meshObject;

		SceneBuilder scene = GlbLevelBuilder.Build([root], isScene: true);
		var model = scene.ToGltf2();

		await Assert.That(model.LogicalSkins.Count).IsEqualTo(1);
		var skin = model.LogicalSkins[0];
		await Assert.That(skin.JointsCount).IsEqualTo(2);
		await Assert.That(model.LogicalNodes.Count).IsEqualTo(5);
		await Assert.That(skin.GetJoint(0).Item1.Name).IsEqualTo("Bone");
		await Assert.That(skin.GetJoint(1).Item1.Name).IsEqualTo("SecondBone");
		await Assert.That(skin.GetJoint(0).Item2).IsEqualTo(Matrix4x4.CreateTranslation(2, 3, -4));
		await Assert.That(skin.GetJoint(1).Item2).IsEqualTo(Matrix4x4.CreateTranslation(-5, -6, 7));
		var meshNode = model.LogicalNodes.Single(node => node.Skin is not null);
		await Assert.That(ReferenceEquals(meshNode.Skin, skin)).IsTrue();
		var primitive = meshNode.Mesh!.Primitives.Single();
		Vector4[] joints = primitive.GetVertexAccessor("JOINTS_0").AsVector4Array().ToArray();
		Vector4[] weights = primitive.GetVertexAccessor("WEIGHTS_0").AsVector4Array().ToArray();
		await Assert.That(joints.Length).IsEqualTo(3);
		await Assert.That(weights.Length).IsEqualTo(3);
		await Assert.That(joints.Zip(weights).All(pair => Math.Abs(pair.Second.X + pair.Second.Y + pair.Second.Z + pair.Second.W - 1) < 1e-5f)).IsTrue();
		List<(float Joint, float Weight)> influences = joints.Zip(weights)
			.SelectMany(pair => new[]
			{
				(Joint: pair.First.X, Weight: pair.Second.X),
				(Joint: pair.First.Y, Weight: pair.Second.Y),
				(Joint: pair.First.Z, Weight: pair.Second.Z),
				(Joint: pair.First.W, Weight: pair.Second.W),
			})
			.Where(influence => influence.Weight > 0)
			.ToList();
		await Assert.That(influences.Count(influence => influence.Joint == 0 && Math.Abs(influence.Weight - 1) < 1e-5f)).IsEqualTo(1);
		await Assert.That(influences.Count(influence => influence.Joint == 1 && Math.Abs(influence.Weight - 1) < 1e-5f)).IsEqualTo(1);
		await Assert.That(influences.Count(influence => influence.Joint == 0 && Math.Abs(influence.Weight - .25f) < .02f)).IsEqualTo(1);
		await Assert.That(influences.Count(influence => influence.Joint == 1 && Math.Abs(influence.Weight - .75f) < .02f)).IsEqualTo(1);
	}

	[Test]
	public async Task InvalidSkinJointInfluencesAreRemovedAndRemainingWeightsRenormalized()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IGameObject root = collection.CreateGameObject();
		root.Name = "Root";
		ITransform rootTransform = collection.CreateTransform();
		root.AddComponent(ClassIDType.Transform, rootTransform);
		rootTransform.GameObject_C4P = root;
		rootTransform.InitializeDefault();

		IGameObject meshObject = collection.CreateGameObject();
		meshObject.Name = "SkinnedMesh";
		ITransform meshTransform = collection.CreateTransform();
		meshObject.AddComponent(ClassIDType.Transform, meshTransform);
		meshTransform.GameObject_C4P = meshObject;
		meshTransform.InitializeDefault();
		meshTransform.Father_C4P = rootTransform;
		rootTransform.Children_C4P.Add(meshTransform);

		IGameObject boneObject = collection.CreateGameObject();
		boneObject.Name = "Bone";
		ITransform boneTransform = collection.CreateTransform();
		boneObject.AddComponent(ClassIDType.Transform, boneTransform);
		boneTransform.GameObject_C4P = boneObject;
		boneTransform.InitializeDefault();
		boneTransform.Father_C4P = rootTransform;
		rootTransform.Children_C4P.Add(boneTransform);

		BoneWeight4 invalidInfluence = new(.4f, .6f, 0, 0, 0, 99, 0, 0);
		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh() with
		{
			Skin = [invalidInfluence, invalidInfluence, invalidInfluence],
			BindPose = [Matrix4x4.Identity],
		});
		ISkinnedMeshRenderer renderer = collection.CreateSkinnedMeshRenderer();
		renderer.MeshP = mesh;
		renderer.BonesP.Add(boneTransform);
		meshObject.AddComponent(ClassIDType.SkinnedMeshRenderer, renderer);
		renderer.GameObject_C2P = meshObject;

		var model = GlbLevelBuilder.Build([root], isScene: true).ToGltf2();
		var primitive = model.LogicalNodes.Single(node => node.Skin is not null).Mesh!.Primitives.Single();
		Vector4[] joints = primitive.GetVertexAccessor("JOINTS_0").AsVector4Array().ToArray();
		Vector4[] weights = primitive.GetVertexAccessor("WEIGHTS_0").AsVector4Array().ToArray();

		await Assert.That(joints.Length).IsEqualTo(3);
		await Assert.That(joints.All(joint => joint.X == 0 && joint.Y == 0 && joint.Z == 0 && joint.W == 0)).IsTrue();
		await Assert.That(weights.All(weight => Math.Abs(weight.X - 1) < 1e-5f && weight.Y == 0 && weight.Z == 0 && weight.W == 0)).IsTrue();
	}
}
