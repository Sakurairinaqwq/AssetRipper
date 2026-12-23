using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_28;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Extensions;
using System.Reflection;

namespace AssetRipper.Tests;

internal sealed class VersionChangerTests
{
	[Test]
	public async Task MigratingLegacyTextureCopiesWrapModeToAllAvailableAxes()
	{
		(ProcessedAssetCollection collection, ITexture2D texture) = CreateLegacyTextureWithSingleWrapMode();
		await Assert.That(texture.TextureSettings_C28.Has_WrapMode()).IsTrue();
		texture.TextureSettings_C28.WrapMode = 2;
		await Assert.That(texture.TextureSettings_C28.WrapMode).IsEqualTo(2);
		Type originalTextureType = texture.GetType();

		ChangeVersions(collection, UnityVersion.V_2022);

		ITexture2D convertedTexture = (ITexture2D)collection.Single();
		await Assert.That(convertedTexture.GetType()).IsNotEqualTo(originalTextureType);
		await Assert.That(convertedTexture.TextureSettings_C28.Has_WrapU()).IsTrue();
		await Assert.That(convertedTexture.TextureSettings_C28.Has_WrapV()).IsTrue();
		await Assert.That(convertedTexture.TextureSettings_C28.WrapU).IsEqualTo(2);
		await Assert.That(convertedTexture.TextureSettings_C28.WrapV).IsEqualTo(2);
		if (convertedTexture.TextureSettings_C28.Has_WrapW())
		{
			await Assert.That(convertedTexture.TextureSettings_C28.WrapW).IsEqualTo(2);
		}
	}

	private static (ProcessedAssetCollection Collection, ITexture2D Texture) CreateLegacyTextureWithSingleWrapMode()
	{
		UnityVersion[] candidateVersions =
		[
			UnityVersion.V_5_3,
			UnityVersion.V_5_4,
			UnityVersion.V_5_5,
			UnityVersion.V_5_6,
			UnityVersion.V_2017,
			UnityVersion.V_2018,
		];

		foreach (UnityVersion version in candidateVersions)
		{
			ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
			ITexture2D texture = collection.CreateTexture2D();
			if (texture.TextureSettings_C28.Has_WrapMode())
			{
				return (collection, texture);
			}
		}

		throw new InvalidOperationException("No supported test version exposes the legacy texture wrap mode.");
	}

	[Test]
	public async Task MigratingMaximumRepresentableImageSizePreservesTheValue()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITexture2D texture = collection.CreateTexture2D();
		await Assert.That(texture.Has_CompleteImageSize_C28_UInt32()).IsTrue();
		texture.CompleteImageSize_C28_UInt32 = int.MaxValue;

		ChangeVersions(collection, UnityVersion.V_2017);

