using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Generics;
using AssetRipper.Export.Modules.Textures;
using AssetRipper.Numerics;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_1;
using AssetRipper.SourceGenerated.Classes.ClassID_18;
using AssetRipper.SourceGenerated.Classes.ClassID_2;
using AssetRipper.SourceGenerated.Classes.ClassID_21;
using AssetRipper.SourceGenerated.Classes.ClassID_25;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_33;
using AssetRipper.SourceGenerated.Classes.ClassID_137;
using AssetRipper.SourceGenerated.Classes.ClassID_4;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.PPtr_Material;
using AssetRipper.SourceGenerated.Subclasses.SubMesh;
using AssetRipper.SourceGenerated.Subclasses.UnityTexEnv;
using SharpGLTF.Geometry;
using SharpGLTF.Materials;
using SharpGLTF.Memory;
using SharpGLTF.Scenes;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace AssetRipper.Export.Modules.Models;

public static class GlbLevelBuilder
{
	public static SceneBuilder Build(IEnumerable<IUnityObjectBase> assets, bool isScene)
	{
		SceneBuilder sceneBuilder = new();
		BuildParameters parameters = new BuildParameters(isScene);

		HashSet<IUnityObjectBase> exportedAssets = new();

		foreach (IUnityObjectBase asset in assets)
		{
			if (!exportedAssets.Contains(asset) && asset is IGameObject or IComponent)
			{
				if (!TryGetRoot(asset, out IGameObject? root))
				{
					continue;
				}

				AddGameObjectToScene(sceneBuilder, parameters, null, Transformation.Identity, Transformation.Identity, root.GetTransform());

				foreach (IEditorExtension exportedAsset in root.FetchHierarchy())
				{
					exportedAssets.Add(exportedAsset);
				}
			}
		}

		// Render after all transforms have been registered. Bone transforms may
		// belong to a later sibling or another hierarchy in the input set.
		foreach (PendingRenderer pendingRenderer in parameters.PendingRenderers)
		{
			AddGameObjectRendererToScene(sceneBuilder, parameters, pendingRenderer);
		}

		return sceneBuilder;
	}

	private static void AddGameObjectToScene(SceneBuilder sceneBuilder, BuildParameters parameters, NodeBuilder? parentNode, Transformation parentGlobalTransform, Transformation parentGlobalInverseTransform, ITransform transform)
	{
		IGameObject? gameObject = transform.GameObject_C4P;
		if (gameObject is null || !parameters.VisitedTransforms.Add(transform))
		{
			return;
		}

		// Invalid positions use zero, invalid scale axes use one, and invalid
		// quaternion components use their identity values. Finite zero scales are
		// retained because they represent a valid collapsed transform in Unity.
		Vector3 localPosition = ReplaceNonFiniteComponents(transform.LocalPosition_C4.CastToStruct(), Vector3.Zero);
		Quaternion localRotation = NormalizeOrIdentity(transform.LocalRotation_C4.CastToStruct());
		Vector3 localScale = ReplaceNonFiniteComponents(transform.LocalScale_C4.CastToStruct(), Vector3.One);
		Transformation localTransform = Transformation.Create(localPosition, localRotation, localScale);
		Transformation localInverseTransform = CreateFiniteInverse(localPosition, localRotation, localScale);
		Transformation globalTransform = localTransform * parentGlobalTransform;
		Transformation globalInverseTransform = parentGlobalInverseTransform * localInverseTransform;

		NodeBuilder node = parentNode is null ? new NodeBuilder(gameObject.Name) : parentNode.CreateNode(gameObject.Name);
		parameters.TransformNodes[transform] = node;
		if (parentNode is not null || parameters.IsScene)
		{
			node.LocalTransform = new SharpGLTF.Transforms.AffineTransform(
				localScale,//Scaling is the same in both coordinate systems
				GlbCoordinateConversion.ToGltfQuaternionConvert(localRotation),
				GlbCoordinateConversion.ToGltfVector3Convert(localPosition));
		}
		sceneBuilder.AddNode(node);

		foreach (ITransform childTransform in transform.Children_C4P.WhereNotNull())
		{
			AddGameObjectToScene(sceneBuilder, parameters, node, localTransform * parentGlobalTransform, parentGlobalInverseTransform * localInverseTransform, childTransform);
		}

		parameters.PendingRenderers.Add(new PendingRenderer(gameObject, node, globalTransform, globalInverseTransform));
	}

