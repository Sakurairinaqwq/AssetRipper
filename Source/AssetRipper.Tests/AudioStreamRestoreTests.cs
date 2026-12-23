using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Audio;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_83;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.StreamedResource;

namespace AssetRipper.Tests;

internal sealed class AudioStreamRestoreTests
{
	[Test]
	public async Task FailedAudioExportRestoresStreamReference()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IAudioClip audioClip = collection.CreateAudioClip();
		IStreamedResource resource = audioClip.Resource!;
		Utf8String source = "missing.resource";
		const ulong offset = 17;
		const ulong size = 29;
		resource.Source = source;
		resource.Offset = offset;
		resource.Size = size;

		YamlAudioExportCollection exportCollection = new(new ThrowingExporter(), audioClip);
		VirtualFileSystem fileSystem = new();
		TestExportContainer container = new(collection);

		await Assert.That(() => exportCollection.Export(container, "/project", fileSystem)).Throws<IOException>();
		await Assert.That(resource.Source).IsEqualTo(source);
		await Assert.That(resource.Offset).IsEqualTo(offset);
		await Assert.That(resource.Size).IsEqualTo(size);
	}

	[Test]
	public async Task SuccessfulAudioExportResetsSidecarOffsetAndRestoresStreamReference()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IAudioClip audioClip = collection.CreateAudioClip();
		IStreamedResource resource = audioClip.Resource!;
		const string source = "streamed.resource";
		const ulong originalOffset = 4;
		byte[] payload = [0x10, 0x20, 0x30, 0x40, 0x50];
		byte[] resourceData = [0xAA, 0xBB, 0xCC, 0xDD, .. payload];
		collection.Bundle.AddResource(new ResourceFile(resourceData, source, source));
		resource.Source = source;
		resource.Offset = originalOffset;
		resource.Size = (ulong)payload.Length;

		StreamCapturingExporter exporter = new();
		YamlAudioExportCollection exportCollection = new(exporter, audioClip);
		VirtualFileSystem fileSystem = new();
		TestExportContainer container = new(collection);

		await Assert.That(exportCollection.Export(container, "/project", fileSystem)).IsTrue();

		string[] exportedResourceFiles = fileSystem.Directory.GetFiles("/project", "*.resS", SearchOption.AllDirectories);
		await Assert.That(exportedResourceFiles.Length).IsEqualTo(1);
		await Assert.That(fileSystem.File.ReadAllBytes(exportedResourceFiles[0]).SequenceEqual(payload)).IsTrue();
		await Assert.That(exporter.Source).IsEqualTo(fileSystem.Path.GetRelativePath("/project", exportedResourceFiles[0]));
		await Assert.That(exporter.Offset).IsEqualTo(0UL);
		await Assert.That(exporter.Size).IsEqualTo((ulong)payload.Length);
		await Assert.That(resource.Source.String).IsEqualTo(source);
		await Assert.That(resource.Offset).IsEqualTo(originalOffset);
		await Assert.That(resource.Size).IsEqualTo((ulong)payload.Length);
	}

	[Test]
	public async Task AudioExportRejectsReparsePointSidecarBeforeWritingFiles()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IAudioClip audioClip = collection.CreateAudioClip();
		audioClip.Name = "StreamedAudio";
		IStreamedResource resource = audioClip.Resource!;
		const string source = "streamed.resource";
		const ulong originalOffset = 2;
		byte[] payload = [0x10, 0x20, 0x30];
		collection.Bundle.AddResource(new ResourceFile([0xAA, 0xBB, .. payload], source, source));
		resource.Source = source;
		resource.Offset = originalOffset;
		resource.Size = (ulong)payload.Length;
		StreamCapturingExporter exporter = new();
		YamlAudioExportCollection exportCollection = new(exporter, audioClip);
		ReparsePointTestFileSystem fileSystem = new((_, target) => target.EndsWith(".resS", StringComparison.Ordinal));

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(exporter.CallCount).IsEqualTo(0);
		await Assert.That(fileSystem.Storage.Directory.GetFiles("/project", "*", SearchOption.AllDirectories)).IsEmpty();
		await Assert.That(fileSystem.CheckedPaths.Any(path => path.Root == "/project" && path.Target.EndsWith("StreamedAudio.audioclip.resS", StringComparison.Ordinal))).IsTrue();
		await Assert.That(resource.Source.String).IsEqualTo(source);
		await Assert.That(resource.Offset).IsEqualTo(originalOffset);
		await Assert.That(resource.Size).IsEqualTo((ulong)payload.Length);
	}

	private sealed class ThrowingExporter : BinaryAssetExporter
	{
		public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem) =>
			throw new IOException("Expected test failure.");
	}

	private sealed class StreamCapturingExporter : BinaryAssetExporter
	{
		public int CallCount { get; private set; }
		public string? Source { get; private set; }
		public ulong Offset { get; private set; }
		public ulong Size { get; private set; }

		public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
		{
			CallCount++;
			IStreamedResource resource = ((IAudioClip)asset).Resource!;
			Source = resource.Source.String;
			Offset = resource.Offset;
			Size = resource.Size;
			return true;
		}
	}

	private sealed class TestExportContainer(AssetCollection file) : IExportContainer
	{
		public long GetExportID(IUnityObjectBase asset) => 1;
		public AssetType ToExportType(Type type) => AssetType.Meta;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
		public AssetCollection File { get; } = file;
		public UnityVersion ExportVersion => File.Version;
	}
}
