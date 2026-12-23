using AssetRipper.Assets;
using AssetRipper.Assets.Cloning;
using AssetRipper.Assets.Collections;
using AssetRipper.Assets.Generics;
using AssetRipper.Import.Logging;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.SourceGenerated;
using AssetRipper.SourceGenerated.Classes.ClassID_1107;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Classes.ClassID_91;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.NativeEnums.Animation;
using AssetRipper.SourceGenerated.Subclasses.AnimatorControllerLayer;
using AssetRipper.SourceGenerated.Subclasses.AnimatorControllerParameter;
using AssetRipper.SourceGenerated.Subclasses.ControllerConstant;
using AssetRipper.SourceGenerated.Subclasses.LayerConstant;
using AssetRipper.SourceGenerated.Subclasses.ValueConstant;
using System.Diagnostics;

namespace AssetRipper.Processing.AnimatorControllers;

public sealed class AnimatorControllerProcessor : IAssetProcessor
{
	public void Process(GameData gameData)
	{
		Logger.Info(LogCategory.Processing, "Reconstruct AnimatorController Assets");

		List<IAnimatorController> animatorControllers = gameData.GameBundle
			.FetchAssetCollections()
			.Where(c => c.Flags.IsRelease())
			.SelectMany(c => c.OfType<IAnimatorController>())
			.ToList();

		if (animatorControllers.Count == 0)
		{
			return;
		}

		ProcessedAssetCollection processedCollection = gameData.AddNewProcessedCollection("Generated AnimatorController Dependencies");

		// Tracks which assets have already been mapped to an earlier AnimatorController
		HashSet<IUnityObjectBase> globallyClaimedAssets = new();

		// Created outside of the loop to avoid creating a new instance for each AnimatorController
		Dictionary<IUnityObjectBase, IUnityObjectBase> cloneMap = new();
		HashSet<IUnityObjectBase> claimedAssets = new();

		foreach (IAnimatorController controller in animatorControllers)
		{
			CloneSharedStateMachineBehaviours(controller, processedCollection, globallyClaimedAssets);
			Process(controller, processedCollection);

			// Duplicate any assets that have already been claimed by a previous AnimatorController
			{
				cloneMap.Clear();
				claimedAssets.Clear();

				claimedAssets.AddRange(controller.FetchEditorHierarchy().WhereNotNull());
				foreach (IUnityObjectBase asset in claimedAssets)
				{
					if (!globallyClaimedAssets.Add(asset))
					{
						IUnityObjectBase clonedAsset = processedCollection.CreateAsset(asset.ClassID, AssetFactory.Create);
						cloneMap.Add(asset, clonedAsset);
						globallyClaimedAssets.Add(clonedAsset);
					}
				}

				if (cloneMap.Count > 0)
				{
					MultipleReplacementAssetResolver resolver = new(cloneMap);
					foreach (IUnityObjectBase originalAsset in claimedAssets)
					{
						if (cloneMap.TryGetValue(originalAsset, out IUnityObjectBase? clonedAsset))
						{
							clonedAsset.CopyValues(originalAsset, new PPtrConverter(originalAsset.Collection, clonedAsset.Collection, resolver));
						}
					}
				}
			}

			foreach (IUnityObjectBase asset in controller.FetchEditorHierarchy().WhereNotNull())
			{
				if (asset.MainAsset != controller)
				{
					asset.MainAsset = controller;
				}
			}
		}
	}

