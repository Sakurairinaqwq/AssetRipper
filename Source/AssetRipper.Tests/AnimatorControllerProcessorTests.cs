using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles;
using AssetRipper.Primitives;
using AssetRipper.Processing;
using AssetRipper.Processing.AnimatorControllers;
using AssetRipper.SourceGenerated.Classes.ClassID_91;
using AssetRipper.SourceGenerated.Extensions;
using AssetRipper.SourceGenerated.Subclasses.LayerConstant;
using AssetRipper.SourceGenerated.Subclasses.SelectorStateConstant;
using AssetRipper.SourceGenerated.Subclasses.StateMachineConstant;
using AssetRipper.SourceGenerated.Subclasses.ValueConstant;
using AssetRipper.SourceGenerated.NativeEnums.Animation;

namespace AssetRipper.Tests;

public class AnimatorControllerProcessorTests
{
	[Test]
	[Arguments("4.7.0")]
	[Arguments("5.0.0")]
	[Arguments("6000.0.67")]
	public async Task SyncedLayersReferenceTheControllerLayerInsteadOfTheStateMachineIndex(string versionString)
	{
		UnityVersion version = UnityVersion.Parse(versionString);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		AddStateMachine(controller, 1);
		AddStateMachine(controller, 2);

		AddLayer(controller, "Base Layer", 0, 0);
		AddLayer(controller, "Base Layer Synced", 0, 1);
		AddLayer(controller, "Upper Body", 1, 0);
		AddLayer(controller, "Upper Body Synced", 1, 1);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		await Assert.That(controller.AnimatorLayers.Count).IsEqualTo(4);
		await Assert.That(controller.AnimatorLayers[0].SyncedLayerIndex).IsEqualTo(-1);
		await Assert.That(controller.AnimatorLayers[1].SyncedLayerIndex).IsEqualTo(0);
		await Assert.That(controller.AnimatorLayers[2].SyncedLayerIndex).IsEqualTo(-1);
		await Assert.That(controller.AnimatorLayers[3].SyncedLayerIndex).IsEqualTo(2);
		await Assert.That(controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection))
			.IsSameReferenceAs(controller.AnimatorLayers[1].StateMachine.TryGetAsset(controller.Collection));
		await Assert.That(controller.AnimatorLayers[2].StateMachine.TryGetAsset(controller.Collection))
			.IsSameReferenceAs(controller.AnimatorLayers[3].StateMachine.TryGetAsset(controller.Collection));
	}

	[Test]
	public async Task MissingStateMachineReferencesLeaveLayersUnresolved()
	{
		UnityVersion version = new(6000, 0, 67);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		controller.Controller.StateMachineArray.AddNew();

		AddLayer(controller, "Missing Base", 0, 1);
		AddLayer(controller, "Out Of Range", 4, 0);
		AddLayer(controller, "Synced Out Of Range", 4, 1);

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		await Assert.That(controller.AnimatorLayers.Count).IsEqualTo(3);
		await Assert.That(controller.AnimatorLayers[0].StateMachine.TryGetAsset(controller.Collection)).IsNull();
		await Assert.That(controller.AnimatorLayers[0].SyncedLayerIndex).IsEqualTo(-1);
		await Assert.That(controller.AnimatorLayers[1].StateMachine.TryGetAsset(controller.Collection)).IsNull();
		await Assert.That(controller.AnimatorLayers[1].SyncedLayerIndex).IsEqualTo(-1);
		await Assert.That(controller.AnimatorLayers[2].StateMachine.TryGetAsset(controller.Collection)).IsNull();
		await Assert.That(controller.AnimatorLayers[2].SyncedLayerIndex).IsEqualTo(-1);
	}

	[Test]
	public async Task InvalidParameterDefaultIndexDoesNotAbortControllerRecovery()
	{
		UnityVersion version = new(6000, 0, 67);
		GameBundle bundle = new();
		ProcessedAssetCollection collection = bundle.AddNewProcessedCollection("Controller", version);
		collection.SetLayout(version, BuildTarget.NoTarget, TransferInstructionFlags.SerializeGameRelease);
		IAnimatorController controller = collection.CreateAnimatorController();
		controller.TOS.Add(1, "MissingDefault");
		IValueConstant missingDefault = controller.Controller.Values.Data.ValueArray.AddNew();
		missingDefault.ID = 1;
		missingDefault.Type = (int)AnimatorControllerParameterType.Bool;
		missingDefault.Index = uint.MaxValue;
		controller.TOS.Add(2, "FutureParameterType");
		IValueConstant futureParameterType = controller.Controller.Values.Data.ValueArray.AddNew();
		futureParameterType.ID = 2;
		futureParameterType.Type = int.MaxValue;
		futureParameterType.Index = uint.MaxValue;
		IValueConstant missingName = controller.Controller.Values.Data.ValueArray.AddNew();
		missingName.ID = uint.MaxValue;
		missingName.Type = (int)AnimatorControllerParameterType.Float;
		missingName.Index = uint.MaxValue;
		controller.Controller.DefaultValues.Data.BoolValues.Clear();

		using BaseManager assemblyManager = new(_ => { });
		GameData gameData = new(bundle, version, assemblyManager, null);
		new AnimatorControllerProcessor().Process(gameData);

		await Assert.That(controller.AnimatorParameters.Count).IsEqualTo(3);
		await Assert.That(controller.AnimatorParameters[0].Name).IsEqualTo("MissingDefault");
		await Assert.That(controller.AnimatorParameters[0].Type).IsEqualTo((int)AnimatorControllerParameterType.Bool);
		await Assert.That(controller.AnimatorParameters[0].DefaultBool).IsFalse();
		await Assert.That(controller.AnimatorParameters[1].Name).IsEqualTo("FutureParameterType");
		await Assert.That(controller.AnimatorParameters[1].Type).IsEqualTo(int.MaxValue);
		await Assert.That(controller.AnimatorParameters[2].Name).IsEqualTo("Parameter_4294967295");
		await Assert.That(controller.AnimatorParameters[2].Type).IsEqualTo((int)AnimatorControllerParameterType.Float);
	}

	private static void AddLayer(IAnimatorController controller, string name, uint stateMachineIndex, uint synchronizedLayerIndex)
	{
		uint nameId = (uint)controller.Controller.LayerArray.Count + 1;
		controller.TOS.Add(nameId, name);
		ILayerConstant layer = controller.Controller.LayerArray.AddNew().Data;
		layer.Binding = nameId;
		layer.StateMachineIndex = stateMachineIndex;
		layer.StateMachineSynchronizedLayerIndex = synchronizedLayerIndex;
	}

	private static void AddStateMachine(IAnimatorController controller, uint fullPathId)
	{
		IStateMachineConstant stateMachine = controller.Controller.StateMachineArray.AddNew().Data;
		if (stateMachine.Has_SelectorStateConstantArray())
		{
			SelectorStateConstant entry = stateMachine.SelectorStateConstantArray.AddNew().Data;
			entry.FullPathID = fullPathId;
			entry.IsEntry = true;
			SelectorStateConstant exit = stateMachine.SelectorStateConstantArray.AddNew().Data;
			exit.FullPathID = fullPathId;
			exit.IsEntry = false;
		}
	}
}
