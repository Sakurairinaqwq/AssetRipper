using AssetRipper.Assets.Collections;
using AssetRipper.Import.AssetCreation;
using AssetRipper.IO.Endian;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.ChannelInfo;
using System.Runtime.CompilerServices;
using System.Numerics;

namespace AssetRipper.Tests;

internal class VertexDataBlobTests
{
	[Test]
	[MatrixDataSource]
	public async Task TriangleMeshIsPreserved([Matrix("3.5", "4", "5", "2017", "2018", "2018.2", "2018.4")] string versionString, EndianType endianType)
	{
		MeshData meshData = MeshData.CreateTriangleMesh();
		UnityVersion version = UnityVersion.Parse(versionString);
		VertexDataBlob vertexDataBlob = VertexDataBlob.Create(meshData, version, endianType);
		MeshData meshData2 = vertexDataBlob.ToMeshData();


		{
			await AssertEquivalence(meshData2.Vertices, meshData.Vertices);
			await AssertEquivalence(meshData2.Normals, meshData.Normals);
			await AssertEquivalence(meshData2.Tangents, meshData.Tangents);
			await AssertEquivalence(meshData2.Colors, meshData.Colors);
			await AssertEquivalence(meshData2.UV0, meshData.UV0);
			await AssertEquivalence(meshData2.UV1, meshData.UV1);

			if (VertexDataBlob.SupportsUV2(version))
			{
				await AssertEquivalence(meshData2.UV2, meshData.UV2);
			}
			else
			{
				await Assert.That(meshData2.UV2).IsNull();
			}

			if (VertexDataBlob.SupportsUV3(version))
			{
				await AssertEquivalence(meshData2.UV3, meshData.UV3);
			}
			else
			{
				await Assert.That(meshData2.UV3).IsNull();
			}

			if (VertexDataBlob.SupportsUV4(version))
			{
				await AssertEquivalence(meshData2.UV4, meshData.UV4);
			}
			else
			{
				await Assert.That(meshData2.UV4).IsNull();
			}

			if (VertexDataBlob.SupportsUV5(version))
			{
				await AssertEquivalence(meshData2.UV5, meshData.UV5);
			}
			else
			{
				await Assert.That(meshData2.UV5).IsNull();
			}

			if (VertexDataBlob.SupportsUV6(version))
			{
				await AssertEquivalence(meshData2.UV6, meshData.UV6);
			}
			else
			{
				await Assert.That(meshData2.UV6).IsNull();
			}

			if (VertexDataBlob.SupportsUV7(version))
			{
				await AssertEquivalence(meshData2.UV7, meshData.UV7);
			}
			else
			{
				await Assert.That(meshData2.UV7).IsNull();
			}

			if (VertexDataBlob.SupportsSkin(version))
			{
				await AssertEquivalence(meshData2.Skin, meshData.Skin);
			}
			else
			{
				await Assert.That(meshData2.Skin).IsNull();
			}
		}
	}

	[Test]
	public async Task InterleavedVertexChannelsReadCorrectly()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IMesh mesh = collection.CreateMesh();
		mesh.VertexData.VertexCount = 2;
		mesh.VertexData.Data = CreateInterleavedVertexPayload();

		var channels = mesh.VertexData.Channels ?? throw new InvalidOperationException("The test mesh has no vertex channels.");
		channels.Clear();
		ChannelInfo positions = channels.AddNew();
		positions.Dimension = 3;
		positions.Offset = 0;
		positions.Format = 0;
		positions.Stream = 0;
		ChannelInfo normals = channels.AddNew();
		normals.Dimension = 3;
		normals.Offset = 12;
		normals.Format = 0;
		normals.Stream = 0;

		MeshData meshData = VertexDataBlob.Create(mesh).ToMeshData();

		await Assert.That(meshData.Vertices).IsEquivalentTo([new Vector3(1, 2, 3), new Vector3(4, 5, 6)]);
		await Assert.That(meshData.Normals).IsEquivalentTo([new Vector3(7, 8, 9), new Vector3(10, 11, 12)]);
	}

	private static byte[] CreateInterleavedVertexPayload()
	{
		using MemoryStream memoryStream = new();
		using EndianWriter writer = new(memoryStream, EndianType.LittleEndian);
		writer.Write(1f);
		writer.Write(2f);
		writer.Write(3f);
		writer.Write(7f);
		writer.Write(8f);
		writer.Write(9f);
		writer.Write(4f);
		writer.Write(5f);
		writer.Write(6f);
		writer.Write(10f);
		writer.Write(11f);
		writer.Write(12f);
		return memoryStream.ToArray();
	}

	private static async Task AssertEquivalence<T>(
		IEnumerable<T>? actual,
		IEnumerable<T>? expected,
		[CallerArgumentExpression(nameof(expected))] string constraintExpression = "",
		[CallerArgumentExpression(nameof(actual))] string actualExpression = "")
	{
		if (actual is null || expected is null)
		{
			await Assert.That(actual is null).IsEqualTo(expected is null)
				.Because($"{actualExpression} and {constraintExpression} should agree on nullness.");
			return;
		}

		await Assert.That(actual.SequenceEqual(expected)).IsTrue()
			.Because($"{actualExpression} should be equivalent to {constraintExpression}");
	}
}
