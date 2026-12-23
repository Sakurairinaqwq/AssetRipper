using AssetRipper.Assets;
using AssetRipper.Assets.Collections;
using AssetRipper.Export.Configuration;
using AssetRipper.Export.Modules.Audio;
using AssetRipper.Export.UnityProjects;
using AssetRipper.Export.UnityProjects.Audio;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.ResourceFiles;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated.Classes.ClassID_83;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.NativeEnums.Fmod;
using System.Text;

namespace AssetRipper.Tests;

internal class AudioClipExportTests
{
	[Test]
	public async Task PreferWavPreservesOggWhenConversionFails()
	{
		UnityVersion version = new(4, 7, 0);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAudioClip audioClip = collection.CreateAudioClip();
		byte[] initialOggData = [0x4F, 0x67, 0x67, 0x53, 0x01, 0x02, 0x03];
		audioClip.Type = (int)FmodSoundType.Oggvorbis;
		audioClip.AudioData = initialOggData;

		FullConfiguration configuration = new();
		configuration.ExportSettings.AudioExportFormat = AudioExportFormat.PreferWav;
		AudioClipExporter exporter = new(configuration);
		await Assert.That(exporter.TryCreateCollection(audioClip, out IExportCollection? exportCollection)).IsTrue();
		await Assert.That(exportCollection).IsTypeOf<AudioClipExportCollection>();
		byte[] oggData = [0x4F, 0x67, 0x67, 0x53, 0x11, 0x12, 0x13, 0x14];
		audioClip.AudioData = oggData;

		VirtualFileSystem fileSystem = new();
		TestExportContainer container = new(audioClip.Collection, version);
		await Assert.That(exportCollection!.Export(container, "/project", fileSystem)).IsTrue();

		string[] exportedFiles = fileSystem.Directory.GetFiles("/project", "*.ogg", SearchOption.AllDirectories);
		await Assert.That(exportedFiles.Length).IsEqualTo(1);
		await Assert.That(fileSystem.File.ReadAllBytes(exportedFiles[0]).SequenceEqual(oggData)).IsTrue();
	}

	[Test]
	public async Task PreflightRejectsUnsupportedNonemptyAudioForYamlFallback()
	{
		var (_, audioClip) = CreateResourceAudioClip([0x01, 0x02, 0x03, 0x04]);
		await Assert.That(AudioClipDecoder.CanDecode(audioClip, out string? message)).IsFalse();
		await Assert.That(message).IsNotNull();

		AudioClipExporter exporter = new(new FullConfiguration());
		await Assert.That(exporter.TryCreateCollection(audioClip, out IExportCollection? exportCollection)).IsFalse();
		await Assert.That(exportCollection).IsNull();
	}

	[Test]
	public async Task PreflightRejectsZeroLengthTypedResourceAndAllowsYamlFallback()
	{
		var (_, audioClip) = CreateResourceAudioClip([0x01, 0x02, 0x03, 0x04]);
		audioClip.Type = (int)FmodSoundType.Oggvorbis;
		audioClip.Resource!.Size = 0;

		await Assert.That(AudioClipDecoder.CanDecode(audioClip, out string? message)).IsFalse();
		await Assert.That(message).IsNotNull();

		AudioClipExporter exporter = new(new FullConfiguration());
		await Assert.That(exporter.TryCreateCollection(audioClip, out IExportCollection? binaryCollection)).IsFalse();
		await Assert.That(binaryCollection).IsNull();

		YamlAudioExporter yamlExporter = new();
		await Assert.That(yamlExporter.TryCreateCollection(audioClip, out IExportCollection? yamlCollection)).IsTrue();
		await Assert.That(yamlCollection).IsTypeOf<YamlAudioExportCollection>();
	}

	[Test]
	public async Task PreflightRecognizesFsbAndDecodeRejectsMalformedData()
	{
		var (_, audioClip) = CreateResourceAudioClip("FSB5"u8.ToArray());
		await Assert.That(AudioClipDecoder.CanDecode(audioClip, out string? message)).IsTrue();
		await Assert.That(message).IsNull();
		await Assert.That(AudioClipDecoder.TryDecode(audioClip, out _, out _, out string? decodeMessage)).IsFalse();
		await Assert.That(decodeMessage).IsNotNull();
	}

