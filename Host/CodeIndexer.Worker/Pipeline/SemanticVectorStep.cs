using CodeIndexer.Pipeline;
using CodeIndexing.Abstractions;
using CodeVectorize.Abstractions;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SemanticVectorStep(IndexPipelineServices services, int iteration) : IPipelineStep<IndexPipelineContext>
{
    public string Name => $"semantic-vectors-{iteration}";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        if (state.Semantic is null || !services.VectorizeEnabled)
            return state;
        var vectorizer = services.Services.GetRequiredService<ISemanticVectorizer>();
        state.Vectors = await vectorizer.VectorizeAsync(state.Semantic, cancellationToken).ConfigureAwait(false);
        if (services.PipelineOptions.RefinementIterations > 0 && services.Services.GetService<ISemanticCodeIndexer>() is not null)
        {
            var expected = state.Semantic.EnumerateEntities().Select(entity => "semantic:" + entity.Id)
                .Concat((state.Semantic.Groups ?? []).Select(group => "semantic-group:" + group.Id)).ToHashSet(StringComparer.Ordinal);
            var actual = state.Vectors.Vectors.Select(vector => vector.EntityId).ToArray();
            if (actual.Length != expected.Count || !expected.SetEquals(actual))
                throw new InvalidOperationException("Semantic refinement requires embeddings for every entity and group.");
        }
        await services.SaveVectorsAsync(state.Vectors, state.Syntax!, state.IndexId, cancellationToken).ConfigureAwait(false);
        services.Logger.LogInformation("Iteration {Iteration} embedded {VectorCount} semantic documents", iteration, state.Vectors.Vectors.Count);
        return state;
    }
}
