using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimatorControllers;
using AssetRipper.SourceGenerated.Classes.ClassID_114;
using AssetRipper.SourceGenerated.Classes.ClassID_91;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.LayerConstant;
using AssetRipper.SourceGenerated.Subclasses.SelectorStateConstant;
using AssetRipper.SourceGenerated.Subclasses.StateMachineConstant;

namespace AssetRipper.Tests;

public class AnimatorControllerSharedBehaviourTests
{
	[Test]
	public async Task SharedStateMachineBehaviourIsClonedAndReferencesAreRedirected()
	{
		UnityVersion version = new(6000, 0, 67);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controllers", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IMonoBehaviour sharedBehaviour = collection.CreateMonoBehaviour();
		sharedBehaviour.Name = "Shared Behaviour";
		IAnimatorController firstController = CreateController(collection, sharedBehaviour);
		IAnimatorController secondController = CreateController(collection, sharedBehaviour);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		IMonoBehaviour firstBehaviour = firstController.AnimatorLayers[0].StateMachine.TryGetAsset(collection)!.StateMachineBehavioursP.Single()!;
		IMonoBehaviour secondBehaviour = secondController.AnimatorLayers[0].StateMachine.TryGetAsset(collection)!.StateMachineBehavioursP.Single()!;
		await Assert.That(firstBehaviour).IsSameReferenceAs(sharedBehaviour);
		await Assert.That(secondBehaviour == firstBehaviour).IsFalse();
		await Assert.That(firstBehaviour.MainAsset).IsSameReferenceAs(firstController);
		await Assert.That(secondBehaviour.MainAsset).IsSameReferenceAs(secondController);
		await Assert.That(secondBehaviour.Name).IsEqualTo(sharedBehaviour.Name);
	}

	private static IAnimatorController CreateController(ProcessedAssetCollection collection, IMonoBehaviour behaviour)
	{
		IAnimatorController controller = collection.CreateAnimatorController();
		controller.TOS.Add(1, "Base Layer");
		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = 1;
		IStateMachineConstant stateMachine = controller.Controller.StateMachineArray.AddNew().Data;
		SelectorStateConstant entry = stateMachine.SelectorStateConstantArray!.AddNew().Data;
		entry.FullPathID = 1;
		entry.IsEntry = true;
		SelectorStateConstant exit = stateMachine.SelectorStateConstantArray.AddNew().Data;
		exit.FullPathID = 1;
		controller.StateMachineBehavioursP.Add(behaviour);
		controller.StateMachineBehaviourVectorDescription!.StateMachineBehaviourIndices.Add(0);
		var range = controller.StateMachineBehaviourVectorDescription.StateMachineBehaviourRanges.AddNew();
		range.Key.SetValues(0, 1);
		range.Value.Count = 1;
		return controller;
	}
}
