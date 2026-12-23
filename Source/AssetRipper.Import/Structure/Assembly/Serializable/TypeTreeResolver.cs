using System.Runtime.CompilerServices;
using AssetRipper.Import.Structure.Assembly.TypeTrees;
using AssetRipper.IO.Files;
using AssetRipper.IO.Files.SerializedFiles.Parser;
using AssetRipper.SerializationLogic;

namespace AssetRipper.Import.Structure.Assembly.Serializable;

/// <summary>
/// An <see cref="ITypeResolver"/> backed by the reference type trees of a <see cref="IO.Files.SerializedFiles.SerializedFile"/>.
/// </summary>
internal sealed class TypeTreeResolver : ITypeResolver
{
	private static readonly TypeTreeResolver empty = new([]);
	private static readonly ConditionalWeakTable<IReadOnlyList<SerializedTypeReference>, TypeTreeResolver> resolverCache = new();
	private readonly Lazy<Dictionary<(string Name, string Namespace, string Assembly), SerializedTypeReference>> referenceTypesByScriptId;

	private TypeTreeResolver(IReadOnlyList<SerializedTypeReference> referenceTypes)
	{
		referenceTypesByScriptId = new Lazy<Dictionary<(string, string, string), SerializedTypeReference>>(() =>
		{
			Dictionary<(string, string, string), SerializedTypeReference> result = new(referenceTypes.Count);
			foreach (SerializedTypeReference referenceType in referenceTypes)
			{
				(string, string, string) key = (
					referenceType.ClassName.String,
					referenceType.Namespace.String,
					NormalizeAssemblyName(referenceType.AsmName.String));
				// Keep the first matching reference, matching the previous linear lookup behavior.
				result.TryAdd(key, referenceType);
			}
			return result;
		});
	}

	public static TypeTreeResolver Create(IReadOnlyList<SerializedTypeReference> referenceTypes)
	{
		if (referenceTypes.Count == 0)
		{
			return empty;
		}

		// GameAssetFactory requests a resolver for each MonoBehaviour. Cache by list identity so each
		// serialized file shares one index, and defer building that index until a managed reference lookup.
		return resolverCache.GetValue(
			referenceTypes,
			static references => new TypeTreeResolver(references));
	}

	public bool TryGetSerializableType(
		ScriptIdentifier scriptID,
		UnityVersion version,
		[NotNullWhen(true)] out SerializableType? scriptType,
		[NotNullWhen(false)] out string? failureReason)
	{
		if (referenceTypesByScriptId.Value.TryGetValue((scriptID.Name, scriptID.Namespace, NormalizeAssemblyName(scriptID.Assembly)), out SerializedTypeReference? referenceType))
		{
			if (TypeTreeNodeStruct.TryMakeFromTypeTree(referenceType.OldType, out TypeTreeNodeStruct rootNode))
			{
				scriptType = SerializableTreeType.FromReferencedObjectNode(rootNode);
				failureReason = null;
				return true;
			}
			else
			{
				scriptType = null;
				failureReason = "Failed to create nodes from the type tree.";
				return false;
			}
		}

		scriptType = null;
		failureReason = "The type reference was not found in the set of available type trees.";
		return false;
	}

	private static string NormalizeAssemblyName(string assemblyName)
	{
		return assemblyName.EndsWith(SpecialFileNames.AssemblyExtension, StringComparison.OrdinalIgnoreCase)
			? assemblyName[..^SpecialFileNames.AssemblyExtension.Length]
			: assemblyName;
	}
}
