using AssetRipper.Assets.Collections;
using AssetRipper.Export.PrimaryContent;
using AssetRipper.Import.AssetCreation;
using AssetRipper.IO.Files;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_49;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests;

internal sealed class PrimaryContentOutputPathTests
{
	[Test]
	public async Task SafeDirectoryPreservesBinaryPayload()
	{
		ExportCollectionBase collection = CreateCollection("Assets/Data");
		VirtualFileSystem fileSystem = new();

		bool result = collection.Export("/output", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes("/output/Assets/Data/Payload.bytes").SequenceEqual("payload"u8.ToArray())).IsTrue();
	}

	[Test]
	public async Task TraversingDirectoryFallsBackInsideOutputWithoutLosingPayload()
	{
		ExportCollectionBase collection = CreateCollection("../../outside");
		VirtualFileSystem fileSystem = new();

		bool result = collection.Export("/output", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.File.Exists("/outside/Payload.bytes")).IsFalse();
		await Assert.That(fileSystem.File.ReadAllBytes("/output/Assets/TextAsset/Payload.bytes").SequenceEqual("payload"u8.ToArray())).IsTrue();
	}

	[Test]
	[Arguments("/output/Assets/Data")]
	[Arguments("/output/Assets/Data/Payload.bytes")]
	public async Task ReparseDirectoryOrEndpointIsRejectedBeforeWriting(string reparsePath)
	{
		ExportCollectionBase collection = CreateCollection("Assets/Data");
		ReparsePointTestFileSystem fileSystem = new((_, target) => target == reparsePath);

		bool result = collection.Export("/output", fileSystem);

		await Assert.That(result).IsFalse();
		await Assert.That(fileSystem.DirectoryCreateCount).IsEqualTo(0);
		await Assert.That(fileSystem.File.Exists("/output/Assets/Data/Payload.bytes")).IsFalse();
	}

	[Test]
	public async Task ExistingDirectoryCollisionPreservesDirectoryAndExportsUniqueFile()
	{
		ExportCollectionBase collection = CreateCollection("Assets/Data");
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/output/Assets/Data/Payload.bytes");

		bool result = collection.Export("/output", fileSystem);

		await Assert.That(result).IsTrue();
		await Assert.That(fileSystem.Directory.Exists("/output/Assets/Data/Payload.bytes")).IsTrue();
		await Assert.That(fileSystem.File.ReadAllBytes("/output/Assets/Data/Payload_0.bytes").SequenceEqual("payload"u8.ToArray())).IsTrue();
	}

	private static ExportCollectionBase CreateCollection(string directory)
	{
		ProcessedAssetCollection assets = AssetCreator.CreateCollection(UnityVersion.V_2022);
		ITextAsset textAsset = assets.CreateTextAsset();
		textAsset.Name = "Payload";
		textAsset.OriginalDirectory = directory;
		textAsset.Script_C49 = new AssetRipper.Primitives.Utf8String("payload");
		if (!BinaryAssetContentExtractor.Instance.TryCreateCollection(textAsset, out ExportCollectionBase? collection))
		{
			throw new InvalidOperationException("The test text asset must have an export collection.");
		}
		return collection;
	}
}
