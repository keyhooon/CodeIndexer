// Domain model for the embedding of a single code entity.

namespace CodeVectorize.Domain;

/// <summary>
/// Embedding of one code entity. The originating identity is carried next to the vector so consumers can join
/// embeddings back to the entities of a code index without keeping their own mapping.
/// </summary>
/// <param name="EntityId">Identity of the vectorized entity, matching the entity id in the core domain.</param>
/// <param name="EntityName">Display name of the entity at the time of vectorization, useful for debugging and reporting.</param>
/// <param name="FilePath">Repository relative path of the declaring file.</param>
/// <param name="Values">Embedding values returned by the provider.</param>
/// <param name="Model">Model identifier that produced the values.</param>
public sealed record CodeVector(
    string EntityId,
    string EntityName,
    string FilePath,
    IReadOnlyList<float> Values,
    string Model)
{
    /// <summary>
    /// Number of values in the vector.
    /// </summary>
    public int Dimensions => Values.Count;
}
