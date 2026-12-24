// Semantic Kernel implementation of the vectorization contract.
// Builds a deterministic text document per entity and sends it to the injected embedding service in batches.

using System.Text;
using CodeIndexer.Syntax.Domain;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Embeddings;

namespace CodeVectorize.Semantic;

/// <summary>
/// Vectorizes code entities with a Semantic Kernel <see cref="ITextEmbeddingGenerationService"/>.
/// Hosts provide the embedding service, so the model, credentials and endpoint stay outside the indexer.
/// </summary>
/// <param name="embeddingGeneration">Embedding service supplied by the host.</param>
/// <param name="options">Vectorization options controlling batching, truncation and selection.</param>
/// <param name="logger">Logger used for progress and dimension reporting.</param>
public sealed class SemanticCodeVectorizer(
    ITextEmbeddingGenerationService embeddingGeneration,
    IOptions<CodeVectorizeOptions> options,
    ILogger<SemanticCodeVectorizer> logger) : ICodeVectorizer
{
    /// <summary>
    /// Vectorizes the selected entities of <paramref name="index"/>.
    /// </summary>
    /// <param name="index">Index whose entities should be vectorized.</param>
    /// <param name="cancellationToken">Cancellation token checked before each batch.</param>
    /// <returns>The produced vectors together with the model identifier and dimensions.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="index"/> is <see langword="null"/>.</exception>
    public async Task<VectorizeResult> VectorizeAsync(CodeIndex index, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);

        var settings = options.Value;
        var entities = CodeVectorSelection.Select(index, settings);
        if (entities.Count == 0)
        {
            // An index without vectorizable entities is a valid outcome, not an error.
            logger.LogInformation("No entities to vectorize");
            return new VectorizeResult(index.Repository, settings.Model, [], index.CreatedAtUtc);
        }

        var batchSize = Math.Max(1, settings.BatchSize);
        var vectors = new List<CodeVector>(entities.Count);
        logger.LogInformation("Vectorizing {EntityCount} entities with model {Model} in batches of {BatchSize}",
            entities.Count, settings.Model, batchSize);

        foreach (var batch in entities.Chunk(batchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Documents are built per batch so memory stays proportional to BatchSize, not to the entity count.
            var documents = batch.Select(entity => BuildDocument(entity, settings)).ToList();
            var embeddings = await embeddingGeneration
                .GenerateEmbeddingsAsync(documents, null, cancellationToken).ConfigureAwait(false);

            // The provider returns embeddings in request order, so vectors are joined to entities by position.
            for (var position = 0; position < batch.Length; position++)
            {
                var entity = batch[position];
                vectors.Add(new CodeVector(entity.Id, entity.DisplayName, entity.FilePath,
                    embeddings[position].ToArray(), settings.Model));
            }
        }

        logger.LogInformation("Generated {VectorCount} vectors with {Dimensions} dimensions", vectors.Count,
            vectors.Count == 0 ? 0 : vectors[0].Dimensions);
        return new VectorizeResult(index.Repository, settings.Model, vectors, index.CreatedAtUtc);
    }

    private static string BuildDocument(CodeEntity entity, CodeVectorizeOptions settings)
    {
        // The document is a stable, self describing projection of the entity. Field order is fixed so that
        // the same code always produces the same text, which keeps embeddings comparable between runs.
        var builder = new StringBuilder();
        builder.Append("kind: ").Append(entity.Kind).Append('\n');
        builder.Append("name: ").Append(entity.DisplayName).Append('\n');
        builder.Append("file: ").Append(entity.FilePath).Append('\n');
        if (entity.Modifiers.Count > 0)
            builder.Append("modifiers: ").Append(string.Join(' ', entity.Modifiers)).Append('\n');
        builder.Append("signature: ").Append(entity.Signature).Append('\n');
        builder.Append("lines: ").Append(entity.Span.StartLine).Append('-').Append(entity.Span.EndLine);

        var document = builder.ToString();
        return document.Length <= settings.MaxInputCharacters
            ? document
            : document[..settings.MaxInputCharacters];
    }
}
