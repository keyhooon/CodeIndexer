// Configuration contract for vectorization implementations.

namespace CodeVectorize.Abstractions;

/// <summary>
/// Options bound from the <c>CodeVectorize</c> configuration section. Implementations use them to decide
/// whether work is requested, how documents are shaped, how requests are batched and how many entities are vectorized.
/// </summary>
public sealed class CodeVectorizeOptions
{
    /// <summary>Configuration section name that binds this type.</summary>
    public const string SectionName = "CodeVectorize";

    /// <summary>
    /// Enables vectorization. Hosts use this to keep the indexing pipeline free of embedding dependencies when
    /// no provider credentials are configured.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Identifier reported on every produced vector, for example the embedding model name.
    /// </summary>
    public string Model { get; set; } = "text-embedding-3-small";

    /// <summary>Ollama HTTP endpoint used for semantic embeddings.</summary>
    public string OllamaEndpoint { get; set; } = "http://localhost:11434";

    /// <summary>Optional query executed after indexing.</summary>
    public string? SearchQuery { get; set; }

    /// <summary>
    /// Number of entities sent per embedding request. Lower values reduce peak request size and cost per call.
    /// </summary>
    public int BatchSize { get; set; } = 16;

    /// <summary>
    /// Maximum number of characters per document. Longer documents are truncated before being sent to the provider.
    /// </summary>
    public int MaxInputCharacters { get; set; } = 4000;

    /// <summary>
    /// Optional cap on the number of vectorized entities, applied after selection and ordering.
    /// </summary>
    public int? MaxEntities { get; set; }

    /// <summary>
    /// When enabled, namespaces are vectorized as well. They are excluded by default because they carry little
    /// semantic signal compared to the types and members they contain.
    /// </summary>
    public bool IncludeNamespaces { get; set; }
}
