using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Audio;
using AssetRipper.Export.UnityProjects.Miscellaneous;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Classes.ClassID_83;
using AssetRipper.SourceGenerated.Subclasses.StreamedResource;

namespace AssetRipper.Tests;

internal sealed class VideoClipStreamExportTests
{
	[Test]
	public async Task VideoExporterRejectsClipWithoutExternalResource()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		var clip = collection.CreateVideoClip();

		bool result = new VideoClipExporter().TryCreateCollection(clip, out IExportCollection? exportCollection);

		await Assert.That(result).IsFalse();
		await Assert.That(exportCollection).IsNull();
	}

	[Test]
	public async Task VideoExporterCopiesOnlyDeclaredRangeAndRestoresSourcePosition()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		using ResourceFile resource = new([10, 20, 30, 40, 50], "video.resource", "video.resource");
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 4;
		var clip = collection.CreateVideoClip();
		clip.ExternalResources.Source = resource.Name;
		clip.ExternalResources.Offset = 1;
		clip.ExternalResources.Size = 3;
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");

		bool result = new VideoClipExporter().Export(null!, clip, "/output/video.mp4", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes("/output/video.mp4").SequenceEqual(new byte[] { 20, 30, 40 })).IsTrue();
		await Assert.That(resource.Stream.Position).IsEqualTo(4);
	}

	[Test]
	public async Task VideoExporterPreservesExistingTargetWhenResourceCopyFails()
	{
		const string resourceName = "truncated-video.resource";
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(new GeneratedReadStream(10, 4)));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		var clip = collection.CreateVideoClip();
		clip.ExternalResources.Source = resourceName;
		clip.ExternalResources.Offset = 1;
		clip.ExternalResources.Size = 8;

		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");
		const string outputPath = "/output/video.mp4";
		fileSystem.File.WriteAllBytes(outputPath, [91, 92, 93]);

		await Assert.That(() => new VideoClipExporter().Export(null!, clip, outputPath, fileSystem)).Throws<EndOfStreamException>();
		await Assert.That(fileSystem.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 91, 92, 93 })).IsTrue();
		await Assert.That(fileSystem.Directory.GetFiles("/output", "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task VideoExporterReplacesExistingTargetAfterSuccessfulCopy()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		using ResourceFile resource = new([10, 20, 30], "video.resource", "video.resource");
		collection.Bundle.AddResource(resource);
		var clip = collection.CreateVideoClip();
		clip.ExternalResources.Source = resource.Name;
		clip.ExternalResources.Size = 3;
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");
		const string outputPath = "/output/video.mp4";
		fileSystem.File.WriteAllBytes(outputPath, [91, 92, 93]);

		bool result = new VideoClipExporter().Export(null!, clip, outputPath, fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 10, 20, 30 })).IsTrue();
		await Assert.That(fileSystem.Directory.GetFiles("/output", "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task VideoExporterStreamsContentLargerThanArrayLimitInBoundedChunks()
	{
		const string resourceName = "large-video.resource";
		long length = (long)Array.MaxLength + 1;
		GeneratedReadStream source = new(length);
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(source));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 17;
		var clip = collection.CreateVideoClip();
		clip.ExternalResources.Source = resourceName;
		clip.ExternalResources.Size = (ulong)length;
		CountingWriteStream output = new();

		bool result = new VideoClipExporter().Export(null!, clip, "C:\\output\\video.mp4", new DestinationFileSystem(output));

		await Assert.That(result).IsTrue();
		await Assert.That(output.BytesWritten).IsEqualTo(length);
		await Assert.That(source.MaximumReadCount).IsLessThanOrEqualTo(131072);
		await Assert.That(resource.Stream.Position).IsEqualTo(17);
	}

	[Test]
	public async Task NativeAudioExporterStreamsResourceLargerThanArrayLimitInBoundedChunks()
	{
		const string resourceName = "large-native-audio.resource";
		long length = (long)Array.MaxLength + 1;
		GeneratedReadStream source = new(length);
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(source));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 17;
		var clip = collection.CreateAudioClip();
		clip.Resource!.Source = resourceName;
		clip.Resource.Size = (ulong)length;
		CountingWriteStream output = new();

		bool result = new NativeAudioExporter().Export(null!, clip, "C:\\output\\audio.fsb", new DestinationFileSystem(output));

		await Assert.That(result).IsTrue();
		await Assert.That(output.BytesWritten).IsEqualTo(length);
		await Assert.That(source.MaximumReadCount).IsLessThanOrEqualTo(131072);
		await Assert.That(resource.Stream.Position).IsEqualTo(17);
	}

	[Test]
	public async Task NativeAudioExporterPreservesExistingTargetWhenResourceCopyFails()
	{
		const string resourceName = "truncated-native-audio.resource";
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(new GeneratedReadStream(10, 4)));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		var clip = collection.CreateAudioClip();
		clip.Resource!.Source = resourceName;
		clip.Resource.Offset = 1;
		clip.Resource.Size = 8;

		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output");
		const string outputPath = "/output/audio.fsb";
		fileSystem.File.WriteAllBytes(outputPath, [91, 92, 93]);

		await Assert.That(() => new NativeAudioExporter().Export(null!, clip, outputPath, fileSystem)).Throws<EndOfStreamException>();
		await Assert.That(fileSystem.File.ReadAllBytes(outputPath).SequenceEqual(new byte[] { 91, 92, 93 })).IsTrue();
		await Assert.That(fileSystem.Directory.GetFiles("/output", "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task AudioYamlExporterStreamsSidecarLargerThanArrayLimit()
	{
		const string resourceName = "large-audio.resource";
		long length = (long)Array.MaxLength + 1;
		GeneratedReadStream source = new(length + 4);
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(source));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 17;
		IAudioClip clip = collection.CreateAudioClip();
		clip.Resource!.Source = resourceName;
		clip.Resource.Offset = 4;
		clip.Resource.Size = (ulong)length;
		CountingWriteStream output = new();
		AudioDestinationFileSystem fileSystem = new(output);
		AudioCapturingExporter exporter = new();
		YamlAudioExportCollection exportCollection = new(exporter, clip);

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(output.BytesWritten).IsEqualTo(length);
		await Assert.That(source.MaximumReadCount).IsLessThanOrEqualTo(131072);
		await Assert.That(exporter.ExportedSize).IsEqualTo((ulong)length);
		await Assert.That(exporter.ExportedOffset).IsZero();
		await Assert.That(exporter.ExportedSource!.EndsWith(".resS", StringComparison.Ordinal)).IsTrue();
		await Assert.That(clip.Resource.Source.String).IsEqualTo(resourceName);
		await Assert.That(clip.Resource.Offset).IsEqualTo(4UL);
		await Assert.That(resource.Stream.Position).IsEqualTo(17);
	}

	[Test]
	public async Task AudioYamlExporterDeletesSidecarWhenYamlExportReturnsFalse()
	{
		(ProcessedAssetCollection collection, IAudioClip clip) = CreateResourceAudioClip();
		VirtualFileSystem fileSystem = new();
		YamlAudioExportCollection exportCollection = new(new AudioCapturingExporter(exportResult: false), clip);

		bool result = exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.Directory.GetFiles("/project", "*.resS", SearchOption.AllDirectories)).IsEmpty();
	}

	[Test]
	public async Task AudioYamlExporterDeletesSidecarWhenYamlExportThrows()
	{
		(ProcessedAssetCollection collection, IAudioClip clip) = CreateResourceAudioClip();
		VirtualFileSystem fileSystem = new();
		YamlAudioExportCollection exportCollection = new(new AudioCapturingExporter(throwOnExport: true), clip);

		await Assert.That(() => exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem)).Throws<IOException>();
		await Assert.That(fileSystem.Directory.GetFiles("/project", "*.resS", SearchOption.AllDirectories)).IsEmpty();
	}

	[Test]
	public async Task AudioYamlExporterPreservesExistingSidecarWhenResourceCopyFails()
	{
		const string resourceName = "truncated-audio.resource";
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(new GeneratedReadStream(10, 4)));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		IAudioClip clip = collection.CreateAudioClip();
		clip.Name = "audio";
		clip.Resource!.Source = resourceName;
		clip.Resource.Offset = 1;
		clip.Resource.Size = 8;

		VirtualFileSystem fileSystem = new();
		string outputDirectory = fileSystem.Path.Join("/project", FileSystem.FixInvalidPathCharacters(clip.GetBestDirectory()));
		fileSystem.Directory.Create(outputDirectory);
		string outputName = FileSystem.RemoveInstanceSuffixes(FileSystem.RemoveCloneSuffixes(clip.GetBestName())).Trim();
		outputName = FileSystem.FixInvalidFileNameCharacters(outputName);
		string sidecarPath = fileSystem.Path.Join(outputDirectory, $"{outputName}.audioclip.resS");
		fileSystem.File.WriteAllBytes(sidecarPath, [81, 82, 83]);
		YamlAudioExportCollection exportCollection = new(new AudioCapturingExporter(), clip);

		await Assert.That(() => exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem)).Throws<EndOfStreamException>();
		await Assert.That(fileSystem.File.ReadAllBytes(sidecarPath).SequenceEqual(new byte[] { 81, 82, 83 })).IsTrue();
		await Assert.That(fileSystem.Directory.GetFiles(outputDirectory, "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task AudioYamlExporterPreservesAllExistingOutputsWhenMetaExportFails()
	{
		(ProcessedAssetCollection collection, IAudioClip clip) = CreateResourceAudioClip();
		clip.Name = "audio";
		VirtualFileSystem storage = new();
		MetaFailingFileSystem fileSystem = new(storage);
		YamlAudioExportCollection exportCollection = new(new AudioCapturingExporter(), clip);
		(string assetPath, string metaPath, string sidecarPath) = GetAudioOutputPaths(storage, clip);
		storage.Directory.Create(storage.Path.GetDirectoryName(assetPath)!);
		byte[] oldAsset = [31, 32, 33];
		byte[] oldMeta = System.Text.Encoding.UTF8.GetBytes($"fileFormatVersion: 2\nguid: {exportCollection.GUID}\nuserData: old\n");
		byte[] oldSidecar = [71, 72, 73];
		storage.File.WriteAllBytes(assetPath, oldAsset);
		storage.File.WriteAllBytes(metaPath, oldMeta);
		storage.File.WriteAllBytes(sidecarPath, oldSidecar);

		await Assert.That(() => exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem)).Throws<IOException>();
		await Assert.That(storage.File.ReadAllBytes(assetPath).SequenceEqual(oldAsset)).IsTrue();
		await Assert.That(storage.File.ReadAllBytes(metaPath).SequenceEqual(oldMeta)).IsTrue();
		await Assert.That(storage.File.ReadAllBytes(sidecarPath).SequenceEqual(oldSidecar)).IsTrue();
		await Assert.That(storage.Directory.GetFiles(storage.Path.GetDirectoryName(assetPath)!, "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task AudioYamlExporterPreservesAllExistingOutputsWhenSidecarCommitFails()
	{
		(ProcessedAssetCollection collection, IAudioClip clip) = CreateResourceAudioClip();
		clip.Name = "audio";
		VirtualFileSystem storage = new();
		SidecarCommitFailingFileSystem fileSystem = new(storage);
		YamlAudioExportCollection exportCollection = new(new AudioCapturingExporter(), clip);
		(string assetPath, string metaPath, string sidecarPath) = GetAudioOutputPaths(storage, clip);
		storage.Directory.Create(storage.Path.GetDirectoryName(assetPath)!);
		byte[] oldAsset = [41, 42, 43];
		byte[] oldMeta = System.Text.Encoding.UTF8.GetBytes($"fileFormatVersion: 2\nguid: {exportCollection.GUID}\nuserData: old\n");
		byte[] oldSidecar = [81, 82, 83];
		storage.File.WriteAllBytes(assetPath, oldAsset);
		storage.File.WriteAllBytes(metaPath, oldMeta);
		storage.File.WriteAllBytes(sidecarPath, oldSidecar);

		await Assert.That(() => exportCollection.Export(new TestExportContainer(collection), "/project", fileSystem)).Throws<IOException>();
		await Assert.That(storage.File.ReadAllBytes(assetPath).SequenceEqual(oldAsset)).IsTrue();
		await Assert.That(storage.File.ReadAllBytes(metaPath).SequenceEqual(oldMeta)).IsTrue();
		await Assert.That(storage.File.ReadAllBytes(sidecarPath).SequenceEqual(oldSidecar)).IsTrue();
		await Assert.That(storage.Directory.GetFiles(storage.Path.GetDirectoryName(assetPath)!, "*.tmp", SearchOption.TopDirectoryOnly)).IsEmpty();
	}

	[Test]
	public async Task ResourceCopyRestoresPositionWhenDestinationThrows()
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		using ResourceFile resource = new([10, 20, 30, 40, 50], "video.resource", "video.resource");
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 4;
		StreamedResource_2020_1_0_a19 range = new() { Source = resource.Name, Offset = 1, Size = 3 };
		using ThrowingWriteStream output = new();

		await Assert.That(() => range.TryCopyContentTo(collection, output)).Throws<IOException>();
		await Assert.That(resource.Stream.Position).IsEqualTo(4);
	}

	[Test]
	public async Task ResourceCopyRejectsPrematureEndAndRestoresPosition()
	{
		const string resourceName = "truncated.resource";
		using SmartStream stream = SmartStream.OpenRead(resourceName, new SourceFileSystem(new GeneratedReadStream(10, 4)));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 3;
		StreamedResource_2020_1_0_a19 range = new() { Source = resourceName, Offset = 1, Size = 8 };
		using CountingWriteStream output = new();

		await Assert.That(() => range.TryCopyContentTo(collection, output)).Throws<EndOfStreamException>();
		await Assert.That(resource.Stream.Position).IsEqualTo(3);
	}

	private sealed class SourceFileSystem(Stream stream) : FileSystem
	{
		public override FileImplementation File { get; } = new SourceFileImplementation(stream);
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = string.Empty;

		private sealed class SourceFileImplementation(Stream stream) : FileImplementation(null!)
		{
			public override Stream OpenRead(string path) => stream;
		}
	}

	private sealed class DestinationFileSystem(Stream stream) : FileSystem
	{
		public override FileImplementation File { get; } = new DestinationFileImplementation(stream);
		public override DirectoryImplementation Directory { get; } = new DestinationDirectoryImplementation(null!);
		public override PathImplementation Path => LocalFileSystem.Instance.Path;
		public override string TemporaryDirectory { get; set; } = string.Empty;

		private sealed class DestinationFileImplementation(Stream stream) : FileImplementation(null!)
		{
			public override Stream Create(string path) => stream;
			public override void Move(string sourcePath, string destinationPath, bool overwrite) { }
			public override bool Exists(string path) => false;
		}

		private sealed class DestinationDirectoryImplementation(FileSystem fileSystem) : DirectoryImplementation(fileSystem)
		{
			public override bool Exists(string path) => false;
		}
	}

	private sealed class AudioDestinationFileSystem : FileSystem
	{
		private VirtualFileSystem Storage { get; } = new();

		public AudioDestinationFileSystem(Stream stream) => File = new AudioFileImplementation(this, stream);
		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => Storage.Directory;
		public override PathImplementation Path => Storage.Path;
		public override string TemporaryDirectory { get => Storage.TemporaryDirectory; set => Storage.TemporaryDirectory = value; }

		private sealed class AudioFileImplementation(AudioDestinationFileSystem fileSystem, Stream stream) : FileImplementation(fileSystem)
		{
			public override Stream Create(string path) => path.EndsWith(".tmp", StringComparison.Ordinal) ? stream : fileSystem.Storage.File.Create(path);
			public override void Move(string sourcePath, string destinationPath, bool overwrite) { }
			public override bool Exists(string path) => fileSystem.Storage.File.Exists(path);
			public override string ReadAllText(string path) => fileSystem.Storage.File.ReadAllText(path);
		}
	}

	private sealed class MetaFailingFileSystem(VirtualFileSystem storage) : FileSystem
	{
		public override FileImplementation File { get; } = new FailingMetaFileImplementation(storage);
		public override DirectoryImplementation Directory => storage.Directory;
		public override PathImplementation Path => storage.Path;
		public override string TemporaryDirectory { get => storage.TemporaryDirectory; set => storage.TemporaryDirectory = value; }

		private sealed class FailingMetaFileImplementation(VirtualFileSystem storage) : FileImplementation(null!)
		{
			public override Stream Create(string path) => path.EndsWith(".meta", StringComparison.Ordinal)
				? throw new IOException("Simulated meta export failure.")
				: storage.File.Create(path);
			public override void Move(string sourcePath, string destinationPath, bool overwrite) => storage.File.Move(sourcePath, destinationPath, overwrite);
			public override void Delete(string path) => storage.File.Delete(path);
			public override bool Exists(string path) => storage.File.Exists(path);
			public override string ReadAllText(string path) => storage.File.ReadAllText(path);
		}
	}

	private sealed class SidecarCommitFailingFileSystem : FileSystem
	{
		private readonly VirtualFileSystem storage;

		public SidecarCommitFailingFileSystem(VirtualFileSystem storage)
		{
			this.storage = storage;
			File = new SidecarCommitFailingFileImplementation(storage);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => storage.Directory;
		public override PathImplementation Path => storage.Path;
		public override string TemporaryDirectory { get => storage.TemporaryDirectory; set => storage.TemporaryDirectory = value; }

		private sealed class SidecarCommitFailingFileImplementation(VirtualFileSystem storage) : FileImplementation(null!)
		{
			private bool shouldFail = true;

			public override Stream Create(string path) => storage.File.Create(path);
			public override void Move(string sourcePath, string destinationPath, bool overwrite)
			{
				if (shouldFail && destinationPath.EndsWith(".resS", StringComparison.Ordinal))
				{
					shouldFail = false;
					throw new IOException("Simulated sidecar commit failure.");
				}
				storage.File.Move(sourcePath, destinationPath, overwrite);
			}
			public override void Delete(string path) => storage.File.Delete(path);
			public override bool Exists(string path) => storage.File.Exists(path);
			public override string ReadAllText(string path) => storage.File.ReadAllText(path);
		}
	}

	private static (ProcessedAssetCollection Collection, IAudioClip Clip) CreateResourceAudioClip()
	{
		const string resourceName = "audio.resource";
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ResourceFile resource = new([1, 2, 3, 4], resourceName, resourceName);
		collection.Bundle.AddResource(resource);
		IAudioClip clip = collection.CreateAudioClip();
		clip.Resource!.Source = resourceName;
		clip.Resource.Size = 4;
		return (collection, clip);
	}

	private static (string AssetPath, string MetaPath, string SidecarPath) GetAudioOutputPaths(VirtualFileSystem fileSystem, IAudioClip clip)
	{
		string outputDirectory = fileSystem.Path.Join("/project", FileSystem.FixInvalidPathCharacters(clip.GetBestDirectory()));
		string outputName = FileSystem.RemoveInstanceSuffixes(FileSystem.RemoveCloneSuffixes(clip.GetBestName())).Trim();
		outputName = FileSystem.FixInvalidFileNameCharacters(outputName);
		string assetPath = fileSystem.Path.Join(outputDirectory, $"{outputName}.audioclip");
		return (assetPath, $"{assetPath}.meta", $"{assetPath}.resS");
	}

	private sealed class AudioCapturingExporter(bool exportResult = true, bool throwOnExport = false) : BinaryAssetExporter
	{
		public string? ExportedSource { get; private set; }
		public ulong ExportedOffset { get; private set; }
		public ulong ExportedSize { get; private set; }
		public override bool Export(IExportContainer container, IUnityObjectBase asset, string path, FileSystem fileSystem)
		{
			if (throwOnExport)
			{
				throw new IOException("Simulated YAML export failure.");
			}

			IStreamedResource resource = ((IAudioClip)asset).Resource!;
			ExportedSource = resource.Source.String;
			ExportedOffset = resource.Offset;
			ExportedSize = resource.Size;
			return exportResult;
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

	private sealed class GeneratedReadStream(long length, long? readableLength = null) : Stream
	{
		public int MaximumReadCount { get; private set; }
		public override bool CanRead => true;
		public override bool CanSeek => true;
		public override bool CanWrite => false;
		public override long Length => length;
		public override long Position { get; set; }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count)
		{
			MaximumReadCount = Math.Max(MaximumReadCount, count);
			int read = (int)Math.Max(0, Math.Min(count, (readableLength ?? length) - Position));
			Position += read;
			return read;
		}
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

	private class CountingWriteStream : Stream
	{
		public long BytesWritten { get; private set; }
		public override bool CanRead => false;
		public override bool CanSeek => false;
		public override bool CanWrite => true;
		public override long Length => BytesWritten;
		public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }
		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => BytesWritten += count;
	}

	private sealed class ThrowingWriteStream : CountingWriteStream
	{
		public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Simulated write failure.");
	}
}
