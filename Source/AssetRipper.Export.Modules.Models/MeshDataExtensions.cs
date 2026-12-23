using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Export.Modules.Models;

internal static class MeshDataExtensions
{
	public static GlbMeshType GetMeshType(this MeshData mesh)
	{
		GlbMeshType meshType = default;

		if (mesh.HasNormals)
		{
			if (mesh.HasTangents)
			{
				meshType |= GlbMeshType.PositionNormalTangent;
			}
			else
			{
				meshType |= GlbMeshType.PositionNormal;
			}
		}

		// Vertex material types support colors together with at least one texture-coordinate
		// slot, but do not define a color-only variant. Preserve colors on meshes without UVs
		// by using a texture-coordinate layout with the default coordinate supplied for missing UVs.
		// Find the highest valid channel so sparse UV sets keep their original channel indices.
		int uvCount = mesh.HasUV7 ? 8
			: mesh.HasUV6 ? 7
			: mesh.HasUV5 ? 6
			: mesh.HasUV4 ? 5
			: mesh.HasUV3 ? 4
			: mesh.HasUV2 ? 3
			: mesh.HasUV1 ? 2
			: mesh.HasUV0 ? 1
			: 0;
		if (uvCount == 0 && mesh.HasColors)
		{
			uvCount = 1;
		}

		meshType |= uvCount switch
		{
			0 => default,
			1 => GlbMeshType.Texture1,
			2 => GlbMeshType.Texture2,
			_ => GlbMeshType.TextureN,
		};

		if (mesh.HasColors)
		{
			meshType |= GlbMeshType.Color1;
		}

		if (mesh.HasSkin)
		{
			meshType |= GlbMeshType.Joints4;
		}

		return meshType;
	}
}
