using AssetRipper.Assets;
using AssetRipper.SourceGenerated.Classes.ClassID_189;
using AssetRipper.SourceGenerated.Classes.ClassID_43;
using AssetRipper.SourceGenerated.Extensions;

namespace AssetRipper.Export.UnityProjects.Project;

public sealed class YamlStreamedAssetExportCollection : AssetExportCollection<IUnityObjectBase>
{
	public YamlStreamedAssetExportCollection(IAssetExporter assetExporter, IUnityObjectBase asset) : base(assetExporter, asset)
	{
	}

	protected override bool ExportInner(IExportContainer container, string filePath, string dirPath, FileSystem fileSystem)
	{
		return Asset switch
		{
			IMesh mesh => ExportMesh(container, filePath, dirPath, mesh, fileSystem),
			IImageTexture texture => ExportTexture(container, filePath, dirPath, texture, fileSystem),
			_ => false,
		};
	}

	private bool ExportMesh(IExportContainer container, string filePath, string dirPath, IMesh mesh, FileSystem fileSystem)
	{
		if (!mesh.Has_StreamData())
		{
			return base.ExportInner(container, filePath, dirPath, fileSystem);
		}

		mesh.StreamData.GetValues(out Utf8String path, out ulong offset, out uint size);
		bool hasVertexData = mesh.VertexData.Data.Length != 0;
		try
		{
			if (!hasVertexData && mesh.StreamData.IsSet())
			{
				byte[]? data = mesh.StreamData.GetContent(mesh.Collection);
				if (data.IsNullOrEmpty())
				{
					return false;
				}
				mesh.VertexData.Data = data;
			}
			mesh.StreamData.ClearValues();
			return base.ExportInner(container, filePath, dirPath, fileSystem);
		}
		finally
		{
			if (!hasVertexData)
			{
				mesh.VertexData.Data = [];
			}
			mesh.StreamData.SetValues(path, offset, size);
		}
	}

	private bool ExportTexture(IExportContainer container, string filePath, string dirPath, IImageTexture texture, FileSystem fileSystem)
	{
		if (!texture.Has_StreamData_C189())
		{
			return base.ExportInner(container, filePath, dirPath, fileSystem);
		}

		texture.StreamData_C189.GetValues(out Utf8String path, out ulong offset, out uint size);
		bool hasImageData = texture.ImageData_C189.Length != 0;
		try
		{
			if (!hasImageData)
			{
				byte[]? data = texture.StreamData_C189.GetContent(texture.Collection);
				if (data.IsNullOrEmpty())
				{
					return false;
				}
				texture.ImageData_C189 = data;
			}
			texture.StreamData_C189.ClearValues();
			return base.ExportInner(container, filePath, dirPath, fileSystem);
		}
		finally
		{
			if (!hasImageData)
			{
				texture.ImageData_C189 = [];
			}
			texture.StreamData_C189.SetValues(path, offset, size);
		}
	}
}
