using AssetRipper.Assets.Bundles;
using AssetRipper.Checksum;
using AssetRipper.Import.AssetCreation;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimationClips;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Tests.AnimationClipTests;

public sealed class AnimationCurveRecoveryTests2
{
	[Test]
	public async Task AmbiguousPathChecksumIsNotResolvedToAnArbitraryPath()
	{
		(string firstPath, string secondPath, uint checksum) = FindCollision();
		UnityVersion version = new(2022, 1);
		GameBundle bundle = (GameBundle)AssetCreator.CreateCollection(version).Bundle;
		GameData gameData = new(bundle, version, new BaseManager(_ => { }), null);
		PathChecksumCache cache = new(gameData);

		await Assert.That(cache.Add(firstPath)).IsEqualTo(checksum);
		await Assert.That(cache.Add(secondPath)).IsEqualTo(checksum);
		await Assert.That(cache.TryGetPath(checksum, out _)).IsFalse();

		cache.Reset();
		await Assert.That(cache.Add(firstPath)).IsEqualTo(checksum);
		await Assert.That(cache.TryGetPath(checksum, out string? path)).IsTrue();
		await Assert.That(path).IsEqualTo(firstPath);
	}

	private static (string FirstPath, string SecondPath, uint Checksum) FindCollision()
	{
		Dictionary<uint, string> pathsByChecksum = new();
		Random random = new(0x51A7);
		byte[] randomBytes = new byte[12];
		for (int index = 0; index < 250_000; index++)
		{
			random.NextBytes(randomBytes);
			string path = $"AnimationPath_{Convert.ToHexString(randomBytes)}";
			uint checksum = Crc32Algorithm.HashUTF8(path);
			if (pathsByChecksum.TryGetValue(checksum, out string? firstPath))
			{
				return (firstPath, path, checksum);
			}

			pathsByChecksum.Add(checksum, path);
		}

		throw new InvalidOperationException("No deterministic CRC32 collision was found in the test input range.");
	}
}
