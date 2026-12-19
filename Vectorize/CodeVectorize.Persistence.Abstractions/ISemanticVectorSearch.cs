namespace CodeVectorize.Persistence.Abstractions;

/// <summary>Searches the active vector set of a semantic index.</summary>
public interface ISemanticVectorSearch
{
    /// <summary>Returns the most similar graph node identifiers for an index and model.</summary>
    Task<IReadOnlyList<SemanticVectorMatch>> SearchAsync(string indexId, string model,
        IReadOnlyList<float> query, int limit, DateTimeOffset? expectedCreatedAtUtc = null,
        CancellationToken cancellationToken = default);
}

/// <summary>A graph node identifier and its similarity score.</summary>
public sealed record SemanticVectorMatch(string NodeId, string Name, float Score);
