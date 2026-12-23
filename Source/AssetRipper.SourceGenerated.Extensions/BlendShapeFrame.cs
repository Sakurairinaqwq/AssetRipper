using System.Numerics;

namespace AssetRipper.SourceGenerated.Extensions;

/// <summary>
/// A Unity blend-shape frame in a sparse, export-friendly representation.
/// </summary>
public readonly record struct BlendShapeFrame(string Name, float Weight, BlendShapeVertexDelta[] Vertices);

public readonly record struct BlendShapeVertexDelta(uint Index, Vector3 Vertex, Vector3 Normal, Vector3 Tangent);
