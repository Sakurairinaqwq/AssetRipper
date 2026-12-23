using AssetRipper.Export.PrimaryContent.Scripts;
using AssetRipper.IO.Files;
using System.Xml;

namespace AssetRipper.Tests;

internal sealed class PrimaryScriptPathTests
{
	[Test]
	public async Task FailedDecompilationIsNotMarkedAsAnExportedProject()
	{
		IOException expectedException = new("Expected decompilation failure.");
		Exception? loggedException = null;

		bool result = ScriptExportCollection.TryDecompileProject(
			() => throw expectedException,
			() => false,
			exception => loggedException = exception);

		await Assert.That(result).IsFalse();
		await Assert.That(loggedException).IsSameReferenceAs(expectedException);
	}

	[Test]
	public async Task DecompilationWithoutProjectFileIsNotMarkedAsExported()
	{
		bool result = ScriptExportCollection.TryDecompileProject(() => { }, () => false, _ => { });

		await Assert.That(result).IsFalse();
	}

	[Test]
	public async Task SuccessfulDecompilationWithProjectFileIsMarkedAsExported()
	{
		bool result = ScriptExportCollection.TryDecompileProject(() => { }, () => true, _ => { });

		await Assert.That(result).IsTrue();
	}

	[Test]
	public async Task EmptyCurrentExportReplacesAStaleSolutionWithNoProjects()
	{
		VirtualFileSystem fileSystem = new();
		fileSystem.Directory.Create("/project/Scripts");
		const string solutionPath = "/project/Scripts/Scripts.slnx";
		fileSystem.File.WriteAllText(solutionPath, "<Solution><Project Path=\"Old/Old.csproj\" /></Solution>");

		ScriptExportCollection.WriteSolution("/project/Scripts", [], fileSystem);
		XmlDocument document = new();
		document.LoadXml(fileSystem.File.ReadAllText(solutionPath));

		await Assert.That(document.DocumentElement!.Name).IsEqualTo("Solution");
		await Assert.That(document.DocumentElement.ChildNodes.Count).IsEqualTo(0);
	}

	[Test]
	public async Task MaliciousAssemblyIdentityMapsToSafeUniqueSegment()
	{
		using (AssemblyPathMap.Configure(["Gameplay/../../Outside", "Gameplay\\..\\Outside", "Normal", "Trailing. "]))
		{
			string first = AssemblyPathMap.GetPathSegment("Gameplay/../../Outside");
			string second = AssemblyPathMap.GetPathSegment("Gameplay\\..\\Outside");
			string normal = AssemblyPathMap.GetPathSegment("Normal");

			await Assert.That(first).IsNotEqualTo("Gameplay/../../Outside");
			await Assert.That(second).IsNotEqualTo("Gameplay\\..\\Outside");
			await Assert.That(first).IsNotEqualTo(second);
			await Assert.That(first.Contains('/')).IsFalse();
			await Assert.That(first.Contains('\\')).IsFalse();
			await Assert.That(FileSystem.FixInvalidFileNameCharacters(first)).IsEqualTo(first);
			await Assert.That(normal).IsEqualTo("Normal");
			string trailing = AssemblyPathMap.GetPathSegment("Trailing. ");
			await Assert.That(trailing.EndsWith('.') || trailing.EndsWith(' ')).IsFalse();
		}
	}

	[Test]
	public async Task LongAssemblyIdentityIsUtf8BoundedAndStable()
	{
		string identity = new string('界', 200);
		string first;
		using (AssemblyPathMap.Configure([identity]))
		{
			first = AssemblyPathMap.GetPathSegment(identity);
		}
		string second;
		using (AssemblyPathMap.Configure([identity]))
		{
			second = AssemblyPathMap.GetPathSegment(identity);
		}

		await Assert.That(first).IsEqualTo(second);
		await Assert.That(System.Text.Encoding.UTF8.GetByteCount(first)).IsLessThanOrEqualTo(FileSystem.MaxFileNameLength);
	}
}