	private static void CloneSharedStateMachineBehaviours(
		IAnimatorController controller,
		ProcessedAssetCollection processedCollection,
		HashSet<IUnityObjectBase> globallyClaimedAssets)
	{
		Dictionary<IUnityObjectBase, IUnityObjectBase> replacements = new();
		for (int i = 0; i < controller.StateMachineBehavioursP.Count; i++)
		{
			IMonoBehaviour? behaviour = controller.StateMachineBehavioursP[i];
			if (behaviour is not null && globallyClaimedAssets.Contains(behaviour) && !replacements.ContainsKey(behaviour))
			{
				IUnityObjectBase clone = processedCollection.CreateAsset(behaviour.ClassID, AssetFactory.Create);
				replacements.Add(behaviour, clone);
			}
		}

		if (replacements.Count == 0)
		{
			return;
		}

		MultipleReplacementAssetResolver resolver = new(replacements);
		foreach ((IUnityObjectBase original, IUnityObjectBase clone) in replacements)
		{
			clone.CopyValues(original, new PPtrConverter(original.Collection, clone.Collection, resolver));
		}

		var behaviours = controller.StateMachineBehavioursP;
		for (int i = 0; i < behaviours.Count; i++)
		{
			IMonoBehaviour? behaviour = behaviours[i];
			if (behaviour is not null && replacements.TryGetValue(behaviour, out IUnityObjectBase? replacement))
			{
				behaviours[i] = (IMonoBehaviour)replacement;
			}
		}
	}

	private static void Process(IAnimatorController controller, ProcessedAssetCollection processedCollection)
	{
		IControllerConstant controllerConstant = controller.Controller;
		IAnimatorStateMachine?[] stateMachines = new IAnimatorStateMachine?[controllerConstant.StateMachineArray.Count];
		for (int i = 0; i < controllerConstant.StateMachineArray.Count; i++)
		{
			if (TryGetLayerIndexByStateMachineIndex(controllerConstant, (uint)i, out _))
			{
				stateMachines[i] = VirtualAnimationFactory.CreateRootAnimatorStateMachine(processedCollection, controller, i);
			}
			else
			{
				Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' state machine #{i} has no unsynchronized layer.");
			}
		}

		controller.AnimatorParameters.Clear();
		controller.AnimatorParameters.Capacity = controllerConstant.Values.Data.ValueArray.Count;
		for (int i = 0; i < controllerConstant.Values.Data.ValueArray.Count; i++)
		{
			IAnimatorControllerParameter newParameter = controller.AnimatorParameters.AddNew();
			InitializeParameter(newParameter, controller, i);
		}

		IAnimatorControllerLayer[] originalLayers = controller.AnimatorLayers.ToArray();
		controller.AnimatorLayers.Clear();
		controller.AnimatorLayers.Capacity = controllerConstant.LayerArray.Count;
		for (int i = 0; i < controllerConstant.LayerArray.Count; i++)
		{
			uint stateMachineIndex = controllerConstant.LayerArray[i].Data.StateMachineIndex;
			IAnimatorStateMachine? stateMachine = stateMachineIndex < (uint)stateMachines.Length
				? stateMachines[(int)stateMachineIndex]
				: null;
			if (stateMachine is null)
			{
				Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' layer #{i} references missing state machine #{stateMachineIndex}.");
			}

			IAnimatorControllerLayer newLayer = controller.AnimatorLayers.AddNew();
			IAnimatorControllerLayer? originalLayer = i < originalLayers.Length ? originalLayers[i] : null;
			InitializeLayer(newLayer, stateMachine, controller, i, originalLayer);
		}
	}

	private static bool TryGetLayerIndexByStateMachineIndex(IControllerConstant controllerConstant, uint stateMachineIndex, out int layerIndex)
	{
		for (int i = 0; i < controllerConstant.LayerArray.Count; i++)
		{
			ILayerConstant layer = controllerConstant.LayerArray[i].Data;
			if (layer.StateMachineIndex == stateMachineIndex && layer.StateMachineSynchronizedLayerIndex == 0)
			{
				layerIndex = i;
				return true;
			}
		}

		layerIndex = -1;
		return false;
	}

