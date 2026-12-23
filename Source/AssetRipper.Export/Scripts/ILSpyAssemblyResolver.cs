using AsmResolver.DotNet;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Processing.Assemblies;
using ICSharpCode.Decompiler.Metadata;
using System.Collections.Concurrent;
using IAssemblyResolver = ICSharpCode.Decompiler.Metadata.IAssemblyResolver;

namespace AssetRipper.Export.Scripts;

public sealed class ILSpyAssemblyResolver : IAssemblyResolver
{
	private readonly IAssemblyManager manager;
	private readonly Dictionary<string, AssemblyDefinition> assembliesByName;
	private readonly Dictionary<string, AssemblyDefinition> assembliesByModuleName;

	public ILSpyAssemblyResolver(IAssemblyManager manager)
	{
		this.manager = manager ?? throw new ArgumentNullException(nameof(manager));
		// Assembly and module identities are case-insensitive on the platforms Unity
		// targets.  Keeping the indexes case-insensitive also matches the resolver
		// behavior used by ILSpy and Windows file systems.
		assembliesByName = new Dictionary<string, AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);
		assembliesByModuleName = new Dictionary<string, AssemblyDefinition>(StringComparer.OrdinalIgnoreCase);
		foreach (AssemblyDefinition assembly in manager.GetAssemblies())
		{
			string? assemblyName = assembly.Name?.ToString();
			if (assemblyName is null)
			{
				continue;
			}
			// Match the previous linear search, which selected the first assembly
			// when a manager returned duplicate simple names.
			assembliesByName.TryAdd(assemblyName, assembly);
			foreach (ModuleDefinition module in assembly.Modules)
			{
				if (module.Name is { } moduleName)
				{
					// Preserve the previous first matching assembly for module names.
					assembliesByModuleName.TryAdd(moduleName, assembly);
				}
			}
		}
	}

	/// <remarks>
	/// In <see cref="ICSharpCode.Decompiler.TypeSystem.DecompilerTypeSystem"/>, it states:<br /><br />
	///   For .NET Core and .NET 5 and newer, we need to pull in implicit references which are not included in the metadata,<br />
	///   as they contain compile-time-only types, such as System.Runtime.InteropServices.dll (for DllImport, MarshalAs, etc.)<br /><br />
	/// As a result, it tries to load these assemblies:<br />
	///  * System.Runtime.InteropServices<br />
	///  * System.Runtime.CompilerServices.Unsafe<br /><br />
	/// Current solution:<br />
	///  * The types from these assemblies always seem to be included in mscorlib, we currently use a <see cref="ForwardingAssemblyGenerator"/>
	///    to enable these types to be resolved.
	/// </remarks>
	private readonly ConcurrentDictionary<string, PEFile> peAssemblies = new(StringComparer.OrdinalIgnoreCase);

	public MetadataFile? Resolve(IAssemblyReference reference)
	{
		return ResolveAssembly(reference.Name);
	}

	public PEFile Resolve(AssemblyDefinition assembly)
	{
		ArgumentNullException.ThrowIfNull(assembly);
		string assemblyName = assembly.Name?.ToString()
			?? throw new ArgumentException("The assembly must have a name.", nameof(assembly));
		lock (peAssemblies)
		{
			// Decompiler callers can pass a synthetic or newly loaded assembly that
			// was not present when the manager index was built.  Serialize that
			// assembly directly instead of returning null through the interface's
			// non-null Resolve overload.
			return peAssemblies.TryGetValue(assemblyName, out PEFile? existing)
				? existing
				: GetOrCreatePEFile(assembly);
		}
	}

	public Task<MetadataFile?> ResolveAsync(IAssemblyReference reference)
	{
		return Task.Run(() => Resolve(reference));
	}

	/// <summary>
	/// Finds a module in the same directory as another
	/// </summary>
	/// <param name="mainModule"></param>
	/// <param name="moduleName"></param>
	/// <returns></returns>
	public MetadataFile? ResolveModule(MetadataFile mainModule, string moduleName)
	{
		return ResolveModule(moduleName);
	}

	public Task<MetadataFile?> ResolveModuleAsync(MetadataFile mainModule, string moduleName)
	{
		return Task.Run(() => ResolveModule(mainModule, moduleName));
	}

	private PEFile? ResolveAssembly(string referenceName)
	{
		if (peAssemblies.TryGetValue(referenceName, out PEFile? peResult))
		{
			return peResult;
		}
		else
		{
			lock (peAssemblies)
			{
				if (peAssemblies.TryGetValue(referenceName, out peResult))
				{
					return peResult;
				}

				if (assembliesByName.TryGetValue(referenceName, out AssemblyDefinition? assembly))
				{
					return GetOrCreatePEFile(assembly);
				}
			}

			Logger.Warning(LogCategory.Export, $"Could not resolve assembly: {referenceName}");
			return null;
		}
	}

	private PEFile? ResolveModule(string moduleName)
	{
		lock (peAssemblies)
		{
			if (peAssemblies.TryGetValue(moduleName, out PEFile? result))
			{
				return result;
			}

			if (assembliesByModuleName.TryGetValue(moduleName, out AssemblyDefinition? assembly))
			{
				result = GetOrCreatePEFile(assembly);
				// PEFile is keyed by assembly name for assembly resolution. Alias the
				// module name to the same instance so repeated module lookups are cheap
				// and do not attempt to add the same PEFile twice.
				peAssemblies.TryAdd(moduleName, result);
				return result;
			}

			Logger.Warning(LogCategory.Export, $"Could not resolve module: {moduleName}");
			return result;
		}
	}

	private PEFile GetOrCreatePEFile(AssemblyDefinition assembly)
	{
		string assemblyName = assembly.Name!;
		if (peAssemblies.TryGetValue(assemblyName, out PEFile? existing))
		{
			return existing;
		}

		Stream stream = manager.GetStreamForAssembly(assembly);
		stream.Position = 0;
		PEFile result = new(assemblyName, stream);
		if (peAssemblies.TryAdd(assemblyName, result))
		{
			return result;
		}

		return peAssemblies[assemblyName];
	}

	IDisposable? IAssemblyResolver.BeginSnapshot() => null;
}
