namespace AssetRipper.Export.UnityProjects;

internal static class AtomicExportFile
{
	public static void WriteAtomically(FileSystem fileSystem, string destinationPath, Action<Stream> write)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentNullException.ThrowIfNull(write);

		string temporaryPath = CreateTemporarySiblingPath(fileSystem, destinationPath);
		bool committed = false;
		try
		{
			using (Stream stream = fileSystem.File.Create(temporaryPath))
			{
				write(stream);
			}

			fileSystem.File.Move(temporaryPath, destinationPath, overwrite: true);
			committed = true;
		}
		finally
		{
			if (!committed)
			{
				TryDelete(fileSystem, temporaryPath);
			}
		}
	}

	public static string CreateTemporarySiblingPath(FileSystem fileSystem, string destinationPath)
	{
		string directoryPath = fileSystem.Path.GetDirectoryName(destinationPath)
			?? throw new ArgumentException("An output path must have a parent directory.", nameof(destinationPath));

		string temporaryPath;
		do
		{
			temporaryPath = fileSystem.Path.Join(directoryPath, $".assetripper-{Guid.NewGuid():N}.tmp");
		}
		while (fileSystem.File.Exists(temporaryPath) || fileSystem.Directory.Exists(temporaryPath));

		return temporaryPath;
	}

	/// <summary>
	/// Removes an incomplete temporary output without replacing an exception already
	/// raised while writing or committing the final output.
	/// </summary>
	public static void TryDelete(FileSystem fileSystem, string? path)
	{
		if (path is null)
		{
			return;
		}

		try
		{
			if (fileSystem.File.Exists(path))
			{
				fileSystem.File.Delete(path);
			}
		}
		catch
		{
			// Best effort cleanup must not mask the original export failure.
		}
	}
}

/// <summary>
/// Keeps a set of related export files recoverable until all new outputs have been
/// produced. Existing files are moved to sibling backups, which makes rollback
/// independent of file size.
/// </summary>
internal sealed class AtomicExportFileSet : IDisposable
{
	private readonly FileSystem fileSystem;
	private readonly (string TargetPath, string? BackupPath)[] files;
	private int fileCount;
	private bool committed;
	private bool rolledBack;

	public AtomicExportFileSet(FileSystem fileSystem, ReadOnlySpan<string> targetPaths)
	{
		this.fileSystem = fileSystem;
		files = new (string, string?)[targetPaths.Length];
		try
		{
			for (int i = 0; i < targetPaths.Length; i++)
			{
				string targetPath = targetPaths[i];
				if (targetPaths[..i].Contains(targetPath))
				{
					continue;
				}
				string? backupPath = null;
				if (fileSystem.File.Exists(targetPath))
				{
					backupPath = AtomicExportFile.CreateTemporarySiblingPath(fileSystem, targetPath);
					fileSystem.File.Move(targetPath, backupPath, overwrite: false);
				}
				files[fileCount++] = (targetPath, backupPath);
			}
		}
		catch (Exception exception)
		{
			try
			{
				Rollback();
			}
			catch (Exception rollbackException)
			{
				throw new AggregateException("Export file backup failed and rollback was incomplete.", exception, rollbackException);
			}
			throw;
		}
	}

	public void Commit()
	{
		committed = true;
		foreach ((_, string? backupPath) in files.AsSpan(0, fileCount))
		{
			AtomicExportFile.TryDelete(fileSystem, backupPath);
		}
	}

	public void Dispose()
	{
		if (!committed && !rolledBack)
		{
			Rollback();
		}
	}

	private void Rollback()
	{
		if (rolledBack)
		{
			return;
		}

		Exception? firstException = null;
		for (int i = fileCount - 1; i >= 0; i--)
		{
			(string targetPath, string? backupPath) = files[i];
			try
			{
				if (backupPath is null)
				{
					if (fileSystem.File.Exists(targetPath))
					{
						fileSystem.File.Delete(targetPath);
					}
				}
				else
				{
					fileSystem.File.Move(backupPath, targetPath, overwrite: true);
				}
			}
			catch (Exception exception)
			{
				firstException ??= exception;
			}
		}

		rolledBack = true;
		if (firstException is not null)
		{
			throw new IOException("Failed to restore one or more previous export files.", firstException);
		}
	}
}
