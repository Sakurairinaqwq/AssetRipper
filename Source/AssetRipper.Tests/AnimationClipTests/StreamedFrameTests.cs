using AssetRipper.IO.Endian;
using AssetRipper.Primitives;
using AssetRipper.Processing.AnimationClips.Editor;
using System.Buffers.Binary;

namespace AssetRipper.Tests.AnimationClipTests;

public class StreamedFrameTests
{
	[Test]
	public async Task RejectsCurveCountThatExceedsRemainingDataBeforeAllocating()
	{
		byte[] data = new byte[sizeof(float) + sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeof(float)), int.MaxValue);

		await Assert.ThrowsAsync<EndOfStreamException>(() => Task.Run(() => ReadFrame(data)));
	}

	[Test]
	public async Task CollapsesThreeDuplicateCurveIndicesToTheLastCurve()
	{
		const int curveCount = 3;
		const int bytesPerCurve = sizeof(int) + sizeof(float) * 4;
		byte[] data = new byte[sizeof(float) + sizeof(int) + curveCount * bytesPerCurve];
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(sizeof(float)), curveCount);
		for (int i = 0; i < curveCount; i++)
		{
			int curveOffset = sizeof(float) + sizeof(int) + i * bytesPerCurve;
			BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(curveOffset), 7);
			int valueOffset = curveOffset + sizeof(int) + sizeof(float) * 3;
			BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(valueOffset), BitConverter.SingleToInt32Bits(i + 1));
		}

		StreamedFrame frame = ReadFrame(data);

		await Assert.That(frame.Curves.Length).IsEqualTo(1);
		await Assert.That(frame.Curves[0].Value).IsEqualTo(3f);
	}

	private static StreamedFrame ReadFrame(byte[] data)
	{
		EndianSpanReader reader = new(data, EndianType.LittleEndian);
		StreamedFrame frame = new();
		frame.Read(ref reader, new UnityVersion(2017, 1, 0));
		return frame;
	}
}
