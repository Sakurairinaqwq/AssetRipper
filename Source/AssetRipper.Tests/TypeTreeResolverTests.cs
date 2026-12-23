using System.Reflection;
using AssetRipper.Import.Structure.Assembly;
using AssetRipper.Import.Structure.Assembly.Serializable;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;
using AssetRipper.Primitives;

namespace AssetRipper.Tests;

public class TypeTreeResolverTests
{
	private const string ResolverTypeName = "AssetRipper.Import.Structure.Assembly.Serializable.TypeTreeResolver";

	[Test]
	public async Task ResolverIsReusedAndIndexIsBuiltOnlyWhenLookedUp()
	{
		List<SerializedTypeReference> references = [CreateReference()];
		ITypeResolver resolver = CreateResolver(references);
		ITypeResolver secondResolver = CreateResolver(references);

		await Assert.That(ReferenceEquals(resolver, secondResolver)).IsTrue();

		FieldInfo indexField = GetResolverType().GetField("referenceTypesByScriptId", BindingFlags.Instance | BindingFlags.NonPublic)!;
		object lazyIndex = indexField.GetValue(resolver)!;
		PropertyInfo isValueCreatedProperty = lazyIndex.GetType().GetProperty("IsValueCreated")!;
		await Assert.That((bool)isValueCreatedProperty.GetValue(lazyIndex)!).IsFalse();

		resolver.TryGetSerializableType(new ScriptIdentifier("OtherAssembly", "", "MissingType"), new UnityVersion(6000), out _, out _);

		await Assert.That((bool)isValueCreatedProperty.GetValue(lazyIndex)!).IsTrue();
	}

	[Test]
	public async Task FirstMatchingReferenceIsKept()
	{
		SerializedTypeReference first = CreateReference();
		SerializedTypeReference second = CreateReference();
		second.OldType.Nodes.Add(new TypeTreeNode("Example", "Base", 0, false));
		ITypeResolver resolver = CreateResolver([first, second]);

		bool success = resolver.TryGetSerializableType(new ScriptIdentifier("Example", "ExampleNamespace", "ExampleType"), new UnityVersion(6000), out _, out string? failureReason);

		await Assert.That(success).IsFalse();
		await Assert.That(failureReason).IsEqualTo("Failed to create nodes from the type tree.");
	}

	[Test]
	public async Task AssemblyExtensionMatchingIgnoresExtensionCase()
	{
		SerializedTypeReference reference = CreateReference();
		reference.AsmName = "Example.DLL";
		reference.OldType.Nodes.Add(new TypeTreeNode("ExampleType", "Base", 0, false));
		ITypeResolver resolver = CreateResolver([reference]);

		bool success = resolver.TryGetSerializableType(new ScriptIdentifier("Example", "ExampleNamespace", "ExampleType"), new UnityVersion(6000), out _, out string? failureReason);

		await Assert.That(success).IsTrue();
		await Assert.That(failureReason).IsNull();
	}

	private static SerializedTypeReference CreateReference()
	{
		return new SerializedTypeReference
		{
			ClassName = "ExampleType",
			Namespace = "ExampleNamespace",
			AsmName = "Example.dll",
		};
	}

	private static ITypeResolver CreateResolver(IReadOnlyList<SerializedTypeReference> references)
	{
		MethodInfo createMethod = GetResolverType().GetMethod("Create", BindingFlags.Public | BindingFlags.Static)!;
		return (ITypeResolver)createMethod.Invoke(null, [references])!;
	}

	private static Type GetResolverType()
	{
		return typeof(ITypeResolver).Assembly.GetType(ResolverTypeName, throwOnError: true)!;
	}
}
