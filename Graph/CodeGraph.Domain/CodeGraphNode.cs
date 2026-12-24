// Graph domain model for a node of the projected code graph.

using CodeIndexer.Syntax.Domain;

namespace CodeGraph.Domain;

/// <summary>
/// Node of the projected graph, one per <see cref="CodeEntity"/> of an index.
/// </summary>
/// <param name="Id">Identity of the originating entity.</param>
/// <param name="Kind">Entity kind, serialized as text so the graph stays provider independent.</param>
/// <param name="Label">Human readable label, taken from the display name of the entity.</param>
/// <param name="FilePath">Repository relative path of the declaring file, when known.</param>
/// <param name="Line">One based line of the declaration, when known.</param>
/// <param name="Domain">The source domain, if identified.</param>
/// <param name="MetadataJson">Serialized semantic assertion data, if available.</param>
public sealed record CodeGraphNode(string Id, string Kind, string Label, string? FilePath, int? Line,
    string? Domain = null, string? MetadataJson = null);
