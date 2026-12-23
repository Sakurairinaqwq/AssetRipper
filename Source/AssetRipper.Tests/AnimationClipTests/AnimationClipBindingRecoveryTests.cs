using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Checksum;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimationClips;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_74;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Extensions.Enums.AnimationClip.GenericBinding;
using AssetRipper.SourceGenerated.Subclasses.DenseClip;
using AssetRipper.SourceGenerated.Subclasses.GenericBinding;
using AssetRipper.SourceGenerated.Subclasses.Keyframe_Quaternionf;
using AssetRipper.SourceGenerated.Subclasses.Keyframe_Vector3f;

namespace AssetRipper.Tests.AnimationClipTests;

public sealed class AnimationClipBindingRecoveryTests
{
	[Test]
	public async Task InvalidTransformAttributeSkipsAmbiguousFollowingCurvesWithoutMisattribution()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding firstScalarBinding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		firstScalarBinding.SetClassID(ClassIDType.GameObject);
		firstScalarBinding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");
		IGenericBinding invalidTransformBinding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		invalidTransformBinding.SetClassID(ClassIDType.Transform);
		invalidTransformBinding.Attribute = 0;
		IGenericBinding lastScalarBinding = clip.ClipBindingConstant_C74.GenericBindings.AddNew();
		lastScalarBinding.SetClassID(ClassIDType.GameObject);
		lastScalarBinding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		DenseClip dense = clip.MuscleClip_C74!.Clip.Data.DenseClip;
		dense.FrameCount = 1;
		dense.CurveCount = 3;
		dense.SampleRate = 60;
		dense.SampleArray.Add(1f);
		dense.SampleArray.Add(4f);
		dense.SampleArray.Add(10f);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		await Assert.That(clip.FloatCurves_C74.Count).IsEqualTo(1);
		await Assert.That(clip.FloatCurves_C74.Single().Attribute).IsEqualTo("m_IsActive");
		await Assert.That(clip.FloatCurves_C74.Single().Curve.Curve.Single().Value).IsEqualTo(1f);
	}

	[Test]
	[Arguments(TransformType.Translation)]
	[Arguments(TransformType.Rotation)]
	[Arguments(TransformType.Scaling)]
	[Arguments(TransformType.EulerRotation)]
	public async Task RectTransformBindingsPreserveTheirDimensionsAndFollowingScalarCurve(TransformType transformType)
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding transformBinding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		transformBinding.SetClassID(ClassIDType.RectTransform);
		transformBinding.Attribute = (uint)transformType;
		IGenericBinding scalarBinding = clip.ClipBindingConstant_C74.GenericBindings.AddNew();
		scalarBinding.SetClassID(ClassIDType.GameObject);
		scalarBinding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		int dimension = transformType.GetDimension();
		DenseClip dense = clip.MuscleClip_C74!.Clip.Data.DenseClip;
		dense.FrameCount = 1;
		dense.CurveCount = (uint)(dimension + 1);
		dense.SampleRate = 60;
		for (int component = 0; component < dimension; component++)
		{
			dense.SampleArray.Add(component + 1);
		}
		dense.SampleArray.Add(10f);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		if (transformType == TransformType.Rotation)
		{
			IKeyframe_Quaternionf key = clip.RotationCurves_C74.Single().Curve.Curve.Single();
			await Assert.That(key.Value.X).IsEqualTo(1f);
			await Assert.That(key.Value.Y).IsEqualTo(2f);
			await Assert.That(key.Value.Z).IsEqualTo(3f);
			await Assert.That(key.Value.W).IsEqualTo(4f);
		}
		else
		{
			IKeyframe_Vector3f key = transformType switch
			{
				TransformType.Translation => clip.PositionCurves_C74.Single().Curve.Curve.Single(),
				TransformType.Scaling => clip.ScaleCurves_C74.Single().Curve.Curve.Single(),
				_ => clip.EulerCurves_C74!.Single().Curve.Curve.Single(),
			};
			await Assert.That(key.Value.X).IsEqualTo(1f);
			await Assert.That(key.Value.Y).IsEqualTo(2f);
			await Assert.That(key.Value.Z).IsEqualTo(3f);
		}

		await Assert.That(clip.FloatCurves_C74.Single().Attribute).IsEqualTo("m_IsActive");
		await Assert.That(clip.FloatCurves_C74.Single().Curve.Curve.Single().Value).IsEqualTo(10f);
	}

	[Test]
	public async Task DenseScalarCurveSkipsNonFiniteSamplesAndPreservesFiniteFrames()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.GameObject);
		binding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		DenseClip dense = clip.MuscleClip_C74!.Clip.Data.DenseClip;
		dense.FrameCount = 3;
		dense.CurveCount = 1;
		dense.SampleRate = 30;
		dense.SampleArray.Add(1);
		dense.SampleArray.Add(float.NaN);
		dense.SampleArray.Add(3);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		var keys = clip.FloatCurves_C74.Single().Curve.Curve.ToArray();
		await Assert.That(keys.Length).IsEqualTo(2);
		await Assert.That(keys.All(key => float.IsFinite(key.Time) && float.IsFinite(key.Value))).IsTrue();
		await Assert.That(keys.Select(key => key.Value).SequenceEqual([1f, 3f])).IsTrue();
	}

	[Test]
	public async Task TruncatedDenseSamplesAreSkippedWithoutAbortingClipProcessing()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.GameObject);
		binding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		DenseClip dense = clip.MuscleClip_C74!.Clip.Data.DenseClip;
		dense.FrameCount = 2;
		dense.CurveCount = 1;
		dense.SampleRate = 30;
		dense.SampleArray.Add(1f);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		await Assert.That(clip.FloatCurves_C74.Count).IsEqualTo(0);
	}

	[Test]
	[Arguments(float.NaN, .5f, 1f)]
	[Arguments(float.PositiveInfinity, .5f, 1f)]
	[Arguments(.5f, float.NaN, 1f)]
	[Arguments(.5f, float.NegativeInfinity, 1f)]
	[Arguments(.5f, 0f, float.NaN)]
	[Arguments(.5f, 0f, float.PositiveInfinity)]
	public async Task StreamedScalarCurveSkipsNonFiniteFrameKeyOrCoefficient(float frameTime, float coefficientX, float value)
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.GameObject);
		binding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		var streamedClip = clip.MuscleClip_C74!.Clip.Data.StreamedClip;
		AddFrame(streamedClip, float.MinValue, []);
		AddFrame(streamedClip, frameTime, [(0, coefficientX, 0f, 0f, value)]);
		AddFrame(streamedClip, float.PositiveInfinity, []);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		await Assert.That(clip.FloatCurves_C74.Count).IsEqualTo(0);

		static void AddFrame(AssetRipper.SourceGenerated.Subclasses.StreamedClip.IStreamedClip streamedClip, float time, (int Index, float CoefficientX, float CoefficientY, float CoefficientZ, float Value)[] curves)
		{
			streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(time));
			streamedClip.Data.Add((uint)curves.Length);
			foreach ((int index, float coefficientX, float coefficientY, float coefficientZ, float curveValue) in curves)
			{
				streamedClip.Data.Add(unchecked((uint)index));
				streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(coefficientX));
				streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(coefficientY));
				streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(coefficientZ));
				streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(curveValue));
			}
		}
	}

	[Test]
	public async Task NonFiniteStopTimeUsesFiniteConstantCurveTime()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.GameObject);
		binding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");
		var muscleClip = clip.MuscleClip_C74 ?? throw new InvalidOperationException("The animation clip has no muscle data.");
		muscleClip.StopTime = float.NaN;
		muscleClip.Clip.Data.ConstantClip!.Data.Add(7f);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		var key = clip.FloatCurves_C74.Single().Curve.Curve.Single();
		await Assert.That(float.IsFinite(key.Time)).IsTrue();
		await Assert.That(key.Time).IsEqualTo(0f);
		await Assert.That(key.Value).IsEqualTo(7f);
	}

	[Test]
	public async Task StreamedClipWithoutUnityDummyFrameKeepsItsFinalCurveFrame()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.GameObject);
		binding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		AddFrame(clip, 0f, 1f);
		AddFrame(clip, 1f, 3f);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		var keys = clip.FloatCurves_C74.Single().Curve.Curve.ToArray();
		await Assert.That(keys.Select(key => key.Value).SequenceEqual([1f, 3f])).IsTrue();
		await Assert.That(keys.Select(key => key.Time).SequenceEqual([0f, 1f])).IsTrue();
		await Assert.That(keys[0].OutSlope).IsEqualTo(float.PositiveInfinity);
		await Assert.That(keys[1].InSlope).IsEqualTo(0f);

		static void AddFrame(IAnimationClip clip, float time, float value)
		{
			var streamedClip = clip.MuscleClip_C74!.Clip.Data.StreamedClip;
			streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(time));
			streamedClip.Data.Add(1);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(value));
		}
	}

	[Test]
	public async Task StreamedTransformStepKeepsKeysWithInfiniteTangents()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.Transform);
		binding.Attribute = (uint)TransformType.Translation;

		var streamedClip = clip.MuscleClip_C74!.Clip.Data.StreamedClip;
		AddFrame(streamedClip, 0f, [1f, 2f, 3f]);
		AddFrame(streamedClip, 1f, [4f, 2f, 3f]);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		var keys = clip.PositionCurves_C74.Single().Curve.Curve.ToArray();
		await Assert.That(keys.Length).IsEqualTo(2);
		await Assert.That(keys[0].Value.X).IsEqualTo(1f);
		await Assert.That(keys[1].Value.X).IsEqualTo(4f);
		await Assert.That(keys[0].OutSlope.X).IsEqualTo(float.PositiveInfinity);
		await Assert.That(keys[1].InSlope.X).IsEqualTo(0f);

		static void AddFrame(AssetRipper.SourceGenerated.Subclasses.StreamedClip.IStreamedClip streamedClip, float time, float[] values)
		{
			streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(time));
			streamedClip.Data.Add((uint)values.Length);
			for (int i = 0; i < values.Length; i++)
			{
				streamedClip.Data.Add((uint)i);
				streamedClip.Data.Add(0);
				streamedClip.Data.Add(0);
				streamedClip.Data.Add(0);
				streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(values[i]));
			}
		}
	}

	[Test]
	public async Task StreamedScalarSlopeUsesNextFiniteFrameAfterInvalidFrame()
	{
		UnityVersion version = new(2022, 1);
		ProcessedAssetCollection collection = AssetCreator.CreateCollection(version);
		IAnimationClip clip = collection.CreateAnimationClip();
		IGenericBinding binding = clip.ClipBindingConstant_C74!.GenericBindings.AddNew();
		binding.SetClassID(ClassIDType.GameObject);
		binding.Attribute = Crc32Algorithm.HashUTF8("m_IsActive");

		var streamedClip = clip.MuscleClip_C74!.Clip.Data.StreamedClip;
		AddFrame(streamedClip, 0f, 1f);
		AddFrame(streamedClip, 1f, float.NaN);
		AddFrame(streamedClip, 2f, 3f);
		AddFrame(streamedClip, float.PositiveInfinity, float.NaN);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new((GameBundle)collection.Bundle, version, assemblyManager, null);
		AnimationClipConverter.Process(clip, new PathChecksumCache(gameData));

		var keys = clip.FloatCurves_C74.Single().Curve.Curve.ToArray();
		await Assert.That(keys.Length).IsEqualTo(2);
		await Assert.That(keys[0].Value).IsEqualTo(1f);
		await Assert.That(keys[1].Value).IsEqualTo(3f);
		await Assert.That(keys[0].OutSlope).IsEqualTo(float.PositiveInfinity);

		static void AddFrame(AssetRipper.SourceGenerated.Subclasses.StreamedClip.IStreamedClip streamedClip, float time, float value)
		{
			streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(time));
			streamedClip.Data.Add(1);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(0);
			streamedClip.Data.Add(BitConverter.SingleToUInt32Bits(value));
		}
	}
}
