using CodeIndexer.Semantic.Domain;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>A saved semantic index and the time it was stored.</summary>
/// <param name="Id">The store's key for this semantic index.</param>
/// <param name="Index">The restored semantic model.</param>
/// <param name="StoredAtUtc">The most recent storage time.</param>
public sealed record StoredSemanticIndex(string Id, SemanticIndex Index, DateTimeOffset StoredAtUtc);
