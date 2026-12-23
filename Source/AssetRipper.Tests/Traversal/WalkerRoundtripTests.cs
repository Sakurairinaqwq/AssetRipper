using AssetRipper.Export.PrimaryContent;
using System.Text.Json.Nodes;
using System.Reflection;

namespace AssetRipper.Tests.Traversal;

internal sealed class WalkerRoundtripTests
{
	[Test]
	public async Task JsonWalkerWritesNullableNumbersAsNumbers()
	{
		using StringWriter writer = new();
		DefaultJsonWalker walker = new(writer);
		InvokeVisitPrimitive(walker, typeof(int?), 42);

		JsonNode? node = JsonNode.Parse(writer.ToString());
		await Assert.That(node?.GetValue<int>()).IsEqualTo(42);
	}

	[Test]
	public async Task JsonWalkerWritesNullReferencePrimitivesAsJsonNull()
	{
		using StringWriter writer = new();
		DefaultJsonWalker walker = new(writer);
		InvokeVisitPrimitive(walker, typeof(string), null);

		await Assert.That(writer.ToString()).IsEqualTo("null");
		await Assert.That(JsonNode.Parse(writer.ToString())).IsNull();
	}

	private static void InvokeVisitPrimitive(DefaultJsonWalker walker, Type valueType, object? value)
	{
		MethodInfo method = typeof(DefaultJsonWalker).GetMethod(nameof(DefaultJsonWalker.VisitPrimitive))!;
		method.MakeGenericMethod(valueType).Invoke(walker, [value]);
	}
}
