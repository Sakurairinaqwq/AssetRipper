using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.Numerics;
using System.Numerics;
using System.Reflection;

namespace AssetRipper.Tests;

internal class MeshDataTests
{
	[Test]
	public async Task AccessingNullUV2DoesNotThrow()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			UV2 = null
		};
		await Assert.That(() =>
		{
			meshData.TryGetUV2AtIndex(0);
		}).ThrowsNothing();
	}

	[Test]
	public async Task AccessingEmptyUV2DoesNotThrow()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			UV2 = []
		};
		await Assert.That(() =>
		{
			meshData.TryGetUV2AtIndex(0);
		}).ThrowsNothing();
	}

	[Test]
	public async Task AccessingShortOrOutOfRangeMeshChannelsReturnsDefaults()
	{
		MeshData meshData = MeshData.CreateTriangleMesh() with
		{
			Normals = [new Vector3(1, 2, 3)],
			UV0 = [new Vector2(.25f, .75f)],
			Skin = [new BoneWeight4(1, 0, 0, 0, 0, 0, 0, 0)],
		};

		await Assert.That(meshData.TryGetVertexAtIndex(99)).IsEqualTo(Vector3.Zero);
		await Assert.That(meshData.TryGetNormalAtIndex(1)).IsEqualTo(Vector3.Zero);
		await Assert.That(meshData.TryGetUV0AtIndex(1)).IsEqualTo(Vector2.UnitY);
		await Assert.That(meshData.TryGetSkinAtIndex(1)).IsEqualTo(new BoneWeight4(.25f, .25f, .25f, .25f, 0, 0, 0, 0));
	}

	[Test]
	public async Task BlendShapeFrameEndIndexDoesNotOverflow()
	{
		MethodInfo method = typeof(MeshData).GetMethod("GetBlendShapeEndFrameIndex", BindingFlags.NonPublic | BindingFlags.Static)!;
		int result = (int)method.Invoke(null, [int.MaxValue, int.MaxValue - 10, 100])!;

		await Assert.That(result).IsEqualTo(int.MaxValue);
	}
}
