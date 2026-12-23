using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimatorControllers;
using AssetRipper.SourceGenerated.Classes.ClassID_91;
using AssetRipper.SourceGenerated.Classes.ClassID_1102;
using AssetRipper.SourceGenerated.Classes.ClassID_1107;
using AssetRipper.SourceGenerated.Classes.ClassID_1101;
using AssetRipper.SourceGenerated.Classes.ClassID_206;
using AssetRipper.SourceGenerated.Classes.ClassID_207;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.LayerConstant;
using AssetRipper.SourceGenerated.Subclasses.StateMachineConstant;
using AssetRipper.SourceGenerated.Subclasses.StateConstant;
using AssetRipper.SourceGenerated.Subclasses.BlendTreeConstant;
using AssetRipper.SourceGenerated.Subclasses.BlendTreeNodeConstant;
using BlendTreeType = AssetRipper.SourceGenerated.Enums.BlendTreeType_1;

namespace AssetRipper.Tests;

public class AnimatorStateMachineContextTests
{
	[Test]
	public async Task BlendTreeNodeArrayReadersHandleMissingChildData()
	{
		UnityVersion version = new(5, 0, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateConstant stateConstant = controller.Controller.StateMachineArray.AddNew().Data.StateConstantArray.AddNew().Data;
		IBlendTreeNodeConstant node = stateConstant.BlendTreeConstantArray.AddNew().Data.NodeArray.AddNew().Data;

		node.BlendType = (uint)BlendTreeType.Simple1D;
		await Assert.That(node.GetThreshold(0)).IsEqualTo(0f);
		node.BlendType = (uint)BlendTreeType.FreeformCartesian2D;
		await Assert.That(node.GetPosition(0)).IsEqualTo(default(System.Numerics.Vector2));
		node.BlendType = (uint)BlendTreeType.Direct;
		await Assert.That(node.TryGetDirectBlendParameter(0, out _)).IsFalse();
	}

	[Test]
	public async Task InvalidDefaultStateIndexFallsBackToAnAvailableState()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateMachineConstant stateMachineConstant = controller.Controller.StateMachineArray.AddNew().Data;
		stateMachineConstant.DefaultState = uint.MaxValue - 1;
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = stateMachineConstant.StateConstantArray.AddNew().Data;
		stateConstant.ID = 1;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 1;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 1;
		}
		if (stateConstant.Has_NameID())
		{
			controller.TOS.Add(3, "State");
			stateConstant.NameID = 3;
		}

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		await Assert.That(stateMachine.DefaultStateP).IsNotNull();
		await Assert.That(stateMachine.DefaultStateP!.Name).IsEqualTo("State");
	}

	[Test]
	public async Task InvalidStateTransitionDestinationsAreSkipped()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		controller.Controller.StateMachineArray.AddNew();
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = controller.Controller.StateMachineArray[0].Data.StateConstantArray.AddNew().Data;
		stateConstant.ID = 1;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 1;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 1;
		}
		if (stateConstant.Has_NameID())
		{
			controller.TOS.Add(3, "State");
			stateConstant.NameID = 3;
		}
		stateConstant.TransitionConstantArray.AddNew().Data.DestinationState = 0;
		stateConstant.TransitionConstantArray.AddNew().Data.DestinationState = 1;
		stateConstant.TransitionConstantArray.AddNew().Data.DestinationState = uint.MaxValue;

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		await Assert.That(stateMachine.StatesP.Count).IsEqualTo(1);
		IAnimatorState animatorState = stateMachine.StatesP[0]!;
		var orderedTransitions = stateMachine.OrderedTransitions!;
		await Assert.That(orderedTransitions.Count).IsEqualTo(1);
		var transitions = orderedTransitions.GetValue(0)!;
		await Assert.That(transitions.Count).IsEqualTo(1);
		var transition = transitions[0].TryGetAsset(stateMachine.Collection)!;
		await Assert.That(transition.DestinationStateP).IsSameReferenceAs(animatorState);
	}

	[Test]
	public async Task MissingAnimationClipMotionDoesNotAbortControllerRecovery()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateMachineConstant stateMachineConstant = controller.Controller.StateMachineArray.AddNew().Data;
		stateMachineConstant.DefaultState = 0;
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = stateMachineConstant.StateConstantArray.AddNew().Data;
		stateConstant.ID = 1;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 1;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 1;
		}
		if (stateConstant.Has_NameID())
		{
			controller.TOS.Add(3, "State");
			stateConstant.NameID = 3;
		}
		IBlendTreeConstant blendTree = stateConstant.BlendTreeConstantArray.AddNew().Data;
		blendTree.NodeArray.AddNew().Data.ClipID = 0;

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		IAnimatorState state = stateMachine.StatesP[0]!;
		await Assert.That(state.Name.String).IsEqualTo("State");
		await Assert.That(state.MotionP).IsNull();
	}

	[Test]
	public async Task MissingBlendTreeChildDoesNotAbortControllerRecovery()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateMachineConstant stateMachineConstant = controller.Controller.StateMachineArray.AddNew().Data;
		stateMachineConstant.DefaultState = 0;
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = stateMachineConstant.StateConstantArray.AddNew().Data;
		stateConstant.ID = 1;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 1;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 1;
		}
		if (stateConstant.Has_NameID())
		{
			controller.TOS.Add(3, "State");
			stateConstant.NameID = 3;
		}
		IBlendTreeConstant blendTree = stateConstant.BlendTreeConstantArray.AddNew().Data;
		var rootNode = blendTree.NodeArray.AddNew().Data;
		rootNode.ChildIndices.Add(uint.MaxValue);

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		IAnimatorState state = stateMachine.StatesP[0]!;
		await Assert.That(state.Name.String).IsEqualTo("State");
		IMotion? recoveredMotion = state.Has_Motions()
			? state.MotionsP.FirstOrDefault()
			: state.MotionP;
		await Assert.That(recoveredMotion).IsNotNull();
		IBlendTree? recoveredBlendTree = recoveredMotion as IBlendTree;
		await Assert.That(recoveredBlendTree).IsNotNull();
		await Assert.That(recoveredBlendTree!.Childs.Count).IsEqualTo(1);
	}

	[Test]
	public async Task MalformedBlendTreeChildDataDoesNotProduceNonFiniteTimeScale()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateMachineConstant stateMachineConstant = controller.Controller.StateMachineArray.AddNew().Data;
		stateMachineConstant.DefaultState = 0;
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = stateMachineConstant.StateConstantArray.AddNew().Data;
		stateConstant.ID = 1;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 1;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 1;
		}
		if (stateConstant.Has_NameID())
		{
			controller.TOS.Add(3, "State");
			stateConstant.NameID = 3;
		}
		IBlendTreeConstant blendTree = stateConstant.BlendTreeConstantArray.AddNew().Data;
		IBlendTreeNodeConstant rootNode = blendTree.NodeArray.AddNew().Data;
		rootNode.ChildIndices.Add(1);
		blendTree.NodeArray.AddNew();

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		IAnimatorState state = stateMachine.StatesP[0]!;
		IMotion? recoveredMotion = state.Has_Motions() ? state.MotionsP.FirstOrDefault() : state.MotionP;
		IBlendTree recoveredBlendTree = (IBlendTree)recoveredMotion!;
		await Assert.That(recoveredBlendTree.Childs.Count).IsEqualTo(1);
		await Assert.That(float.IsFinite(recoveredBlendTree.Childs[0].TimeScale)).IsTrue();
	}

	[Test]
	public async Task CyclicBlendTreeNodesDoNotOverflowControllerRecovery()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateMachineConstant stateMachineConstant = controller.Controller.StateMachineArray.AddNew().Data;
		stateMachineConstant.DefaultState = 0;
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = stateMachineConstant.StateConstantArray.AddNew().Data;
		stateConstant.ID = 1;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 1;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 1;
		}
		if (stateConstant.Has_NameID())
		{
			controller.TOS.Add(3, "State");
			stateConstant.NameID = 3;
		}
		IBlendTreeConstant blendTree = stateConstant.BlendTreeConstantArray.AddNew().Data;
		blendTree.NodeArray.AddNew().Data.ChildIndices.Add(1);
		blendTree.NodeArray.AddNew().Data.ChildIndices.Add(0);

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		IAnimatorState state = stateMachine.StatesP[0]!;
		IMotion? recoveredMotion = state.Has_Motions() ? state.MotionsP.FirstOrDefault() : state.MotionP;
		await Assert.That(recoveredMotion).IsNotNull();
		await Assert.That(recoveredMotion).IsTypeOf<IBlendTree>();
	}

	[Test]
	public async Task MissingAnimatorStringTableEntriesDoNotAbortControllerRecovery()
	{
		UnityVersion version = new(4, 7, 0);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		IStateMachineConstant stateMachineConstant = controller.Controller.StateMachineArray.AddNew().Data;
		stateMachineConstant.DefaultState = 0;
		controller.TOS.Add(1, "Base.State");
		controller.TOS.Add(2, "Base");

		IStateConstant stateConstant = stateMachineConstant.StateConstantArray.AddNew().Data;
		stateConstant.ID = 777;
		if (stateConstant.Has_PathID())
		{
			stateConstant.PathID = 777;
		}
		if (stateConstant.Has_FullPathID())
		{
			stateConstant.FullPathID = 777;
		}
		if (stateConstant.Has_NameID())
		{
			stateConstant.NameID = 999;
		}
		stateConstant.TagID = 998;
		stateConstant.SpeedParamID = 997;
		stateConstant.MirrorParamID = 996;
		stateConstant.CycleOffsetParamID = 995;
		stateConstant.TimeParamID = 994;

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 2;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine stateMachine = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		IAnimatorState state = stateMachine.StatesP[0]!;
		await Assert.That(state.Name.String).IsEqualTo("State_999");
		await Assert.That(state.Tag.String).IsEmpty();
		await Assert.That(state.SpeedParameter?.String ?? string.Empty).IsEmpty();
		await Assert.That(controller.AnimatorLayers[0].Name.String).IsEqualTo("Base");
	}
}
