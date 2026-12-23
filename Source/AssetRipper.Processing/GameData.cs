using AssetRipper.Assets.Bundles;
using AssetRipper.Assets.Collections;
using AssetRipper.Import.Structure;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Import.Structure.Platforms;

namespace AssetRipper.Processing;

public record GameData(
	GameBundle GameBundle,
	UnityVersion ProjectVersion,
	IAssemblyManager AssemblyManager,
	PlatformGameStructure? PlatformStructure) : IDisposable
{
	private GameStructure? Source { get; init; }

	public ProcessedAssetCollection AddNewProcessedCollection(string name)
	{
		return GameBundle.AddNewProcessedCollection(name, ProjectVersion);
	}

	public static GameData FromGameStructure(GameStructure gameStructure)
	{
		return new(gameStructure.FileCollection, gameStructure.FileCollection.GetMaxUnityVersion(), gameStructure.AssemblyManager, gameStructure.PlatformStructure)
		{
			Source = gameStructure,
		};
	}

	public void Dispose()
	{
		if (Source is not null)
		{
			Source.Dispose();
		}
		else
		{
			try
			{
				AssemblyManager.Dispose();
			}
			finally
			{
				GameBundle.Dispose();
			}
		}
		GC.SuppressFinalize(this);
	}
}
