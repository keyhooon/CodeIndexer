// Facade implementation over the vectorization module.

using CodeIndexer.Blocks.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CodeVectorize.Blocks;

/// <summary>
/// Facade over <see cref="ISemanticVectorizer"/>, the optional <see cref="ICodeVectorizer"/> and the optional vector
/// store. Vectors are persisted only when an <see cref="IVectorStore"/> is registered, under the
/// <c>semantic:</c> key derived from the index key.
/// </summary>
public sealed class VectorizeBlock(
    ISemanticVectorizer vectorizer,
    IServiceProvider services,
    ILogger<VectorizeBlock> logger) : IVectorizeBlock
{
    /// <inheritdoc />
    public string Name => "vectorize";

    /// <inheritdoc />
    public async Task<VectorizedSemantic> VectorizeAsync(SemanticIndex semantic, string indexId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(semantic);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        var result = await vectorizer.VectorizeAsync(semantic, cancellationToken).ConfigureAwait(false);
        var vectorSetId = await SaveAsync(indexId, result, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Embedded {VectorCount} semantic documents for index {IndexId}",
            result.Vectors.Count, indexId);
        return new VectorizedSemantic(result, vectorSetId);
    }

    /// <inheritdoc />
    public async Task<VectorizeResult> VectorizeCodeAsync(CodeIndex index,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        var codeVectorizer = services.GetRequiredService<ICodeVectorizer>();
        return await codeVectorizer.VectorizeAsync(index, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<string> SaveAsync(string indexId, VectorizeResult result,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        ArgumentNullException.ThrowIfNull(result);
        var vectorSetId = "semantic:" + indexId;
        var store = services.GetService<IVectorStore>();
        if (store is not null)
            await store.SaveVectorsAsync(vectorSetId, result, cancellationToken).ConfigureAwait(false);
        return vectorSetId;
    }

    /// <inheritdoc />
    public Task<VectorizedSemantic> ExecuteAsync(VectorizeRequest input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        return VectorizeAsync(input.Semantic, input.IndexId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<BlockContext> ExecuteAsync(BlockContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Semantic is null || context.IndexId is null)
            return context;
        var vectorized = await VectorizeAsync(context.Semantic, context.IndexId, cancellationToken)
            .ConfigureAwait(false);
        context.Vectors = vectorized.Result;
        return context;
    }
}
