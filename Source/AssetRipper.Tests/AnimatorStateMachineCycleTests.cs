using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Checksum;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimatorControllers;
using AssetRipper.SourceGenerated.Classes.ClassID_1101;
using AssetRipper.SourceGenerated.Classes.ClassID_91;
using AssetRipper.SourceGenerated.Classes.ClassID_1102;
using AssetRipper.SourceGenerated.Classes.ClassID_1107;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.ChildAnimatorState;
using AssetRipper.SourceGenerated.Subclasses.ChildAnimatorStateMachine;
using AssetRipper.SourceGenerated.Subclasses.LayerConstant;
using AssetRipper.SourceGenerated.Subclasses.SelectorStateConstant;
using AssetRipper.SourceGenerated.Subclasses.StateConstant;
using AssetRipper.SourceGenerated.Subclasses.StateMachineConstant;

namespace AssetRipper.Tests;

public class AnimatorStateMachineCycleTests
{
	[Test]
	public async Task MissingIntermediateStateMachinePathDoesNotAbortRecovery()
	{
		UnityVersion version = new(6000, 0, 67);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();

		IStateMachineConstant stateMachine = controller.Controller.StateMachineArray.AddNew().Data;
		uint rootPathId = Crc32Algorithm.HashUTF8("Root");
		uint childPathId = Crc32Algorithm.HashUTF8("Root.Sub.Child");
		AddSelector(stateMachine, rootPathId, isEntry: true);
		AddSelector(stateMachine, rootPathId, isEntry: false);
		AddSelector(stateMachine, childPathId, isEntry: true);
		AddSelector(stateMachine, childPathId, isEntry: false);

		controller.TOS.Add(1, "Root");
		controller.TOS.Add(2, "Root.Sub.Child.State");
		controller.TOS.Add(3, "State");
		IStateConstant childState = stateMachine.StateConstantArray.AddNew().Data;
		childState.NameID = 3;
		childState.FullPathID = 2;

		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 1;
		layer.StateMachineIndex = 0;

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine root = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		await Assert.That(root.ChildStateMachines!.Count).IsEqualTo(1);
		IAnimatorStateMachine intermediate = root.ChildStateMachines[0].StateMachine.TryGetAsset(root.Collection)!;
		await Assert.That(intermediate.Name.String).IsEqualTo("Sub");
		await Assert.That(intermediate.ChildStateMachines!.Count).IsEqualTo(1);
		IAnimatorStateMachine child = intermediate.ChildStateMachines[0].StateMachine.TryGetAsset(root.Collection)!;
		await Assert.That(child.Name.String).IsEqualTo("Child");
		await Assert.That(child.ChildStates!.Count).IsEqualTo(1);
		IAnimatorState recoveredState = child.ChildStates[0].State.TryGetAsset(child.Collection)!;
		await Assert.That(recoveredState.Name.String).IsEqualTo("State");
	}

	[Test]
	[Arguments("5.0.0", false, 1, true)]
	[Arguments("5.0.0", true, 1, true)]
	[Arguments("6000.0.67", false, 1, true)]
	[Arguments("6000.0.67", true, 1, true)]
	[Arguments("6000.0.67", false, 2, true)]
	[Arguments("6000.0.67", true, 2, true)]
	[Arguments("6000.0.67", false, 2, false)]
	[Arguments("6000.0.67", true, 2, false)]
	public async Task UnknownStateMachineExitTransitionsProduceAnAcyclicHierarchy(string versionString, bool hasState, int unknownCount, bool closeCycle)
	{
		UnityVersion version = UnityVersion.Parse(versionString);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();

		IStateMachineConstant stateMachine = controller.Controller.StateMachineArray.AddNew().Data;
		uint rootPathId = Crc32Algorithm.HashUTF8("Base Layer");
		AddSelector(stateMachine, rootPathId, isEntry: true);
		AddSelector(stateMachine, rootPathId, isEntry: false);
		for (int i = 0; i < unknownCount; i++)
		{
			uint fullPathId = (uint)i + 2;
			AddSelector(stateMachine, fullPathId, isEntry: true);
			SelectorStateConstant unknownExit = AddSelector(stateMachine, fullPathId, isEntry: false);
			if (closeCycle || i + 1 < unknownCount)
			{
				int parentIndex = (i + 1) % unknownCount;
				unknownExit.TransitionConstantArray.AddNew().Data.Destination = (uint)(30003 + parentIndex * 2);
			}
		}

		controller.TOS.Add(1, "Base Layer");
		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 1;
		layer.StateMachineIndex = 0;
		if (hasState)
		{
			controller.TOS.Add(3, "Base Layer.State");
			controller.TOS.Add(4, "State");
			IStateConstant state = stateMachine.StateConstantArray.AddNew().Data;
			state.NameID = 4;
			state.FullPathID = 3;
		}

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IAnimatorStateMachine root = controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)!;
		HashSet<IAnimatorStateMachine> visited = new(ReferenceEqualityComparer.Instance) { root };
		Stack<IAnimatorStateMachine> pending = new();
		pending.Push(root);
		while (pending.TryPop(out IAnimatorStateMachine? parent))
		{
			foreach (ChildAnimatorStateMachine child in parent.ChildStateMachines!)
			{
				IAnimatorStateMachine? childStateMachine = child.StateMachine.TryGetAsset(parent.Collection);
				if (childStateMachine is null)
				{
					continue;
				}

				await Assert.That(visited.Add(childStateMachine)).IsTrue();
				pending.Push(childStateMachine);
			}
		}
		await Assert.That(visited.Count).IsEqualTo(unknownCount + 1);
		if (unknownCount == 2)
		{
			await Assert.That(root.ChildStateMachines!.Count).IsEqualTo(closeCycle ? 2 : 1);
		}
	}

	private static SelectorStateConstant AddSelector(IStateMachineConstant stateMachine, uint fullPathId, bool isEntry)
	{
		SelectorStateConstant selector = stateMachine.SelectorStateConstantArray!.AddNew().Data;
		selector.FullPathID = fullPathId;
		selector.IsEntry = isEntry;
		return selector;
	}
}
