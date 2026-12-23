using AssetRipper.Assets.Collections;
using AssetRipper.Export.Modules.Models;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_2;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_21;
using AssetRipper.SourceGenerated.Classes.ClassID_25;
using AssetRipper.SourceGenerated.Classes.ClassID_33;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Extensions;
using SharpGLTF.Materials;
using System.Numerics;

namespace AssetRipper.Tests;

internal sealed class GlbMaterialFidelityTests
{
	[Test]
	public async Task MaterialMainColorFactorIsTransferredToGlbBaseColorChannel()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMaterial material = collection.CreateMaterial();
		IShader shader = collection.CreateShader();
		if (shader.ParsedForm is null)
		{
			throw new InvalidOperationException("The test shader must expose a parsed form.");
		}

		var property = shader.ParsedForm.PropInfo.Props.AddNew();
		property.Name = "_BaseColor";
		property.Type = 0;
		property.Flags = 1u << 8;
		property.DefValue_0_ = .2f;
		property.DefValue_1_ = .3f;
		property.DefValue_2_ = .4f;
		property.DefValue_3_ = .5f;
		material.Shader_C21.SetAsset(collection, shader);

		IGameObject gameObject = collection.CreateGameObject();
		ITransform transform = collection.CreateTransform();
		gameObject.AddComponent(ClassIDType.Transform, transform);
		transform.GameObject_C4P = gameObject;
		transform.InitializeDefault();

		IMesh mesh = collection.CreateMesh();
		mesh.FillWithCompressedMeshData(MeshData.CreateTriangleMesh());
		IMeshFilter filter = collection.CreateMeshFilter();
		filter.MeshP = mesh;
		gameObject.AddComponent(ClassIDType.MeshFilter, filter);
		filter.GameObject_C2P = gameObject;

		IRenderer renderer = collection.CreateMeshRenderer();
		renderer.Materials_C25.AddNew().SetAsset(collection, material);
		gameObject.AddComponent(ClassIDType.MeshRenderer, renderer);
		renderer.GameObject_C2P = gameObject;

		var primitive = GlbLevelBuilder.Build([gameObject], true).Instances
			.Select(instance => instance.Content.GetGeometryAsset())
			.WhereNotNull()
			.SelectMany(geometry => geometry.Primitives)
			.Single();
		await Assert.That(primitive.Material).IsNotNull();
		Vector4 actual = primitive.Material!.GetChannel(KnownChannel.BaseColor).Parameters.CombinedVector;
		await Assert.That(actual).IsEqualTo(new Vector4(.2f, .3f, .4f, .5f));
	}
}
