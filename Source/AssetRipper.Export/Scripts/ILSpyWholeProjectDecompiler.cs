using AssetRipper.IO.Files;
using ICSharpCode.Decompiler;
using ICSharpCode.Decompiler.CSharp.ProjectDecompiler;

namespace AssetRipper.Export.Scripts;

public class ILSpyWholeProjectDecompiler : WholeProjectDecompiler
{
	protected FileSystem FileSystem { get; }
	protected string OutputDirectory { get; }
	private readonly string projectRootPath;

	public ILSpyWholeProjectDecompiler(DecompilerSettings settings, ILSpyAssemblyResolver assemblyResolver, IProjectFileWriter projectFileWriter, FileSystem fileSystem, string outputDirectory, string projectDirectory)
		: base(settings, Guid.NewGuid(), assemblyResolver, projectFileWriter, NullAssemblyReferenceClassifier.Instance, null)
	{
		FileSystem = fileSystem;
		OutputDirectory = FileSystem.Path.GetFullPath(outputDirectory);
		projectRootPath = FileSystem.Path.GetFullPath(projectDirectory);
	}

	protected override void CreateDirectory(string path)
	{
		path = GetSafeOutputPath(path);
		try
		{
			FileSystem.Directory.Create(path);
		}
		catch (IOException)
		{
			FileSystem.File.Delete(path);
			FileSystem.Directory.Create(path);
		}
	}

	protected override TextWriter CreateFile(string path)
	{
		path = GetSafeOutputPath(path);
		Stream stream = FileSystem.File.Create(path);
		return new StreamWriter(stream);
	}

	/// <summary>
	/// Validates the existing output tree before library code writes files directly through
	/// <see cref="System.IO.File"/>. Those library paths cannot be redirected through
	/// <see cref="FileSystem"/>, so they must fail closed when an existing reparse point is found.
	/// </summary>
	protected void ValidateExistingOutputTree()
	{
		ValidateExistingPath(OutputDirectory);
		try
		{
			foreach (string directory in FileSystem.Directory.EnumerateDirectories(OutputDirectory, "*", SearchOption.AllDirectories))
			{
				ValidateExistingPath(directory);
			}
			foreach (string file in FileSystem.Directory.EnumerateFiles(OutputDirectory, "*", SearchOption.AllDirectories))
			{
				ValidateExistingPath(file);
			}
		}
		catch (DirectoryNotFoundException)
		{
			// The caller creates the output directory before decompilation. A concurrent removal
			// will be reported by the subsequent write instead of being treated as safe.
		}
	}

	protected void ValidateStrongNameKeyOutput(string targetDirectory)
	{
		if (StrongNameKeyFile is not null)
		{
			GetSafeOutputPath(FileSystem.Path.Join(targetDirectory, FileSystem.Path.GetFileName(StrongNameKeyFile)));
		}
	}

	protected override IEnumerable<ProjectItemInfo> WriteResourceFilesInProject(ICSharpCode.Decompiler.Metadata.MetadataFile module)
	{
		ValidateExistingOutputTree();
		return base.WriteResourceFilesInProject(module);
	}

	protected override IEnumerable<ProjectItemInfo> WriteResourceToFile(string fileName, string resourceName, Stream entryStream)
	{
		GetSafeOutputPath(FileSystem.Path.Join(OutputDirectory, fileName));
		return base.WriteResourceToFile(fileName, resourceName, entryStream);
	}

	protected override IEnumerable<ProjectItemInfo> WriteMiscellaneousFilesInProject(ICSharpCode.Decompiler.Metadata.PEFile module)
	{
		ValidateExistingOutputTree();
		foreach (string fileName in new[] { "app.ico", "app.manifest", "app.config" })
		{
			GetSafeOutputPath(FileSystem.Path.Join(OutputDirectory, fileName));
		}
		return base.WriteMiscellaneousFilesInProject(module);
	}

	public void DecompileProjectSafe(ICSharpCode.Decompiler.Metadata.MetadataFile file, string targetDirectory, CancellationToken cancellationToken = default)
	{
		GetSafeOutputPath(targetDirectory);
		ValidateExistingOutputTree();
		ValidateStrongNameKeyOutput(targetDirectory);
		base.DecompileProject(file, targetDirectory, cancellationToken);
	}

	private void ValidateExistingPath(string path)
	{
		if (FileSystem.Directory.HasReparsePointInPath(projectRootPath, path))
		{
			throw new IOException($"Decompiler output '{path}' contains a reparse point.");
		}
	}

	private string GetSafeOutputPath(string path)
	{
		string fullPath = FileSystem.Path.GetFullPath(path);
		if (!IsWithinDirectory(OutputDirectory, fullPath)
			|| !IsWithinDirectory(projectRootPath, fullPath)
			|| FileSystem.Directory.HasReparsePointInPath(projectRootPath, fullPath))
		{
			throw new IOException($"Decompiler output '{path}' is outside its output directory or contains a reparse point.");
		}
		return fullPath;
	}

	private bool IsWithinDirectory(string directory, string path)
	{
		string relativePath = FileSystem.Path.GetRelativePath(directory, path);
		return !FileSystem.Path.IsPathRooted(relativePath)
			&& relativePath != ".."
			&& !relativePath.StartsWith("../", StringComparison.Ordinal)
			&& !relativePath.StartsWith("..\\", StringComparison.Ordinal);
	}
}
