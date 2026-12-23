using AsmResolver.DotNet;
using AsmResolver.DotNet.Serialized;
using AssetRipper.Export.Scripts;
using AssetRipper.Import.Structure.Assembly.Managers;
using ICSharpCode.Decompiler.Metadata;

namespace AssetRipper.Tests;

internal sealed class AssemblyResolverPerformanceTests
{
	[Test]
	public async Task ResolverIndexesLoadedAssembliesOnceForMultipleReferences()
	{
		using CountingAssemblyManager manager = new();
		AssemblyDefinition[] assemblies =
		[
			ReadAssembly(typeof(ILSpyAssemblyResolver).Assembly.Location),
			ReadAssembly(typeof(BaseManager).Assembly.Location),
			ReadAssembly(typeof(AssemblyResolverPerformanceTests).Assembly.Location),
		];
		foreach (AssemblyDefinition assembly in assemblies)
		{
			manager.Add(assembly);
		}

		manager.ResetEnumerationCount();
		ILSpyAssemblyResolver resolver = new(manager);
		await Assert.That(manager.EnumerationCount).IsEqualTo(1);

		foreach (AssemblyDefinition assembly in assemblies)
		{
			await Assert.That(resolver.Resolve(assembly)).IsNotNull();
		}

		await Assert.That(manager.EnumerationCount).IsEqualTo(1);
	}

	[Test]
	public async Task ResolverCachesRepeatedModuleLookupsWithoutReenumeratingAssemblies()
	{
		using CountingAssemblyManager manager = new();
		AssemblyDefinition assembly = ReadAssembly(typeof(AssemblyResolverPerformanceTests).Assembly.Location);
		manager.Add(assembly);

		manager.ResetEnumerationCount();
		ILSpyAssemblyResolver resolver = new(manager);
		string moduleName = assembly.ManifestModule?.Name?.ToString()
			?? throw new InvalidOperationException("The test assembly has no manifest module name.");

		await Assert.That(resolver.ResolveModule(null!, moduleName)).IsNotNull();
		await Assert.That(resolver.ResolveModule(null!, moduleName)).IsNotNull();
		await Assert.That(resolver.ResolveModule(null!, moduleName.ToUpperInvariant())).IsNotNull();
		await Assert.That(manager.EnumerationCount).IsEqualTo(1);
	}

	[Test]
	public async Task ResolverCanResolveAssemblyPassedDirectlyWhenItWasNotIndexed()
	{
		using CountingAssemblyManager manager = new();
		AssemblyDefinition assembly = ReadAssembly(typeof(AssemblyResolverPerformanceTests).Assembly.Location);
		ILSpyAssemblyResolver resolver = new(manager);

		PEFile resolved = resolver.Resolve(assembly);

		await Assert.That(resolved).IsNotNull();
		await Assert.That(resolved.Name).IsEqualTo(assembly.Name?.ToString());
	}

	private static AssemblyDefinition ReadAssembly(string path) => AssemblyDefinition.FromFile(
		path,
		new ModuleReaderParameters(),
		createRuntimeContext: false);

	private sealed class CountingAssemblyManager : BaseManager
	{
		public CountingAssemblyManager() : base(_ => { })
		{
		}

		public int EnumerationCount { get; private set; }

		public void ResetEnumerationCount() => EnumerationCount = 0;

		public override IEnumerable<AssemblyDefinition> GetAssemblies()
		{
			EnumerationCount++;
			return base.GetAssemblies();
		}
	}
}
