namespace AssetRipper.SerializationLogic;

public sealed class SerializablePointerType : SerializableType
{
	public static SerializablePointerType Shared { get; } = new();

	private SerializablePointerType(string? typeTreeTargetTypeName = null) : base("UnityEngine", PrimitiveType.Complex, "Object")
	{
		TypeTreeTargetTypeName = typeTreeTargetTypeName;
		MaxDepth = 0;
	}

	/// <summary>
	/// Gets the unqualified target type name from a serialized TypeTree PPtr, when one is available.
	/// A null value means the pointer target is unknown or was not present in a TypeTree.
	/// </summary>
	public string? TypeTreeTargetTypeName { get; }

	public static SerializablePointerType FromTypeTreeTarget(string? typeTreeTargetTypeName)
	{
		return string.IsNullOrWhiteSpace(typeTreeTargetTypeName) || typeTreeTargetTypeName.Contains('$')
			? Shared
			: new SerializablePointerType(typeTreeTargetTypeName);
	}
}
