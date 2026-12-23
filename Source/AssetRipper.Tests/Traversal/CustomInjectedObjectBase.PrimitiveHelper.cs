using AssetRipper.Assets.Traversal;
using AssetRipper.Primitives;
using System.Collections.Concurrent;
using System.Reflection;

namespace AssetRipper.Tests.Traversal;

partial class CustomInjectedObjectBase
{
	private static class PrimitiveHelper
	{
		private static readonly ConcurrentDictionary<Type, MethodInfo> walkCache = new();

		public static void VisitPrimitive(AssetWalker walker, Type type, object? value)
		{
			MethodInfo method = walkCache.GetOrAdd(type, static primitiveType =>
				typeof(AssetWalker).GetMethod(nameof(AssetWalker.VisitPrimitive), BindingFlags.Public | BindingFlags.Instance)!
					.MakeGenericMethod(primitiveType));
			method.Invoke(walker, [value]);
		}

		public static bool IsPrimitive(Type type) => type.IsPrimitive || type == typeof(string) || type == typeof(Utf8String);
	}
}
