using System.Text.Json.Nodes;

namespace CodeIndexer.Semantic.Domain;

/// <summary>A semantic property asserted about an entity.</summary>
/// <param name="Name">Producer-defined property name, such as responsibility or usage.</param>
/// <param name="Value">Structured JSON value; null is a reported null value, not an absent property.</param>
/// <param name="Context">Origin, evidence and optional confidence of this assertion.</param>
/// <remarks>Values must not be mutated after being added to an index.</remarks>
public sealed record SemanticProperty(string Name, JsonNode? Value, SemanticAssertionContext Context);
