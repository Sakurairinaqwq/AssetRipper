using AssetRipper.SourceGenerated.Subclasses.BlendTreeNodeConstant;
using System.Numerics;
using BlendTreeType = AssetRipper.SourceGenerated.Enums.BlendTreeType_1;

namespace AssetRipper.SourceGenerated.Extensions;

public static class BlendTreeNodeConstantExtensions
{
	public static float GetThreshold(this IBlendTreeNodeConstant constant, int index)
	{
		if (index < 0)
		{
			return 0.0f;
		}

		if (constant.Has_Blend1dData())
		{
			if (constant.BlendTypeE == BlendTreeType.Simple1D)
			{
				IReadOnlyList<float> thresholds = constant.Blend1dData.Data.ChildThresholdArray;
				return index < thresholds.Count ? thresholds[index] : 0.0f;
			}
		}
		else if (constant.Has_ChildThresholdArray())
		{
			return index < constant.ChildThresholdArray.Count ? constant.ChildThresholdArray[index] : 0.0f;
		}
		return 0.0f;
	}

	public static Vector2 GetPosition(this IBlendTreeNodeConstant constant, int index)
	{
		if (index >= 0 && constant.Has_Blend2dData() && constant.BlendTypeE != BlendTreeType.Simple1D && constant.BlendTypeE != BlendTreeType.Direct)
		{
			if (index < constant.Blend2dData.Data.ChildPositionArray.Count
				&& constant.Blend2dData.Data.ChildPositionArray[index] is { } position)
			{
				return position;
			}
		}
		return default;
	}

	public static float GetMinThreshold(this IBlendTreeNodeConstant constant)
	{
		if (constant.Has_Blend1dData() && constant.BlendTypeE == BlendTreeType.Simple1D)
		{
			return constant.Blend1dData.Data.ChildThresholdArray.Count > 0
				? constant.Blend1dData.Data.ChildThresholdArray.Min()
				: 0.0f;
		}
		return 0.0f;
	}

	public static float GetMaxThreshold(this IBlendTreeNodeConstant constant)
	{
		if (constant.Has_Blend1dData() && constant.BlendTypeE == BlendTreeType.Simple1D)
		{
			return constant.Blend1dData.Data.ChildThresholdArray.Count > 0
				? constant.Blend1dData.Data.ChildThresholdArray.Max()
				: 1.0f;
		}
		return 1.0f;
	}

	public static bool TryGetDirectBlendParameter(this IBlendTreeNodeConstant constant, int index, out uint parameter)
	{
		if (index >= 0 && constant.Has_BlendDirectData() && constant.BlendTypeE == BlendTreeType.Direct)
		{
			IReadOnlyList<uint> parameters = constant.BlendDirectData.Data.ChildBlendEventIDArray;
			if (index < parameters.Count)
			{
				parameter = parameters[index];
				return true;
			}
		}
		parameter = default;
		return false;
	}

	public static bool IsBlendTree(this IBlendTreeNodeConstant constant) => constant.ChildIndices.Count > 0;
}