		ITexture2D convertedTexture = (ITexture2D)collection.Single();
		await Assert.That(convertedTexture.Has_CompleteImageSize_C28_Int32()).IsTrue();
		await Assert.That(convertedTexture.CompleteImageSize_C28_Int32).IsEqualTo(int.MaxValue);
	}

	[Test]
	public async Task MalformedStreamedVertexLayoutPreservesOriginalStreamReference()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(new UnityVersion(2018, 4));
		IMesh mesh = collection.CreateMesh();
		mesh.VertexData.VertexCount = 1;
		mesh.VertexData.Data = [];
		var channels = mesh.VertexData.Channels ?? throw new InvalidOperationException("The test mesh has no vertex channels.");
		channels.Clear();
		var channel = channels.AddNew() ?? throw new InvalidOperationException("The test mesh channel could not be created.");
		channel.Dimension = 3;
		channel.Format = 0;
		channel.Offset = byte.MaxValue;
		channel.Stream = 0;
		if (mesh.VertexData.Has_Streams())
		{
			mesh.VertexData.Streams.Clear();
			mesh.VertexData.Streams.AddNew().SetValues(1, 0, 12);
		}
		else if (mesh.VertexData.Has_Streams_0_())
		{
			mesh.VertexData.Streams_0_.SetValues(1, 0, 12);
		}

		const string path = "vertex-data.resource";
		collection.Bundle.AddResource(new ResourceFile(new byte[4], path, path));
		mesh.StreamData!.SetValues(path, 0, 4);

		Type versionChangerType = typeof(GameStructure).Assembly.GetType(
			"AssetRipper.Import.Structure.GameInitializer+VersionChanger",
			throwOnError: true)!;
		MethodInfo convertMethod = versionChangerType.GetMethod("TryCreateConvertedVertexData", BindingFlags.NonPublic | BindingFlags.Static)!;
		object?[] arguments = [mesh, mesh, new UnityVersion(2018, 4), null, null];
		bool converted = (bool)convertMethod.Invoke(null, arguments)!;

		await Assert.That(converted).IsFalse();
		await Assert.That(mesh.StreamData!.Path.String).IsEqualTo(path);
		await Assert.That(mesh.StreamData.GetOffset()).IsEqualTo(0UL);
		await Assert.That(mesh.StreamData.Size).IsEqualTo(4U);
		await Assert.That(mesh.VertexData.Data.Length).IsEqualTo(0);
	}

	[Test]
	public async Task OversizedStreamedVertexDataDoesNotChangeCollectionVersion()
	{
		UnityVersion originalVersion = new(2018, 4);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(originalVersion);
		ITexture2D texture = collection.CreateTexture2D();
		IMesh mesh = collection.CreateMesh();
		const string path = "oversized-vertex-data.resource";
		uint payloadSize = checked((uint)Array.MaxLength + 1);
		using SmartStream stream = SmartStream.OpenRead(path, new LargeResourceFileSystem(payloadSize));
		using ResourceFile resource = new(stream, path, path);
		collection.Bundle.AddResource(resource);
		mesh.StreamData!.SetValues(path, 0, payloadSize);
		mesh.VertexData.VertexCount = 1;
		var streamData = mesh.StreamData ?? throw new InvalidOperationException("The test mesh has no streamed vertex data.");
		await Assert.That(mesh.VertexData.Data.Length).IsEqualTo(0);
		await Assert.That(streamData.CheckIntegrity(collection)).IsTrue();
		IUnityObjectBase originalTexture = texture;
		IUnityObjectBase originalMesh = mesh;

		UnityVersion targetVersion = new(2018, 1);
		ChangeVersions(collection, targetVersion);

		await Assert.That(collection.Version).IsEqualTo(originalVersion);
		await Assert.That(collection.Any(asset => ReferenceEquals(asset, originalTexture))).IsTrue();
		await Assert.That(collection.Any(asset => ReferenceEquals(asset, originalMesh))).IsTrue();
		await Assert.That(collection.Count).IsEqualTo(2);
	}

	private sealed class LargeResourceFileSystem(long length) : FileSystem
	{
		public override FileImplementation File { get; } = new LargeResourceFileImplementation(null!, length);
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = string.Empty;

		private sealed class LargeResourceFileImplementation(FileSystem fileSystem, long length) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new LengthOnlyStream(length);
		}
	}

	private sealed class LengthOnlyStream(long length) : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => true;
		public override bool CanWrite => false;
		public override long Length => length;
		public override long Position { get; set; }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
		{
			SeekOrigin.Begin => offset,
			SeekOrigin.Current => Position + offset,
			SeekOrigin.End => Length + offset,
			_ => throw new ArgumentOutOfRangeException(nameof(origin)),
		};
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	private static void ChangeVersions(ProcessedAssetCollection collection, UnityVersion targetVersion)
	{
		Type versionChangerType = typeof(GameStructure).Assembly.GetType(
			"AssetRipper.Import.Structure.GameInitializer+VersionChanger",
			throwOnError: true)!;
		MethodInfo method = versionChangerType.GetMethod("ChangeVersions", BindingFlags.Public | BindingFlags.Static)!;
		method.Invoke(null, [new AssetCollection[] { collection }, targetVersion]);
	}
}
