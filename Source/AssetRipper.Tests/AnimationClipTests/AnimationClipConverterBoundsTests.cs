using AssetRipper.Processing.AnimationClips;
using AssetRipper.Processing.AnimationClips.Editor;

namespace AssetRipper.Tests.AnimationClipTests;

public sealed class AnimationClipConverterBoundsTests
{
	[Test]
	public async Task DenseClipAcceptsEnoughSamplesForDeclaredFramesAndCurves()
	{
		await Assert.That(() => AnimationClipConverter.EnsureDenseSampleArrayContainsRequiredSamples(2, 3, 6)).ThrowsNothing();
	}

	[Test]
	public async Task DenseClipRejectsSampleArrayShorterThanDeclaredFrameCurveProduct()
	{
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(
			() => AnimationClipConverter.EnsureDenseSampleArrayContainsRequiredSamples(2, 3, 5)));
	}

	[Test]
	public async Task DenseClipRejectsFrameCurveProductThatCannotFitInManagedSampleArray()
	{
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(
			() => AnimationClipConverter.EnsureDenseSampleArrayContainsRequiredSamples(uint.MaxValue, uint.MaxValue, int.MaxValue)));
	}

	[Test]
	[Arguments(0, 4, 4, true)]
	[Arguments(1, 4, 3, true)]
	[Arguments(1, 4, 4, false)]
	[Arguments(0, 0, 1, false)]
	[Arguments(int.MaxValue, int.MaxValue, 4, false)]
	public async Task TransformCurveGroupMustFitWithinCurveCount(int curveIndex, int curveCount, int dimension, bool expected)
	{
		await Assert.That(AnimationClipConverter.HasCompleteCurveGroup(curveIndex, curveCount, dimension)).IsEqualTo(expected);
	}

	[Test]
	public async Task StreamedTransformCurveGroupMustBeCompleteAndContiguous()
	{
		StreamedCurveKey[] complete = [new(4, default, 0), new(5, default, 0), new(6, default, 0), new(7, default, 0)];
		StreamedCurveKey[] incomplete = [new(4, default, 0), new(5, default, 0), new(9, default, 0)];

		await Assert.That(AnimationClipConverter.HasCompleteStreamedCurveGroup(complete, 0, 4, 4)).IsTrue();
		await Assert.That(AnimationClipConverter.HasCompleteStreamedCurveGroup(incomplete, 0, 4, 4)).IsFalse();
		await Assert.That(AnimationClipConverter.HasCompleteStreamedCurveGroup(complete, 1, 4, 4)).IsFalse();
		await Assert.That(AnimationClipConverter.HasCompleteStreamedCurveGroup(complete, 0, 4, int.MaxValue)).IsFalse();
	}

	[Test]
	public async Task StreamedCurveGroupMustContainOnlyFiniteCoefficientsAndValues()
	{
		StreamedCurveKey[] finite = [new(4, new(1, 2, 3), 4), new(5, default, 6)];
		StreamedCurveKey[] invalidCoefficient = [new(4, new(float.NaN, 0, 0), 4), new(5, default, 6)];
		StreamedCurveKey[] invalidValue = [new(4, default, float.PositiveInfinity), new(5, default, 6)];

		await Assert.That(AnimationClipConverter.HasFiniteStreamedCurveGroup(finite, 0, 2)).IsTrue();
		await Assert.That(AnimationClipConverter.HasFiniteStreamedCurveGroup(invalidCoefficient, 0, 2)).IsFalse();
		await Assert.That(AnimationClipConverter.HasFiniteStreamedCurveGroup(invalidValue, 0, 2)).IsFalse();
	}

	[Test]
	[Arguments(1f, 30f, true, 30)]
	[Arguments(float.NaN, 30f, false, 0)]
	[Arguments(-1f, 30f, false, 0)]
	[Arguments(1f, float.NaN, false, 0)]
	[Arguments(1f, float.PositiveInfinity, false, 0)]
	[Arguments(1f, 0f, false, 0)]
	[Arguments(1f, -1f, false, 0)]
	[Arguments(float.MaxValue, float.MaxValue, false, 0)]
	public async Task LastConstantFrameIndexRequiresFiniteNonnegativeStopTimeAndPositiveFiniteSampleRate(float stopTime, float sampleRate, bool expected, int expectedFrameIndex)
	{
		bool result = AnimationClipConverter.TryGetLastFrameIndex(stopTime, sampleRate, out int frameIndex);

		await Assert.That(result).IsEqualTo(expected);
		await Assert.That(frameIndex).IsEqualTo(expectedFrameIndex);
	}

	[Test]
	[Arguments(30f, true)]
	[Arguments(0f, false)]
	[Arguments(-1f, false)]
	[Arguments(float.NaN, false)]
	[Arguments(float.PositiveInfinity, false)]
	public async Task DenseSampleRateMustBeFiniteAndPositive(float sampleRate, bool expected)
	{
		await Assert.That(AnimationClipConverter.IsValidDenseSampleRate(sampleRate)).IsEqualTo(expected);
	}

	[Test]
	public async Task StreamedClipWordCountUsesCheckedByteLength()
	{
		await Assert.That(AnimationClipConverter.CalculateStreamedClipByteCount(5)).IsEqualTo(20);
		await Assert.ThrowsAsync<InvalidDataException>(() => Task.Run(
			() => AnimationClipConverter.CalculateStreamedClipByteCount(int.MaxValue)));
	}

	[Test]
	[Arguments(-1, 2, -1)]
	[Arguments(0, 2, 0)]
	[Arguments(1, 2, 1)]
	[Arguments(2, 2, -1)]
	[Arguments(int.MaxValue, 2, -1)]
	public async Task PPtrCurveMappingRejectsIndicesOutsideMapping(int index, int mappingCount, int expected)
	{
		await Assert.That(AnimationClipConverter.GetPPtrMappingIndex(index, mappingCount)).IsEqualTo(expected);
	}
}