	[Test]
	public async Task S3MSignatureIsRecognizedAtByteOffset44()
	{
		UnityVersion version = UnityVersion.V_2022;
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAudioClip audioClip = collection.CreateAudioClip();
		const string resourceName = "s3m.resource";
		byte[] s3mData = new byte[48];
		"SCRM"u8.CopyTo(s3mData.AsSpan(44));
		collection.Bundle.AddResource(new ResourceFile(s3mData, resourceName, resourceName));
		audioClip.Resource!.Source = resourceName;
		audioClip.Resource.Size = (ulong)s3mData.Length;

		await Assert.That(audioClip.Has_Type()).IsFalse();
		await Assert.That(AudioClipDecoder.TryDecode(audioClip, out byte[]? decodedData, out string? extension, out string? message)).IsTrue();
		await Assert.That(decodedData!.SequenceEqual(s3mData)).IsTrue();
		await Assert.That(extension).IsEqualTo("s3m");
		await Assert.That(message).IsNull();
		AudioClipExporter exporter = new(new FullConfiguration());
		await Assert.That(exporter.TryCreateCollection(audioClip, out IExportCollection? exportCollection)).IsTrue();
		await Assert.That(exportCollection).IsTypeOf<AudioClipExportCollection>();

		byte[] oldOffsetData = new byte[160];
		"SCRM"u8.CopyTo(oldOffsetData.AsSpan(156));
		const string oldOffsetResourceName = "old-offset.resource";
		collection.Bundle.AddResource(new ResourceFile(oldOffsetData, oldOffsetResourceName, oldOffsetResourceName));
		IAudioClip oldOffsetClip = collection.CreateAudioClip();
		oldOffsetClip.Resource!.Source = oldOffsetResourceName;
		oldOffsetClip.Resource.Size = (ulong)oldOffsetData.Length;
		await Assert.That(AudioClipDecoder.CanDecode(oldOffsetClip, out _)).IsFalse();
		await Assert.That(AudioClipDecoder.TryDecode(oldOffsetClip, out _, out _, out _)).IsFalse();
	}

	[Test]
	public async Task OggSignatureIsRecognizedFromStreamedResource()
	{
		byte[] oggData = [0x4F, 0x67, 0x67, 0x53, 0x00, 0x02, 0x03, 0x04];
		var (_, audioClip) = CreateResourceAudioClip(oggData);

		await Assert.That(audioClip.Has_Type()).IsFalse();
		await Assert.That(AudioClipDecoder.CanDecode(audioClip, out string? canDecodeMessage)).IsTrue();
		await Assert.That(canDecodeMessage).IsNull();
		await Assert.That(AudioClipDecoder.TryDecode(audioClip, out byte[]? decodedData, out string? extension, out string? decodeMessage)).IsTrue();
		await Assert.That(decodedData!.SequenceEqual(oggData)).IsTrue();
		await Assert.That(extension).IsEqualTo("ogg");
		await Assert.That(decodeMessage).IsNull();
	}

	[Test]
	[Arguments("5CHN")]
	[Arguments("10CH")]
	[Arguments("32CN")]
	[Arguments("EXO8")]
	[Arguments("TDZ9")]
	[Arguments("FA06")]
	[Arguments("CD81")]
	[Arguments("OKTA")]
	[Arguments("WARD")]
	public async Task RecognizesExtendedModSignatures(string signature)
	{
		byte[] modData = new byte[1084];
		Encoding.ASCII.GetBytes(signature).CopyTo(modData, 1080);
		var (_, audioClip) = CreateResourceAudioClip(modData);

		await Assert.That(AudioClipDecoder.CanDecode(audioClip, out string? canDecodeMessage)).IsTrue();
		await Assert.That(canDecodeMessage).IsNull();
		await Assert.That(AudioClipDecoder.TryDecode(audioClip, out byte[]? decodedData, out string? extension, out string? decodeMessage)).IsTrue();
		await Assert.That(decodedData!.SequenceEqual(modData)).IsTrue();
		await Assert.That(extension).IsEqualTo("mod");
		await Assert.That(decodeMessage).IsNull();
	}

	private static (ProcessedAssetCollection Collection, IAudioClip AudioClip) CreateResourceAudioClip(byte[] data)
	{
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(UnityVersion.V_2022);
		IAudioClip audioClip = collection.CreateAudioClip();
		string resourceName = $"{Guid.NewGuid():N}.resource";
		collection.Bundle.AddResource(new ResourceFile(data, resourceName, resourceName));
		audioClip.Resource!.Source = resourceName;
		audioClip.Resource.Size = (ulong)data.Length;
		return (collection, audioClip);
	}

	private sealed class TestExportContainer(AssetCollection file, UnityVersion exportVersion) : IExportContainer
	{
		public long GetExportID(IUnityObjectBase asset) => throw new NotSupportedException();
		public AssetRipper.IO.Files.AssetType ToExportType(Type type) => AssetRipper.IO.Files.AssetType.Meta;
		public MetaPtr CreateExportPointer(IUnityObjectBase asset) => throw new NotSupportedException();
		public UnityGuid ScenePathToGUID(string name) => default;
		public bool IsSceneDuplicate(int sceneID) => false;
		public AssetCollection File { get; } = file;
		public UnityVersion ExportVersion { get; } = exportVersion;
	}
}
