using AssetRipper.Assets.Collections;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.Streams.Smart;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.StreamedResource;

namespace AssetRipper.Tests;

internal class StreamedResourceTests
{
	[Test]
	public async Task ContentLargerThanArrayLimitIsRejectedWithoutReading()
	{
		const string resourceName = "large.resource";
		long length = (long)Array.MaxLength + 1;
		using SmartStream stream = SmartStream.OpenRead(resourceName, new LengthOnlyFileSystem(length));
		using ResourceFile resource = new(stream, resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		StreamedResource_2020_1_0_a19 streamedResource = new()
		{
			Source = resourceName,
			Size = (ulong)length,
		};

		await Assert.That(streamedResource.CheckIntegrity(collection)).IsTrue();
		await Assert.That(streamedResource.GetContent(collection)).IsNull();
		await Assert.That(streamedResource.TryGetContent(collection, out byte[]? content)).IsFalse();
		await Assert.That(content).IsNull();
		await Assert.That(stream.Position).IsZero();
	}

	[Test]
	public async Task ContentReadsDeclaredRange()
	{
		const string resourceName = "small.resource";
		using ResourceFile resource = new([1, 2, 3, 4, 5], resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		StreamedResource_2020_1_0_a19 streamedResource = new()
		{
			Source = resourceName,
			Offset = 1,
			Size = 3,
		};

		await Assert.That(streamedResource.CheckIntegrity(collection)).IsTrue();
		await Assert.That(streamedResource.TryGetContent(collection, out byte[]? content)).IsTrue();
		await Assert.That(content!.SequenceEqual(new byte[] { 2, 3, 4 })).IsTrue();
	}

	[Test]
	[Arguments(ulong.MaxValue, 1UL)]
	[Arguments((ulong)long.MaxValue, 1UL)]
	[Arguments(1UL, ulong.MaxValue)]
	public async Task ResourceRangesOutsideSignedStreamOffsetsAreRejected(ulong offset, ulong size)
	{
		const string resourceName = "overflow.resource";
		using ResourceFile resource = new([1, 2, 3], resourceName, resourceName);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		collection.Bundle.AddResource(resource);
		StreamedResource_2020_1_0_a19 streamedResource = new()
		{
			Source = resourceName,
			Offset = offset,
			Size = size,
		};

		await Assert.That(streamedResource.CheckIntegrity(collection)).IsFalse();
		await Assert.That(streamedResource.GetContent(collection)).IsNull();
		await Assert.That(resource.Stream.Position).IsZero();
	}

	private sealed class LengthOnlyFileSystem : FileSystem
	{
		public LengthOnlyFileSystem(long length)
		{
			File = new LengthOnlyFileImplementation(this, length);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = string.Empty;

		private sealed class LengthOnlyFileImplementation(FileSystem fileSystem, long length) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new LengthOnlyStream(length);
		}
	}

	private sealed class LengthOnlyStream(long length) : MemoryStream
	{
		public override long Length => length;
		public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Oversized content must be rejected before reading.");
		public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Oversized content must be rejected before reading.");
	}
}