	private static void InitializeLayer(IAnimatorControllerLayer animatorControllerLayer, IAnimatorStateMachine? stateMachine, IAnimatorController controller, int layerIndex, IAnimatorControllerLayer? originalLayer)
	{
		ILayerConstant layer = controller.Controller.LayerArray[layerIndex].Data;

		animatorControllerLayer.Name = controller.TOS.TryGetValue(layer.Binding, out Utf8String? layerName)
			? layerName
			: new Utf8String($"Layer_{layerIndex}");

		animatorControllerLayer.StateMachine.SetAsset(controller.Collection, stateMachine);

		if (originalLayer is not null)
		{
			animatorControllerLayer.Mask.CopyValues(originalLayer.Mask, new PPtrConverter(controller.Collection, controller.Collection));
		}

		animatorControllerLayer.BlendingMode = layer.LayerBlendingMode;
		// Synced layers share a state machine, whose array index can differ from its base layer's index.
		if (layer.StateMachineSynchronizedLayerIndex == 0)
		{
			animatorControllerLayer.SyncedLayerIndex = -1;
		}
		else if (stateMachine is not null
			&& TryGetLayerIndexByStateMachineIndex(controller.Controller, layer.StateMachineIndex, out int syncedLayerIndex))
		{
			animatorControllerLayer.SyncedLayerIndex = syncedLayerIndex;
		}
		else
		{
			Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' synchronized layer #{layerIndex} has no base layer for state machine #{layer.StateMachineIndex}.");
			animatorControllerLayer.SyncedLayerIndex = -1;
		}
		animatorControllerLayer.DefaultWeight = layer.DefaultWeight;
		animatorControllerLayer.IKPass = layer.IKPass;
		animatorControllerLayer.SyncedLayerAffectsTiming = layer.SyncedLayerAffectsTiming;
		if (animatorControllerLayer.Has_Controller())
		{
			animatorControllerLayer.Controller.SetAsset(controller.Collection, controller);
		}
	}

	private static void InitializeParameter(IAnimatorControllerParameter parameter, IAnimatorController controller, int paramIndex)
	{
		IValueConstant value = controller.Controller.Values.Data.ValueArray[paramIndex];
		if (controller.TOS.TryGetValue(value.ID, out Utf8String? parameterName))
		{
			parameter.Name = parameterName;
		}
		else
		{
			parameter.Name = new Utf8String($"Parameter_{value.ID}");
			Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' parameter #{paramIndex} references missing or ambiguous name ID {value.ID}.");
		}
		AnimatorControllerParameterType type = value.GetTypeValue();
		switch (type)
		{
			case AnimatorControllerParameterType.Trigger:
			case AnimatorControllerParameterType.Bool:
				if (TryGetDefaultValue(controller.Controller.DefaultValues.Data.BoolValues, value.Index, out bool defaultBool))
				{
					parameter.DefaultBool = defaultBool;
				}
				else
				{
					Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' parameter '{parameter.Name}' references missing default bool value #{value.Index}.");
				}
				break;

			case AnimatorControllerParameterType.Int:
				if (TryGetDefaultValue(controller.Controller.DefaultValues.Data.IntValues, value.Index, out int defaultInt))
				{
					parameter.DefaultInt = defaultInt;
				}
				else
				{
					Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' parameter '{parameter.Name}' references missing default int value #{value.Index}.");
				}
				break;

			case AnimatorControllerParameterType.Float:
				if (TryGetDefaultValue(controller.Controller.DefaultValues.Data.FloatValues, value.Index, out float defaultFloat))
				{
					parameter.DefaultFloat = defaultFloat;
				}
				else
				{
					Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' parameter '{parameter.Name}' references missing default float value #{value.Index}.");
				}
				break;

			default:
				Logger.Warning(LogCategory.Processing, $"AnimatorController '{controller.Name}' parameter '{parameter.Name}' has unsupported parameter type '{type}'. Its serialized type is preserved, but no default value was assigned.");
				break;
		}
		parameter.Type = (int)type;
		if (parameter.Has_Controller())
		{
			parameter.Controller.SetAsset(controller.Collection, controller);
		}
	}

	private static bool TryGetDefaultValue<T>(AccessListBase<T> values, uint index, out T value) where T : notnull
	{
		if (index < (uint)values.Count)
		{
			value = values[(int)index];
			return true;
		}

		value = default!;
		return false;
	}
}