	private static void AddGameObjectRendererToScene(SceneBuilder sceneBuilder, BuildParameters parameters, PendingRenderer pendingRenderer)
	{
		IGameObject gameObject = pendingRenderer.GameObject;
		NodeBuilder node = pendingRenderer.Node;
		if (gameObject.TryGetComponent(out ISkinnedMeshRenderer? skinnedRenderer)
			&& skinnedRenderer.MeshP is { } skinnedMesh
			&& parameters.TryGetOrMakeMeshData(skinnedMesh, out MeshData skinnedMeshData))
		{
			int[] subsetIndices = GetSubsetIndices(skinnedRenderer, skinnedMesh.SubMeshes.Count);
			AddSkinnedMeshToScene(sceneBuilder, parameters, node, skinnedRenderer, skinnedMesh, skinnedMeshData, subsetIndices, new MaterialList(skinnedRenderer));
		}
		else if (gameObject.TryGetComponent(out IMeshFilter? meshFilter)
			&& meshFilter.TryGetMesh(out IMesh? mesh)
			&& mesh.IsSet()
			&& parameters.TryGetOrMakeMeshData(mesh, out MeshData meshData))
		{
			if (gameObject.TryGetComponent(out IRenderer? meshRenderer))
			{
				if (ReferencesDynamicMesh(meshRenderer))
				{
					AddDynamicMeshToScene(sceneBuilder, parameters, node, mesh, meshData, new MaterialList(meshRenderer));
				}
				else
				{
					int[] subsetIndices = GetSubsetIndices(meshRenderer, mesh.SubMeshes.Count);
					bool isStaticBatched = meshRenderer.Has_StaticBatchInfo_C25() && meshRenderer.StaticBatchInfo_C25.SubMeshCount > 0;
					Transformation geometryTransform = isStaticBatched ? pendingRenderer.GlobalInverseTransform : Transformation.Identity;
					Transformation geometryInverseTransform = isStaticBatched ? pendingRenderer.GlobalTransform : Transformation.Identity;
					AddStaticMeshToScene(sceneBuilder, parameters, node, mesh, meshData, subsetIndices, new MaterialList(meshRenderer), geometryTransform, geometryInverseTransform);
				}
			}
		}
	}

	private static void AddSkinnedMeshToScene(
		SceneBuilder sceneBuilder,
		BuildParameters parameters,
		NodeBuilder node,
		ISkinnedMeshRenderer renderer,
		IMesh mesh,
		MeshData meshData,
		int[] subsetIndices,
		MaterialList materialList)
	{
		(ISubMesh, MaterialBuilder)[] subMeshArray = ArrayPool<(ISubMesh, MaterialBuilder)>.Shared.Rent(subsetIndices.Length);
		try
		{
			AccessListBase<ISubMesh> subMeshes = mesh.SubMeshes;
			int validSubMeshCount = 0;
			for (int i = 0; i < subsetIndices.Length; i++)
			{
				int subMeshIndex = subsetIndices[i];
				if (subMeshIndex < 0 || subMeshIndex >= subMeshes.Count)
				{
					continue;
				}
				subMeshArray[validSubMeshCount++] = (subMeshes[subMeshIndex], parameters.GetOrMakeMaterial(materialList[i]));
			}

			ArraySegment<(ISubMesh, MaterialBuilder)> arraySegment = new(subMeshArray, 0, validSubMeshCount);
			if (!meshData.HasSkin || renderer.BonesP.Count == 0 || !TryGetSkinJoints(renderer, meshData, parameters.TransformNodes, out (NodeBuilder, Matrix4x4)[] joints))
			{
				// Preserve skinned geometry when a malformed renderer has no resolvable skeleton.
				// A rigid fallback is preferable to silently dropping the mesh.
				IMeshBuilder<MaterialBuilder> rigidBuilder = GlbSubMeshBuilder.BuildSubMeshes(
					arraySegment,
					mesh.Is16BitIndices(),
					meshData with { Skin = null },
					Transformation.Identity,
					Transformation.Identity);
				sceneBuilder.AddRigidMesh(rigidBuilder, node);
				return;
			}

			IMeshBuilder<MaterialBuilder> skinnedBuilder = GlbSubMeshBuilder.BuildSubMeshes(
				arraySegment,
				mesh.Is16BitIndices(),
				meshData,
				Transformation.Identity,
				Transformation.Identity,
				renderer.BonesP.Count);
			InstanceBuilder instance = sceneBuilder.AddSkinnedMesh(skinnedBuilder, joints);
			instance.Content.Name = node.Name;
		}
		finally
		{
			ArrayPool<(ISubMesh, MaterialBuilder)>.Shared.Return(subMeshArray, clearArray: true);
		}
	}

