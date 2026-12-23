using System.Diagnostics;

namespace AssetRipper.IO.Files;

public partial class LocalFileSystem : FileSystem
{
	public static LocalFileSystem Instance { get; } = new();
	private readonly object m_temporaryDirectoryLock = new();
	private string? m_temporaryDirectory;

	public partial class LocalFileImplementation
	{
		public override void Move(string sourcePath, string destinationPath, bool overwrite) => System.IO.File.Move(sourcePath, destinationPath, overwrite);
	}

	public partial class LocalDirectoryImplementation
	{
		public override void Create(string path) => System.IO.Directory.CreateDirectory(path);

		public override void Delete(string path) => System.IO.Directory.Delete(path, true);

		public override bool HasReparsePointInPath(string rootPath, string targetPath)
		{
			string fullRootPath = System.IO.Path.GetFullPath(rootPath);
			string currentPath = System.IO.Path.GetFullPath(targetPath);
			string relativePath = System.IO.Path.GetRelativePath(fullRootPath, currentPath);
			if (System.IO.Path.IsPathRooted(relativePath)
				|| relativePath == ".."
				|| relativePath.StartsWith($"..{System.IO.Path.DirectorySeparatorChar}", StringComparison.Ordinal)
				|| relativePath.StartsWith($"..{System.IO.Path.AltDirectorySeparatorChar}", StringComparison.Ordinal))
			{
				return true;
			}

			StringComparison pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
			while (true)
			{
				if (IsReparsePoint(currentPath))
				{
					return true;
				}
				if (string.Equals(currentPath, fullRootPath, pathComparison))
				{
					return false;
				}

				string? parentPath = System.IO.Path.GetDirectoryName(currentPath);
				if (string.IsNullOrEmpty(parentPath) || string.Equals(parentPath, currentPath, pathComparison))
				{
					return true;
				}
				currentPath = parentPath;
			}
		}

		private static bool IsReparsePoint(string path)
		{
			try
			{
				return (System.IO.File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
			}
			catch (FileNotFoundException)
			{
				return false;
			}
			catch (DirectoryNotFoundException)
			{
				return false;
			}
			catch (IOException)
			{
				return true;
			}
			catch (UnauthorizedAccessException)
			{
				return true;
			}
			catch (System.Security.SecurityException)
			{
				return true;
			}
		}
	}

	public static string ExecutingDirectory => AppContext.BaseDirectory;

	private string LocalTemporaryDirectory => Path.Join(ExecutingDirectory, "temp", GetRandomString()[0..4]);

	private string SystemTemporaryDirectory => Path.Join(System.IO.Path.GetTempPath(), "AssetRipper", GetRandomString()[0..4]);

	public override string TemporaryDirectory
	{
		get
		{
			lock (m_temporaryDirectoryLock)
			{
				if (string.IsNullOrEmpty(m_temporaryDirectory))
				{
					string localTemporaryDirectory = LocalTemporaryDirectory;
					Debug.Assert(!Directory.Exists(localTemporaryDirectory));
					try
					{
						Directory.Create(localTemporaryDirectory);
						File.WriteAllText(Path.Join(localTemporaryDirectory, ".WriteTest"), "test");
						Directory.Delete(localTemporaryDirectory);
						m_temporaryDirectory = localTemporaryDirectory;
					}
					catch (Exception e) when (e is IOException or UnauthorizedAccessException)
					{
						m_temporaryDirectory = SystemTemporaryDirectory;
					}
				}
				return m_temporaryDirectory!;
			}
		}
		set
		{
			lock (m_temporaryDirectoryLock)
			{
				if (!string.IsNullOrWhiteSpace(value))
				{
					m_temporaryDirectory = Path.GetFullPath(value);
				}
			}
		}
	}
}
