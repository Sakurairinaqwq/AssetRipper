using AssetRipper.IO.Files.Streams;

namespace AssetRipper.IO.Files.Tests;

public class PartialStreamTests
{
	[Test]
	public async Task PartialStreamReadByteStopsAtItsEnd()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		baseStream.Position = 1;
		using PartialStream partialStream = new(baseStream, 1, 2);

		await Assert.That(partialStream.ReadByte()).IsEqualTo(2);
		await Assert.That(partialStream.ReadByte()).IsEqualTo(3);
		await Assert.That(partialStream.ReadByte()).IsEqualTo(-1);
	}

	[Test]
	public async Task PartialStreamCannotSeekBeforeItsStart()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		using PartialStream partialStream = new(baseStream, 1, 2);

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Seek(-1, SeekOrigin.Begin)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Seek(-3, SeekOrigin.End)));
	}

	[Test]
	public async Task PartialStreamRejectsInvalidRange()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);

		await Assert.ThrowsAsync<ArgumentNullException>(() => Task.Run(() => new PartialStream(null!, 0, 0)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => new PartialStream(baseStream, -1, 1)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => new PartialStream(baseStream, 0, -1)));
		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => new PartialStream(baseStream, 3, 2)));
		await Assert.ThrowsAsync<ArgumentException>(() => Task.Run(() => new PartialStream(baseStream, long.MaxValue, 1)));
	}

	[Test]
	public async Task PartialStreamPositionCannotExceedItsLength()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		using PartialStream partialStream = new(baseStream, 1, 2);

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Position = 3));
		await Assert.That(partialStream.Position).IsEqualTo(0);
	}

	[Test]
	public async Task PartialStreamPositionsBaseAtItsStartAndStopsReadsAtItsEnd()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		baseStream.Position = 4;
		using PartialStream partialStream = new(baseStream, 1, 2);
		byte[] buffer = new byte[4];

		await Assert.That(baseStream.Position).IsEqualTo(1);
		await Assert.That(partialStream.Read(buffer, 0, buffer.Length)).IsEqualTo(2);
		await Assert.That(buffer[0]).IsEqualTo((byte)2);
		await Assert.That(buffer[1]).IsEqualTo((byte)3);
		await Assert.That(baseStream.Position).IsEqualTo(3);
		await Assert.That(partialStream.ReadByte()).IsEqualTo(-1);
	}

	[Test]
	public async Task PartialStreamReadByteReturnsEndOfStreamWhenBaseStreamEndsEarly()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		using PartialStream partialStream = new(baseStream, 1, 3);
		baseStream.SetLength(2);

		await Assert.That(partialStream.ReadByte()).IsEqualTo(2);
		await Assert.That(partialStream.ReadByte()).IsEqualTo(-1);
	}

	[Test]
	public async Task PartialStreamRejectsBasePositionsOutsideItsRange()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		using PartialStream partialStream = new(baseStream, 1, 2);
		baseStream.Position = 0;

		await Assert.ThrowsAsync<IOException>(() => Task.Run(() => partialStream.ReadByte()));
	}

	[Test]
	public async Task PartialStreamValidatesReadArgumentsAtItsEnd()
	{
		using MemoryStream baseStream = new([1, 2, 3]);
		using PartialStream partialStream = new(baseStream, 1, 1);
		partialStream.Position = partialStream.Length;

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Read(new byte[1], 2, 0)));
		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Read(new byte[1], 0, -1)));
	}

	[Test]
	public async Task PartialStreamRejectsWritesPastItsEndWithoutWritingToBase()
	{
		using MemoryStream baseStream = new([1, 2, 3, 4]);
		using PartialStream partialStream = new(baseStream, 1, 2);
		partialStream.Position = 1;

		await Assert.ThrowsAsync<IOException>(() => Task.Run(() => partialStream.Write([8, 9], 0, 2)));
		await Assert.That(partialStream.Position).IsEqualTo(1);
		await Assert.That(baseStream.ToArray().SequenceEqual(new byte[] { 1, 2, 3, 4 })).IsTrue();
	}

	[Test]
	public async Task PartialStreamRejectsOverflowingWriteBounds()
	{
		using LargeLengthStream baseStream = new();
		using PartialStream partialStream = new(baseStream, 0, long.MaxValue);
		partialStream.Position = long.MaxValue - 1;

		await Assert.ThrowsAsync<IOException>(() => Task.Run(() => partialStream.Write([8, 9], 0, 2)));
		await Assert.That(baseStream.WriteWasCalled).IsFalse();
	}

	[Test]
	public async Task PartialStreamRejectsOverflowingSeekBounds()
	{
		using LargeLengthStream baseStream = new();
		using PartialStream partialStream = new(baseStream, 0, long.MaxValue);
		partialStream.Position = long.MaxValue - 1;

		await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Task.Run(() => partialStream.Seek(2, SeekOrigin.Current)));
		await Assert.That(partialStream.Position).IsEqualTo(long.MaxValue - 1);
	}

	[Test]
	public async Task PartialStreamLeaveOpenOnlyLeavesTheBaseStreamOpen()
	{
		MemoryStream baseStream = new([1, 2, 3]);
		PartialStream partialStream = new(baseStream, 1, 2, leaveOpen: true);

		partialStream.Dispose();

		await Assert.That(baseStream.CanRead).IsTrue();
		await Assert.That(partialStream.CanRead).IsFalse();
		await Assert.ThrowsAsync<ObjectDisposedException>(() => Task.Run(() => partialStream.ReadByte()));
		baseStream.Dispose();
	}

	[Test]
	public async Task PartialStreamDisposeClosesBaseStreamWhenLeaveOpenIsFalse()
	{
		MemoryStream baseStream = new([1, 2, 3]);
		PartialStream partialStream = new(baseStream, 1, 2, leaveOpen: false);

		partialStream.Dispose();

		await Assert.That(baseStream.CanRead).IsFalse();
		await Assert.That(partialStream.CanRead).IsFalse();
	}

	private sealed class LargeLengthStream : Stream
	{
		public bool WriteWasCalled { get; private set; }

		public override bool CanRead => true;
		public override bool CanSeek => true;
		public override bool CanWrite => true;
		public override long Length => long.MaxValue;
		public override long Position { get; set; }

		public override void Flush() { }
		public override int Read(byte[] buffer, int offset, int count) => 0;
		public override int Read(Span<byte> buffer) => 0;
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => WriteWasCalled = true;
	}
}
