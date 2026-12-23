using AssetRipper.IO.Files.Streams.Smart;

namespace AssetRipper.IO.Files.Tests;

public class SmartStreamTests
{
	[Test]
	public async Task StreamsHaveTheCorrectStreamType()
	{

		{
			await Assert.That(SmartStream.CreateNull().StreamType).IsEqualTo(SmartStreamType.Null);
			await Assert.That(SmartStream.CreateTemp().StreamType).IsEqualTo(SmartStreamType.File);
			await Assert.That(SmartStream.CreateMemory().StreamType).IsEqualTo(SmartStreamType.Memory);
		}
	}

	[Test]
	public async Task MemoryStreamMaintainTheirLength()
	{
		const int Length = 64;
		SmartStream memoryStream = SmartStream.CreateMemory(new byte[Length]);
		await Assert.That(memoryStream.Length).IsEqualTo(Length);
	}

	[Test]
	public async Task RandomAccessPartialStreamSeeksRelativeToEnd()
	{
		using SmartStream baseStream = SmartStream.CreateTemp();
		baseStream.Write([1, 2, 3, 4]);
		using SmartStream partialStream = baseStream.CreatePartial(1, 2);

		await Assert.That(partialStream.Seek(-1, SeekOrigin.End)).IsEqualTo(1);
		await Assert.That(partialStream.ReadByte()).IsEqualTo(3);
		await Assert.That(partialStream.Seek(1, SeekOrigin.End)).IsEqualTo(3);
		await Assert.That(partialStream.Read(new byte[1])).IsZero();
	}

	[Test]
	public async Task RandomAccessPartialStreamRejectsNegativeAndOverflowingPositions()
	{
		using SmartStream baseStream = SmartStream.CreateTemp();
		baseStream.Write([1, 2, 3, 4]);
		using SmartStream partialStream = baseStream.CreatePartial(1, 2);

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Position = -1));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Position = long.MaxValue));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Seek(-1, SeekOrigin.Begin)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Seek(long.MaxValue, SeekOrigin.Current)));
		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => partialStream.Seek(0, (SeekOrigin)int.MaxValue)));

		await Assert.That(partialStream.Position).IsEqualTo(0);
		await Assert.That(partialStream.ReadByte()).IsEqualTo(2);
	}

	[Test]
	public async Task RandomAccessPartialRangeCanExceedArrayLength()
	{
		using SmartStream source = SmartStream.CreateTemp();
		long largeLength = (long)int.MaxValue + 1;
		source.SetLength(largeLength);

		using SmartStream partial = source.CreatePartial(0, largeLength);
		using SmartStream nestedPartial = partial.CreatePartial(1, largeLength - 1);

		await Assert.That(partial.Length).IsEqualTo(largeLength);
		await Assert.That(nestedPartial.Length).IsEqualTo(largeLength - 1);
	}

	[Test]
	public async Task LargePartialRangeStillRejectsArrayCopyFallback()
	{
		VirtualLengthFileSystem fileSystem = new();
		using SmartStream source = SmartStream.OpenRead("payload", fileSystem);

		await Assert.That(() => source.CreatePartial(0, (long)int.MaxValue + 1)).Throws<ArgumentOutOfRangeException>();
	}

	[Test]
	public async Task ToArrayMakesAPerfectCopyForMemorySmartStreams()
	{
		const int Length = 87;
		byte[] randomData = new Random(42).NextBytes(Length);
		SmartStream memoryStream = SmartStream.CreateMemory(randomData);
		await Assert.That(memoryStream.ToArray().SequenceEqual(randomData)).IsTrue();
	}

	[Test]
	public async Task FreedStreamsMustBeNull()
	{
		SmartStream stream = SmartStream.CreateMemory();

		{
			await Assert.That(stream.RefCount).IsEqualTo(1);
			await Assert.That(stream.IsNull).IsFalse();
			await Assert.That(stream.StreamType).IsEqualTo(SmartStreamType.Memory);
		}
		stream.FreeReference();

		{
			await Assert.That(stream.RefCount).IsZero();
			await Assert.That(stream.IsNull).IsTrue();
			await Assert.That(stream.StreamType).IsEqualTo(SmartStreamType.Null);
		}
	}

	[Test]
	public async Task NullStreamIsNullAndHasRefCountZero()
	{

		{
			await Assert.That(SmartStream.CreateNull().RefCount).IsZero();
			await Assert.That(SmartStream.CreateNull().IsNull).IsTrue();
		}
	}

	[Test]
	public async Task DisposedStreamThrowsForManyMembers()
	{

		{
			await Assert.That(() => SmartStream.CreateNull().Flush()).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().CanRead).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().CanSeek).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().CanWrite).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().Position).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().Length).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().RefCount).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().IsNull).ThrowsNothing();
			await Assert.That(() => _ = SmartStream.CreateNull().StreamType).ThrowsNothing();

			//Count should match up with the number of references to ThrowIfNull
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().ReadExactly(new byte[2], 1, 1)));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().ReadExactly(new byte[2])));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().ReadByte()));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().Seek(0, SeekOrigin.Begin)));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().SetLength(2)));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().Write(new byte[2], 1, 1)));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().Position = default));
			await Assert.ThrowsAsync<NullReferenceException>(() => Task.Run(() => SmartStream.CreateNull().ToArray()));
		}
	}

	private sealed class VirtualLengthFileSystem : FileSystem
	{
		public VirtualLengthFileSystem()
		{
			File = new VirtualLengthFileImplementation(this);
		}

		public override FileImplementation File { get; }
		public override DirectoryImplementation Directory => throw new NotSupportedException();
		public override PathImplementation Path => throw new NotSupportedException();
		public override string TemporaryDirectory { get; set; } = "/temp";

		private sealed class VirtualLengthFileImplementation(FileSystem fileSystem) : FileImplementation(fileSystem)
		{
			public override Stream OpenRead(string path) => new VirtualLengthStream();
		}
	}

	private sealed class VirtualLengthStream : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => true;
		public override bool CanWrite => false;
		public override long Length => (long)int.MaxValue + 1;
		public override long Position { get; set; }

		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => 0;
		public override int Read(Span<byte> buffer) => 0;
		public override long Seek(long offset, SeekOrigin origin)
		{
			long position = origin switch
			{
				SeekOrigin.Begin => offset,
				SeekOrigin.Current => Position + offset,
				SeekOrigin.End => Length + offset,
				_ => throw new ArgumentOutOfRangeException(nameof(origin)),
			};
			if (position < 0 || position > Length)
			{
				throw new ArgumentOutOfRangeException(nameof(offset));
			}
			return Position = position;
		}
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}
}
