using AssetRipper.Assets.Collections;
using AssetRipper.Import.AssetCreation;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.StreamedResource;

namespace AssetRipper.Tests;

internal sealed class StreamedPayloadRecoveryTests
{
	[Test]
	public async Task ReadingStreamedContentRestoresResourcePosition()
	{
		using ResourceFile resource = new([10, 20, 30, 40, 50], "shared.resource", "shared.resource");
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 4;
		StreamedResource_2020_1_0_a19 streamedResource = new()
		{
			Source = resource.Name,
			Offset = 1,
			Size = 2,
		};

		await Assert.That(streamedResource.GetContent(collection)).IsEquivalentTo(new byte[] { 20, 30 });
		await Assert.That(resource.Stream.Position).IsEqualTo(4);
	}

	[Test]
	public async Task FailedStreamedContentReadRestoresResourcePosition()
	{
		const string path = "unreliable.resource";
		using SmartStream stream = SmartStream.OpenRead(path, new FailingReadFileSystem());
		using ResourceFile resource = new(stream, path, path);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		resource.Stream.Position = 3;
		StreamedResource_2020_1_0_a19 streamedResource = new()
		{
			Source = path,
			Offset = 1,
			Size = 2,
		};

		await Assert.ThrowsAsync<IOException>(() => Task.Run(() => streamedResource.GetContent(collection)));
		await Assert.That(resource.Stream.Position).IsEqualTo(3);
	}

	private sealed class FailingReadFileSystem : FileSystem
	{
		public FailingReadFileSystem()
		{
			File = new FailingReadFileImplementation(this);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = string.Empty;

		private sealed class FailingReadFileImplementation(FileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new FailingReadStream();
		}
	}

	private sealed class FailingReadStream : MemoryStream
	{
		public FailingReadStream()
		{
			SetLength(5);
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Simulated resource read failure.");

		public override int Read(Span<byte> buffer) => throw new IOException("Simulated resource read failure.");
	}
}
