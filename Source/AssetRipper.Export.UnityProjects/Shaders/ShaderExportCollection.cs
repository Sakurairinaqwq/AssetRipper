using AssetRipper.Assets;
using AssetRipper.Assets.Cloning;
using AssetRipper.Assets.Generics;
using AssetRipper.SourceGenerated.Classes.ClassID_1007;
using AssetRipper.SourceGenerated.Classes.ClassID_48;
using AssetRipper.SourceGenerated.Subclasses.PPtr_Texture;

namespace AssetRipper.Export.UnityProjects.Shaders;

public class ShaderExportCollection : AssetExportCollection<IShader>
{
	public ShaderExportCollection(ShaderExporterBase assetExporter, IShader asset) : base(assetExporter, asset)
	{
	}

	protected override IUnityObjectBase CreateImporter(IExportContainer container)
	{
		IShaderImporter importer = ShaderImporter.Create(container.File, container.ExportVersion);
		CopyDefaultTextures(importer);
		if (importer.Has_NonModifiableTextures() && Asset.Has_NonModifiableTextures())
		{
			PPtrConverter converter = new(Asset, importer);
			foreach ((Utf8String name, PPtr_Texture_5 pptr) in Asset.NonModifiableTextures)
			{
				AssetPair<Utf8String, PPtr_Texture_5> pair = importer.NonModifiableTextures.AddNew();
				pair.Key = name;
				pair.Value.CopyValues(pptr, converter);
			}
		}
		if (importer.Has_AssetBundleName_R() && Asset.AssetBundleName is not null)
		{
			importer.AssetBundleName_R = Asset.AssetBundleName;
		}
		return importer;
	}

	private void CopyDefaultTextures(IShaderImporter importer)
	{
		if (!Asset.Has_DefaultTextures() || Asset.DefaultTextures is not { Count: > 0 } defaultTextures)
		{
			return;
		}

		PPtrConverter converter = new(Asset, importer);
		if (importer.Has_DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_5())
		{
			foreach ((Utf8String name, IPPtr_Texture texture) in defaultTextures)
			{
				var pair = importer.DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_5.AddNew();
				pair.Key = name;
				pair.Value.CopyValues(texture, converter);
			}
		}
		else if (importer.Has_DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_3_5())
		{
			foreach ((Utf8String name, IPPtr_Texture texture) in defaultTextures)
			{
				var pair = importer.DefaultTextures_AssetList_AssetPair_Utf8String_PPtr_Texture_3_5.AddNew();
				pair.Key = name;
				pair.Value.CopyValues(texture, converter);
			}
		}
	}
}
