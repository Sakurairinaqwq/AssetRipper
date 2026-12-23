using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimatorControllers;
using AssetRipper.SourceGenerated.Classes.ClassID_91;
using AssetRipper.SourceGenerated.Classes.ClassID_319;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.AnimatorControllerLayer;
using AssetRipper.SourceGenerated.Subclasses.LayerConstant;
using AssetRipper.SourceGenerated.Subclasses.SelectorStateConstant;
using AssetRipper.SourceGenerated.Subclasses.StateMachineConstant;

namespace AssetRipper.Tests;

public class AnimatorControllerMaskTests
{
	[Test]
	public async Task LayerMasksArePreservedByLayerIndex()
	{
		UnityVersion version = new(6000, 0, 67);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		AddStateMachine(controller, 1);

		IAnimatorControllerLayer firstOriginalLayer = controller.AnimatorLayers.AddNew();
		IAvatarMask firstMask = collection.CreateAvatarMask();
		firstMask.Name = "First Mask";
		firstOriginalLayer.Mask.SetAsset(collection, firstMask);

		IAnimatorControllerLayer secondOriginalLayer = controller.AnimatorLayers.AddNew();
		IAvatarMask secondMask = collection.CreateAvatarMask();
		secondMask.Name = "Second Mask";
		secondOriginalLayer.Mask.SetAsset(collection, secondMask);

		AddLayer(controller, "First Layer", 0);
		AddLayer(controller, "Second Layer", 0);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		await Assert.That(controller.AnimatorLayers.Count).IsEqualTo(2);
		await Assert.That(controller.AnimatorLayers[0].Mask.TryGetAsset(controller.Collection)).IsSameReferenceAs(firstMask);
		await Assert.That(controller.AnimatorLayers[1].Mask.TryGetAsset(controller.Collection)).IsSameReferenceAs(secondMask);
	}

	private static void AddLayer(IAnimatorController controller, string name, uint stateMachineIndex)
	{
		uint nameId = (uint)controller.Controller.LayerArray.Count + 1;
		controller.TOS.Add(nameId, name);
		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = nameId;
		layer.StateMachineIndex = stateMachineIndex;
	}

	private static void AddStateMachine(IAnimatorController controller, uint fullPathId)
	{
		IStateMachineConstant stateMachine = controller.Controller.StateMachineArray.AddNew().Data;
		SelectorStateConstant entry = stateMachine.SelectorStateConstantArray!.AddNew().Data;
		entry.FullPathID = fullPathId;
		entry.IsEntry = true;
		SelectorStateConstant exit = stateMachine.SelectorStateConstantArray!.AddNew().Data;
		exit.FullPathID = fullPathId;
		exit.IsEntry = false;
	}
}
