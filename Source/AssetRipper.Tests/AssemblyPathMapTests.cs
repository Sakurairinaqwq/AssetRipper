using AssetRipper.Export.PrimaryContent.Scripts;
using System.Xml;

namespace AssetRipper.Tests;

internal sealed class AssemblyPathMapTests
{
	[Test]
	public async Task NestedMappingsRestoreTheirParentScope()
	{
		using (AssemblyPathMap.Configure(["Game", "game"]))
		{
			string outer = AssemblyPathMap.GetPathSegment("game");
			using (AssemblyPathMap.Configure(["game"]))
			{
				await Assert.That(AssemblyPathMap.GetPathSegment("game")).IsNotEqualTo(outer);
			}
			await Assert.That(AssemblyPathMap.GetPathSegment("game")).IsEqualTo(outer);
		}
	}

	[Test]
	public async Task ParallelMappingsRemainIsolated()
	{
		TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int remaining = 2;
		Task<string> first = Task.Run(() => ReadAfterBothScopesAreConfigured(["Game", "game"]));
		Task<string> second = Task.Run(() => ReadAfterBothScopesAreConfigured(["game"]));
		string[] segments = await Task.WhenAll(first, second);

		await Assert.That(segments[0]).IsNotEqualTo(segments[1]);
		await Assert.That(segments[1]).IsEqualTo("game");

		async Task<string> ReadAfterBothScopesAreConfigured(string[] names)
		{
			using (AssemblyPathMap.Configure(names))
			{
				if (Interlocked.Decrement(ref remaining) == 0)
				{
					ready.SetResult();
				}
				await ready.Task;
				return AssemblyPathMap.GetPathSegment("game");
			}
		}
	}

	[Test]
	public async Task GeneratedAssemblyReferenceUsesTheExportedAssemblyDll()
	{
		using IDisposable scope = AssemblyPathMap.Configure(["Game"]);
		string segment = AssemblyPathMap.GetPathSegment("Game");
		StringWriter text = new();
		using (XmlTextWriter writer = new(text))
		{
			ProjectFileWriter.WriteReferenceForAssembly(writer, "Game");
		}
		XmlDocument document = new();
		document.LoadXml(text.ToString());

		await Assert.That(document.DocumentElement!.Name).IsEqualTo("Reference");
		await Assert.That(document.DocumentElement.GetAttribute("Include")).IsEqualTo("Game");
		await Assert.That(document.DocumentElement.SelectSingleNode("HintPath")!.InnerText).IsEqualTo($"../../Assemblies/{segment}.dll");
	}

	[Test]
	public async Task GeneratedAssemblyReferenceResolvesCaseInsensitiveIdentity()
	{
		using IDisposable scope = AssemblyPathMap.Configure(["Gameplay"]);
		string segment = AssemblyPathMap.GetPathSegment("Gameplay");
		StringWriter text = new();
		using (XmlTextWriter writer = new(text))
		{
			ProjectFileWriter.WriteReferenceForAssembly(writer, "gameplay");
		}
		XmlDocument document = new();
		document.LoadXml(text.ToString());

		await Assert.That(document.DocumentElement!.GetAttribute("Include")).IsEqualTo("gameplay");
		await Assert.That(document.DocumentElement.SelectSingleNode("HintPath")!.InnerText).IsEqualTo($"../../Assemblies/{segment}.dll");
	}

	[Test]
	public async Task AmbiguousCaseInsensitiveAssemblyIdentityDoesNotChooseTheWrongDll()
	{
		using IDisposable scope = AssemblyPathMap.Configure(["Gameplay", "gameplay"]);
		StringWriter text = new();
		using (XmlTextWriter writer = new(text))
		{
			ProjectFileWriter.WriteReferenceForAssembly(writer, "GAMEPLAY");
		}
		XmlDocument document = new();
		document.LoadXml(text.ToString());

		await Assert.That(document.DocumentElement!.SelectSingleNode("HintPath")).IsNull();
	}

	[Test]
	public async Task UnknownAssemblyReferenceDoesNotInventAMissingProjectPath()
	{
		using IDisposable scope = AssemblyPathMap.Configure(["Game"]);
		StringWriter text = new();
		using (XmlTextWriter writer = new(text))
		{
			ProjectFileWriter.WriteReferenceForAssembly(writer, "External.Dependency");
		}
		XmlDocument document = new();
		document.LoadXml(text.ToString());

		await Assert.That(document.DocumentElement!.Name).IsEqualTo("Reference");
		await Assert.That(document.DocumentElement.SelectSingleNode("ProjectReference")).IsNull();
		await Assert.That(document.DocumentElement.SelectSingleNode("HintPath")).IsNull();
	}
}
