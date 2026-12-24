// Shared entity selection used by every vectorization implementation.

using CodeIndexer.Syntax.Domain;

namespace CodeVectorize.Abstractions;

/// <summary>
/// Selects which entities a vectorizer should embed. Keeping the rule here means implementations only differ
/// in how they produce embeddings, not in which code ends up in the vector store.
/// </summary>
public static class CodeVectorSelection
{
    /// <summary>
    /// Selects entities from an index according to the supplied options.
    /// Namespaces are skipped unless requested, blank names are ignored and the result is ordered by entity id
    /// so repeated runs produce the same vector order.
    /// </summary>
    /// <param name="index">Index to select from.</param>
    /// <param name="options">Options controlling inclusion and the optional entity cap.</param>
    /// <returns>The entities to vectorize, in deterministic order.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="index"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    public static IReadOnlyList<CodeEntity> Select(CodeIndex index, CodeVectorizeOptions options)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(options);

        IEnumerable<CodeEntity> entities = index.EnumerateEntities()
            .Where(entity => options.IncludeNamespaces || entity.Kind != CodeEntityKind.Namespace)
            .Where(entity => !string.IsNullOrWhiteSpace(entity.Name))
            .OrderBy(entity => entity.Id, StringComparer.Ordinal);

        if (options.MaxEntities is int maxEntities && maxEntities > 0)
            entities = entities.Take(maxEntities);

        return entities.ToArray();
    }
}
