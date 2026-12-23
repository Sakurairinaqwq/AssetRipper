using AssetRipper.Import.Structure.Assembly.TypeTrees;
using AssetRipper.IO.Files.SerializedFiles.Parser.TypeTrees;
using AssetRipper.Primitives;
using AssetRipper.SerializationLogic;
using AssetRipper.SourceGenerated;

namespace AssetRipper.Tests;

internal class TypeTreeNodeStructTests
{
	[Test]
	[Arguments("2018.2.0f1", "m_PrefabInternal", "m_PrefabInstance")]
	[Arguments("2018.3.0a0", "m_PrefabInstance", "m_PrefabInternal")]
	[Arguments("2018.3.0a1", "m_PrefabInstance", "m_PrefabInternal")]
	public async Task TpkLookupUsesGameObjectLayoutForRequestedVersion(string version, string expectedEditorField, string absentEditorField)
	{
		bool found = TypeTreeNodeStruct.TryMakeFromTpk(ClassIDType.GameObject, UnityVersion.Parse(version), out TypeTreeNodeStruct releaseTree, out TypeTreeNodeStruct editorTree);

		await Assert.That(found).IsTrue();
		await Assert.That(releaseTree.TypeName).IsEqualTo("GameObject");
		await Assert.That(editorTree.TypeName).IsEqualTo("GameObject");
		await Assert.That(editorTree.SubNodes.Any(node => node.Name == expectedEditorField)).IsTrue();
		await Assert.That(editorTree.SubNodes.Any(node => node.Name == absentEditorField)).IsFalse();
		await Assert.That(releaseTree.SubNodes.Any(node => node.Name == expectedEditorField)).IsFalse();
	}

	[Test]
	public async Task TpkLookupReturnsFalseForUnknownClassId()
	{
		bool found = TypeTreeNodeStruct.TryMakeFromTpk((ClassIDType)int.MinValue, UnityVersion.Parse("2018.3.0a0"), out _, out _);

		await Assert.That(found).IsFalse();
	}

	[Test]
	public async Task NamedVectorTest()
	{
		TypeTree tree = new();
		tree.Nodes.Add(new TypeTreeNode("MonoBehaviour", "Base", 0, true));
		tree.Nodes.Add(new TypeTreeNode("SerializableClass", "fieldName", 1, true));
		tree.Nodes.Add(new TypeTreeNode("Array", "Array", 2, false));
		tree.Nodes.Add(new TypeTreeNode("int", "size", 3, false));
		tree.Nodes.Add(new TypeTreeNode("SerializableClass", "data", 3, true));
		tree.Nodes.Add(new TypeTreeNode("float", "subFieldName1", 4, false));
		tree.Nodes.Add(new TypeTreeNode("bool", "subFieldName2", 4, true));

		await Assert.That(TypeTreeNodeStruct.TryMakeFromTypeTree(tree, out TypeTreeNodeStruct rootNode)).IsTrue();
		await Assert.That(rootNode.SubNodes).Count().IsEqualTo(1);
		TypeTreeNodeStruct mainNode = rootNode.SubNodes[0];
		await Assert.That(mainNode.IsNamedVector).IsTrue();
	}

	[Test]
	public async Task DeepTypeTreeBuildPreservesNestedShapeAndSiblingOrder()
	{
		TypeTree tree = new();
		tree.Nodes.Add(new TypeTreeNode("Root", "root", 0, false));
		for (int level = 1; level <= byte.MaxValue; level++)
		{
			tree.Nodes.Add(new TypeTreeNode("Node", $"deep_{level}", level, false));
		}
		for (int level = byte.MaxValue; level >= 1; level--)
		{
			tree.Nodes.Add(new TypeTreeNode("int", $"sibling_{level}", level, false));
		}

		bool success = TypeTreeNodeStruct.TryMakeFromTypeTree(tree, out TypeTreeNodeStruct rootNode);
		await Assert.That(success).IsTrue();

		List<string> actualShape = new();
		TypeTreeNodeStruct currentNode = rootNode;
		while (true)
		{
			actualShape.Add($"{currentNode.Name}:{string.Join(',', currentNode.SubNodes.Select(node => node.Name))}");
			if (currentNode.Count == 0)
			{
				break;
			}
			currentNode = currentNode[0];
		}

		List<string> expectedShape = ["root:deep_1,sibling_1"];
		for (int level = 1; level < byte.MaxValue; level++)
		{
			expectedShape.Add($"deep_{level}:deep_{level + 1},sibling_{level + 1}");
		}
		expectedShape.Add($"deep_{byte.MaxValue}:");

		await Assert.That(string.Join('|', actualShape)).IsEqualTo(string.Join('|', expectedShape));
	}

	[Test]
	public async Task TypeTreeBuildKeepsLegacyBehaviorForSkippedLevelsAndMultipleRoots()
	{
		TypeTree tree = new();
		tree.Nodes.Add(new TypeTreeNode("Root", "root", 0, false));
		tree.Nodes.Add(new TypeTreeNode("Node", "orphan", 2, false));
		tree.Nodes.Add(new TypeTreeNode("Node", "first", 1, false));
		tree.Nodes.Add(new TypeTreeNode("int", "firstLeaf", 2, false));
		tree.Nodes.Add(new TypeTreeNode("Node", "second", 1, false));
		tree.Nodes.Add(new TypeTreeNode("int", "secondLeaf", 2, false));
		tree.Nodes.Add(new TypeTreeNode("Root", "secondRoot", 0, false));
		tree.Nodes.Add(new TypeTreeNode("int", "afterSecondRoot", 1, false));

		bool success = TypeTreeNodeStruct.TryMakeFromTypeTree(tree, out TypeTreeNodeStruct rootNode);

		await Assert.That(success).IsTrue();
		await Assert.That(rootNode.Name).IsEqualTo("root");
		await Assert.That(rootNode.Count).IsEqualTo(2);
		await Assert.That(rootNode[0].Name).IsEqualTo("first");
		await Assert.That(rootNode[0].Count).IsEqualTo(1);
		await Assert.That(rootNode[0][0].Name).IsEqualTo("firstLeaf");
		await Assert.That(rootNode[1].Name).IsEqualTo("second");
		await Assert.That(rootNode[1].Count).IsEqualTo(1);
		await Assert.That(rootNode[1][0].Name).IsEqualTo("secondLeaf");
	}

	[Test]
	[Arguments(PrimitiveType.Bool)]
	[Arguments(PrimitiveType.Char)]
	[Arguments(PrimitiveType.SByte)]
	[Arguments(PrimitiveType.Byte)]
	[Arguments(PrimitiveType.Short)]
	[Arguments(PrimitiveType.UShort)]
	[Arguments(PrimitiveType.Int)]
	[Arguments(PrimitiveType.UInt)]
	[Arguments(PrimitiveType.Long)]
	[Arguments(PrimitiveType.ULong)]
	[Arguments(PrimitiveType.Single)]
	[Arguments(PrimitiveType.Double)]
	[Arguments(PrimitiveType.String)]
	public async Task PrimitiveTypeRoundTripIsTheSame(PrimitiveType primitiveType)
	{
		SerializablePrimitiveType serializableType = SerializablePrimitiveType.GetOrCreate(primitiveType);
		TypeTreeNodeStruct node = TypeTreeNodeStruct.FromSerializableType(serializableType);
		SerializableTreeType serializableTreeType = SerializableTreeType.FromRootNode(node);
		await Assert.That(serializableTreeType.Type).IsEqualTo(primitiveType);
	}
}