	private static bool TryGetSkinJoints(
		ISkinnedMeshRenderer renderer,
		MeshData meshData,
		IReadOnlyDictionary<ITransform, NodeBuilder> transformNodes,
		out (NodeBuilder, Matrix4x4)[] joints)
	{
		joints = new (NodeBuilder, Matrix4x4)[renderer.BonesP.Count];
		for (int i = 0; i < renderer.BonesP.Count; i++)
		{
			ITransform? bone = renderer.BonesP[i];
			if (bone is null || !transformNodes.TryGetValue(bone, out NodeBuilder? node))
			{
				joints = [];
				return false;
			}

			Matrix4x4 bindPose = meshData.BindPose is { Length: > 0 } bindPoses && i < bindPoses.Length
				? bindPoses[i]
				: Matrix4x4.Identity;
			joints[i] = (node, ConvertBindPoseToGltf(bindPose));
		}
		return true;
	}

	private static Matrix4x4 ConvertBindPoseToGltf(Matrix4x4 unityMatrix)
	{
		// Replace only malformed elements. An affected joint keeps its valid translation
		// and basis values, while other bind poses remain completely unchanged.
		unityMatrix = ReplaceNonFiniteComponents(unityMatrix, Matrix4x4.Identity);
		Matrix4x4 conversion = new Matrix4x4(-1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
		return conversion * unityMatrix * conversion;
	}

	private static Matrix4x4 ReplaceNonFiniteComponents(Matrix4x4 value, Matrix4x4 fallback) => new(
		FiniteOrFallback(value.M11, fallback.M11), FiniteOrFallback(value.M12, fallback.M12), FiniteOrFallback(value.M13, fallback.M13), FiniteOrFallback(value.M14, fallback.M14),
		FiniteOrFallback(value.M21, fallback.M21), FiniteOrFallback(value.M22, fallback.M22), FiniteOrFallback(value.M23, fallback.M23), FiniteOrFallback(value.M24, fallback.M24),
		FiniteOrFallback(value.M31, fallback.M31), FiniteOrFallback(value.M32, fallback.M32), FiniteOrFallback(value.M33, fallback.M33), FiniteOrFallback(value.M34, fallback.M34),
		FiniteOrFallback(value.M41, fallback.M41), FiniteOrFallback(value.M42, fallback.M42), FiniteOrFallback(value.M43, fallback.M43), FiniteOrFallback(value.M44, fallback.M44));

	private static float FiniteOrFallback(float value, float fallback) => float.IsFinite(value) ? value : fallback;

	private static Transformation CreateFiniteInverse(Vector3 position, Quaternion rotation, Vector3 scale)
	{
		Vector3 inverseScale = new(InvertOrZero(scale.X), InvertOrZero(scale.Y), InvertOrZero(scale.Z));
		Quaternion inverseRotation = rotation.LengthSquared() <= 1e-20f ? Quaternion.Identity : Quaternion.Inverse(rotation);
		Matrix4x4 inverseMatrix = Matrix4x4.CreateTranslation(-position)
			* Matrix4x4.CreateFromQuaternion(inverseRotation)
			* Matrix4x4.CreateScale(inverseScale);
		return new Transformation(inverseMatrix);

		static float InvertOrZero(float value)
		{
			if (value == 0)
			{
				return 0;
			}
			float inverse = 1 / value;
			return float.IsFinite(inverse) ? inverse : 0;
		}
	}

	private static Vector3 ReplaceNonFiniteComponents(Vector3 value, Vector3 fallback) => new(
		float.IsFinite(value.X) ? value.X : fallback.X,
		float.IsFinite(value.Y) ? value.Y : fallback.Y,
		float.IsFinite(value.Z) ? value.Z : fallback.Z);

	private static Quaternion NormalizeOrIdentity(Quaternion value)
	{
		// Preserve valid neighboring components when one component is corrupt, then
		// normalize the resulting quaternion so the emitted rotation stays finite.
		value = new Quaternion(
			FiniteOrFallback(value.X, 0),
			FiniteOrFallback(value.Y, 0),
			FiniteOrFallback(value.Z, 0),
			FiniteOrFallback(value.W, 1));
		float maximumComponent = MathF.Max(MathF.Max(MathF.Abs(value.X), MathF.Abs(value.Y)), MathF.Max(MathF.Abs(value.Z), MathF.Abs(value.W)));
		if (maximumComponent <= 1e-20f)
		{
			return Quaternion.Identity;
		}

		Quaternion scaled = new(value.X / maximumComponent, value.Y / maximumComponent, value.Z / maximumComponent, value.W / maximumComponent);
		float lengthSquared = scaled.LengthSquared();
		return float.IsFinite(lengthSquared) && lengthSquared > 0
			? Quaternion.Normalize(scaled)
			: Quaternion.Identity;
	}

	private static void AddDynamicMeshToScene(SceneBuilder sceneBuilder, BuildParameters parameters, NodeBuilder node, IMesh mesh, MeshData meshData, MaterialList materialList)
	{
		AccessListBase<ISubMesh> subMeshes = mesh.SubMeshes;
		(ISubMesh, MaterialBuilder)[] subMeshArray = ArrayPool<(ISubMesh, MaterialBuilder)>.Shared.Rent(subMeshes.Count);
		try
		{
			for (int i = 0; i < subMeshes.Count; i++)
			{
				MaterialBuilder materialBuilder = parameters.GetOrMakeMaterial(materialList[i]);
				subMeshArray[i] = (subMeshes[i], materialBuilder);
			}
			ArraySegment<(ISubMesh, MaterialBuilder)> arraySegment = new(subMeshArray, 0, subMeshes.Count);
			IMeshBuilder<MaterialBuilder> subMeshBuilder = GlbSubMeshBuilder.BuildSubMeshes(arraySegment, mesh.Is16BitIndices(), meshData, Transformation.Identity, Transformation.Identity);
			sceneBuilder.AddRigidMesh(subMeshBuilder, node);
		}
		finally
		{
			ArrayPool<(ISubMesh, MaterialBuilder)>.Shared.Return(subMeshArray, clearArray: true);
		}
	}

	private static void AddStaticMeshToScene(SceneBuilder sceneBuilder, BuildParameters parameters, NodeBuilder node, IMesh mesh, MeshData meshData, int[] subsetIndices, MaterialList materialList, Transformation geometryTransform, Transformation geometryInverseTransform)
	{
		(ISubMesh, MaterialBuilder)[] subMeshArray = ArrayPool<(ISubMesh, MaterialBuilder)>.Shared.Rent(subsetIndices.Length);
		try
		{
			AccessListBase<ISubMesh> subMeshes = mesh.SubMeshes;
			int validSubMeshCount = 0;
			for (int i = 0; i < subsetIndices.Length; i++)
			{
				int subMeshIndex = subsetIndices[i];
				if (subMeshIndex < 0 || subMeshIndex >= subMeshes.Count)
				{
					continue;
				}
				// Renderer material lists can be shorter than subset lists. Missing
				// material slots use the default material while preserving subset order.
				MaterialBuilder materialBuilder = parameters.GetOrMakeMaterial(materialList[i]);
				subMeshArray[validSubMeshCount++] = (subMeshes[subMeshIndex], materialBuilder);
			}
			ArraySegment<(ISubMesh, MaterialBuilder)> arraySegment = new ArraySegment<(ISubMesh, MaterialBuilder)>(subMeshArray, 0, validSubMeshCount);
			IMeshBuilder<MaterialBuilder> subMeshBuilder = GlbSubMeshBuilder.BuildSubMeshes(arraySegment, mesh.Is16BitIndices(), meshData, geometryTransform, geometryInverseTransform);
			sceneBuilder.AddRigidMesh(subMeshBuilder, node);
		}
		finally
		{
			ArrayPool<(ISubMesh, MaterialBuilder)>.Shared.Return(subMeshArray, clearArray: true);
		}
	}

	private static bool TryGetRoot(IUnityObjectBase asset, [NotNullWhen(true)] out IGameObject? root)
	{
		switch (asset)
		{
			case IGameObject gameObject:
				root = gameObject.GetRoot();
				return true;
			case IComponent component when component.GameObject_C2P is { } gameObject:
				root = gameObject.GetRoot();
				return true;
			default:
				root = null;
				return false;
		}
	}

	private static bool ReferencesDynamicMesh(IRenderer renderer)
	{
		return renderer.Has_StaticBatchInfo_C25() && renderer.StaticBatchInfo_C25.SubMeshCount == 0
			|| renderer.Has_SubsetIndices_C25() && renderer.SubsetIndices_C25.Count == 0;
	}

	private static int[] GetSubsetIndices(IRenderer renderer, int subMeshCount)
	{
		if (renderer.Has_SubsetIndices_C25() && renderer.SubsetIndices_C25.Count > 0)
		{
			return renderer.SubsetIndices_C25.Select(i => i <= int.MaxValue ? (int)i : -1).ToArray();
		}
		else if (renderer.Has_StaticBatchInfo_C25() && renderer.StaticBatchInfo_C25.SubMeshCount > 0)
		{
			int firstSubMesh = renderer.StaticBatchInfo_C25.FirstSubMesh;
			int staticBatchSubMeshCount = renderer.StaticBatchInfo_C25.SubMeshCount;
			if (firstSubMesh < 0 || staticBatchSubMeshCount <= 0 || firstSubMesh >= subMeshCount)
			{
				return [];
			}

			int validSubMeshCount = Math.Min(staticBatchSubMeshCount, subMeshCount - firstSubMesh);
			return Enumerable.Range(firstSubMesh, validSubMeshCount).ToArray();
		}
		else
		{
			return Enumerable.Range(0, subMeshCount).ToArray();
		}
	}

	private readonly record struct BuildParameters(
		MaterialBuilder DefaultMaterial,
		Dictionary<ITexture2D, MemoryImage> ImageCache,
		Dictionary<IMaterial, MaterialBuilder> MaterialCache,
		Dictionary<IMesh, MeshData> MeshCache,
		Dictionary<ITransform, NodeBuilder> TransformNodes,
		HashSet<ITransform> VisitedTransforms,
		List<PendingRenderer> PendingRenderers,
		bool IsScene)
	{
		public BuildParameters(bool isScene) : this(new MaterialBuilder("DefaultMaterial"), new(), new(), new(), new(), new(), new(), isScene) { }
		public bool TryGetOrMakeMeshData(IMesh mesh, out MeshData meshData)
		{
			if (MeshCache.TryGetValue(mesh, out meshData))
			{
				return true;
			}
			else if (MeshData.TryMakeFromMesh(mesh, out meshData))
			{
				MeshCache.Add(mesh, meshData);
				return true;
			}
			return false;
		}

		public MaterialBuilder GetOrMakeMaterial(IMaterial? material)
		{
			if (material is null)
			{
				return DefaultMaterial;
			}
			if (!MaterialCache.TryGetValue(material, out MaterialBuilder? materialBuilder))
			{
				materialBuilder = MakeMaterialBuilder(material);
				MaterialCache.Add(material, materialBuilder);
			}
			return materialBuilder;
		}

		public bool TryGetOrMakeImage(ITexture2D texture, out MemoryImage image)
		{
			if (!ImageCache.TryGetValue(texture, out image))
			{
				if (TextureConverter.TryConvertToBitmap(texture, out DirectBitmap bitmap))
				{
					using MemoryStream memoryStream = new();
					bitmap.SaveAsPng(memoryStream);
					image = new MemoryImage(memoryStream.ToArray());
					ImageCache.Add(texture, image);
					return true;
				}
				return false;
			}
			else
			{
				return true;
			}
		}

		private MaterialBuilder MakeMaterialBuilder(IMaterial material)
		{
			MaterialBuilder materialBuilder = new MaterialBuilder(material.Name);
			GlbMaterialProperties.GetTextures(material, out ITexture2D? mainTexture, out ITexture2D? normalTexture);
			if (mainTexture is not null && TryGetOrMakeImage(mainTexture, out MemoryImage mainImage))
			{
				materialBuilder.WithBaseColor(mainImage);
			}
			if (GlbMaterialProperties.TryGetBaseColor(material, out Vector4 baseColor)
				&& float.IsFinite(baseColor.X) && float.IsFinite(baseColor.Y) && float.IsFinite(baseColor.Z) && float.IsFinite(baseColor.W))
			{
				materialBuilder.WithBaseColor(Vector4.Clamp(baseColor, Vector4.Zero, Vector4.One));
			}
			if (normalTexture is not null && TryGetOrMakeImage(normalTexture, out MemoryImage normalImage))
			{
				materialBuilder.WithNormal(normalImage);
			}
			return materialBuilder;
		}
	}

	private readonly record struct PendingRenderer(IGameObject GameObject, NodeBuilder Node, Transformation GlobalTransform, Transformation GlobalInverseTransform);

	private readonly struct MaterialList
	{
		private readonly AccessListBase<IPPtr_Material> materials;
		private readonly AssetCollection file;

		private MaterialList(AccessListBase<IPPtr_Material> materials, AssetCollection file)
		{
			this.materials = materials;
			this.file = file;
		}

		public MaterialList(IRenderer renderer) : this(renderer.Materials_C25, renderer.Collection) { }

		public int Count => materials.Count;

		public IMaterial? this[int index]
		{
			get
			{
				if ((uint)index >= (uint)materials.Count)
				{
					return null;
				}
				return materials[index].TryGetAsset(file);
			}
		}
	}
}
