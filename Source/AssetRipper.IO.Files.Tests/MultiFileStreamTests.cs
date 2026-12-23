using AssetRipper.IO.Files.Streams;
using System.Linq;

namespace AssetRipper.IO.Files.Tests;

public class MultiFileStreamTests
{
	[Test]
	public async Task OpenReadIgnoresFilesThatAreNotSplitParts()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/data");
		string path = "/data/archive";
		fileSystem.File.WriteAllBytes(path + ".split0", [1]);
		fileSystem.File.WriteAllBytes(path + ".split1", [2]);
		fileSystem.File.WriteAllBytes(path + ".splitbackup", [3]);

		using Stream stream = MultiFileStream.OpenRead(path, fileSystem);
		using MemoryStream result = new();
		stream.CopyTo(result);

		await Assert.That(result.ToArray().SequenceEqual(new byte[] { 1, 2 })).IsTrue();
	}

	[Test]
	public async Task ReadByteSkipsEmptySplitParts()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/data");
		string path = "/data/archive";
		fileSystem.File.WriteAllBytes(path + ".split0", [1]);
		fileSystem.File.WriteAllBytes(path + ".split1", []);
		fileSystem.File.WriteAllBytes(path + ".split2", [2]);

		using Stream stream = MultiFileStream.OpenRead(path, fileSystem);

		await Assert.That(stream.ReadByte()).IsEqualTo(1);
		await Assert.That(stream.ReadByte()).IsEqualTo(2);
		await Assert.That(stream.ReadByte()).IsEqualTo(-1);
	}

	[Test]
	public async Task WriteAtEndDoesNotLoopAndDoesNotExtendLogicalLength()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/data");
		string path = "/data/archive";
		fileSystem.File.WriteAllBytes(path + ".split0", [1]);
		fileSystem.File.WriteAllBytes(path + ".split1", [2]);

		using Stream stream = MultiFileStream.OpenRead(path, fileSystem);
		stream.Position = stream.Length;

		await Assert.ThrowsAsync<IOException>(() => Task.Run(() => stream.WriteByte(3)));
		await Assert.ThrowsAsync<IOException>(() => Task.Run(() => stream.Write([3], 0, 1)));
		await Assert.That(stream.Length).IsEqualTo(2);
		await Assert.That(fileSystem.File.ReadAllBytes(path + ".split1").SequenceEqual(new byte[] { 2 })).IsTrue();
	}

	[Test]
	public async Task SeekRejectsInvalidOriginAndOverflow()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/data");
		string path = "/data/archive";
		fileSystem.File.WriteAllBytes(path + ".split0", [1]);

		using Stream stream = MultiFileStream.OpenRead(path, fileSystem);
		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => stream.Seek(0, (SeekOrigin)int.MaxValue)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => stream.Seek(long.MinValue, SeekOrigin.End)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => stream.Seek(long.MaxValue, SeekOrigin.Current)));
	}
}
