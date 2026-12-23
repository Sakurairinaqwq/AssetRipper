using AssetRipper.Assets.Generics;
using AssetRipper.SourceGenerated.Classes.ClassID_156;
using AssetRipper.SourceGenerated.Extensions;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using System.Numerics;

namespace AssetRipper.Export.Modules.Models;

public static class GlbTerrainBuilder
{
	public static SceneBuilder Build(ITerrainData terrain)
	{
		SceneBuilder sceneBuilder = new();
		AddTerrainToSceneBuilder(sceneBuilder, terrain);
		return sceneBuilder;
	}

	private static void AddTerrainToSceneBuilder(SceneBuilder sceneBuilder, ITerrainData terrain)
	{
		int tw = terrain.Heightmap.GetWidth();
		int th = terrain.Heightmap.GetHeight();
		AssetList<short> heights = terrain.Heightmap.Heights;
		if (tw <= 0 || th <= 0 || (long)tw * th > heights.Count)
		{
			return;
		}

		MaterialBuilder material = new MaterialBuilder("DefaultMaterial");
		MeshBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty> meshBuilder = new();
		PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexTexture1, VertexEmpty> primitiveBuilder = meshBuilder.UsePrimitive(material);

		Vector3 meshScale = terrain.Heightmap.Scale.CastToStruct();
		meshScale = new Vector3(
			FiniteOrFallback(meshScale.X, 1),
			FiniteOrFallback(meshScale.Y, 1),
			FiniteOrFallback(meshScale.Z, 1));
		Vector2 uvScale = new Vector2(tw > 1 ? 1f / (tw - 1) : 0, th > 1 ? 1f / (th - 1) : 0);

		int w = tw;
		int h = th;

		int startX = 0;
		int startY = 0;

		float[,] tData = GetHeights(terrain);

		VertexBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty>[] vertices = new VertexBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty>[w * h];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				Vector3 pos = new Vector3(-(startX + x), tData[startX + x, startY + y], startY + y) * meshScale;
				pos = ReplaceNonFiniteComponents(pos, Vector3.Zero);
				Vector3 normal = GetNormal(tData, startX + x, startY + y, meshScale);
				Vector2 uv = new Vector2(x, y) * uvScale;
				vertices[y * w + x] = new VertexBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty>(new VertexPositionNormal(pos, normal), new VertexTexture1(uv));
			}
		}

		for (int y = 0; y < h - 1; y++)
		{
			for (int x = 0; x < w - 1; x++)
			{
				primitiveBuilder.AddTriangle(
					vertices[y * w + x],
					vertices[y * w + x + 1],
					vertices[(y + 1) * w + x]);
				primitiveBuilder.AddTriangle(
					vertices[(y + 1) * w + x],
					vertices[y * w + x + 1],
					vertices[(y + 1) * w + x + 1]);
			}
		}

		NodeBuilder nodeBuilder = new NodeBuilder(terrain.Name);
		sceneBuilder.AddRigidMesh(meshBuilder, nodeBuilder);
	}

	private static float[,] GetHeights(ITerrainData terrain)
	{
		int width = terrain.Heightmap.GetWidth();
		int height = terrain.Heightmap.GetHeight();
		AssetList<short> heights = terrain.Heightmap.Heights;
		float[,] result = new float[width, height];
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				// Unity stores normalized 16-bit height samples in signed storage. Preserve
				// their bit pattern as UInt16 before normalizing to the TerrainData 0..1 range.
				result[x, y] = (float)unchecked((ushort)heights[x + y * width]) / (1 << 16);
			}
		}
		return result;
	}

	private static Vector3 GetNormal(float[,] heights, int x, int y, Vector3 scale)
	{
		int left = Math.Max(x - 1, 0);
		int right = Math.Min(x + 1, heights.GetLength(0) - 1);
		int up = Math.Max(y - 1, 0);
		int down = Math.Min(y + 1, heights.GetLength(1) - 1);

		Vector3 tangentX = new(
			-(right - left) * scale.X,
			(heights[right, y] - heights[left, y]) * scale.Y,
			0);
		Vector3 tangentZ = new(
			0,
			(heights[x, down] - heights[x, up]) * scale.Y,
			(down - up) * scale.Z);
		Vector3 normal = Vector3.Cross(tangentX, tangentZ);
		float lengthSquared = normal.LengthSquared();
		if (!float.IsFinite(lengthSquared) || lengthSquared <= 1e-20f)
		{
			return Vector3.UnitY;
		}

		normal /= MathF.Sqrt(lengthSquared);
		return ReplaceNonFiniteComponents(normal, Vector3.UnitY);
	}

	private static float FiniteOrFallback(float value, float fallback) => float.IsFinite(value) ? value : fallback;

	private static Vector3 ReplaceNonFiniteComponents(Vector3 value, Vector3 fallback) => new(
		float.IsFinite(value.X) ? value.X : fallback.X,
		float.IsFinite(value.Y) ? value.Y : fallback.Y,
		float.IsFinite(value.Z) ? value.Z : fallback.Z);
}
