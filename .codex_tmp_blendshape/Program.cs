using System.Reflection;
using AssetRipper.SourceGenerated.Subclasses.BlendShapeVertex;
using AssetRipper.SourceGenerated.Subclasses.MeshBlendShapeVertex;
using AssetRipper.SourceGenerated.Classes.ClassID_137;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Scenes;
foreach(var t in new[]{typeof(PrimitiveBuilder<,,,>),typeof(IPrimitiveBuilder),typeof(BlendShapeVertex),typeof(MeshBlendShapeVertex),typeof(ISkinnedMeshRenderer),typeof(ContentTransformer),typeof(IPrimitiveMorphTargetReader),typeof(VertexBuilder<VertexGeometryDelta,VertexMaterialDelta,VertexEmpty>)}) { Console.WriteLine("TYPE "+t); foreach(var m in t.GetMembers(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static).Where(m => m is PropertyInfo || m is ConstructorInfo || m.Name.Contains("Vertex") || m.Name.Contains("Morph") || m.Name.Contains("Add") || m.Name.Contains("Weight"))) Console.WriteLine(m); }