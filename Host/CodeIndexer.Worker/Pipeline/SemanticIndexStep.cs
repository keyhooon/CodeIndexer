using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Pipeline;
using CodeIndexing.Abstractions;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SemanticIndexStep(IndexPipelineServices services, ISemanticCodeIndexer? indexer)
    : IPipelineStep<IndexPipelineContext>
{
    public string Name => "semantic-index";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        var store = services.CodeIndexStoreEnabled ? services.Services.GetService<ISemanticIndexStore>() : null;
        state.Semantic = indexer is null
            ? (store is null ? null : (await store.LoadAsync(state.IndexId!, cancellationToken).ConfigureAwait(false))?.Index)
            : await indexer.IndexAsync(state.Location, state.Syntax!, cancellationToken).ConfigureAwait(false);
        if (state.Semantic is not null)
            services.Logger.LogInformation("Semantic index contains {EntityCount} entities and {GroupCount} groups",
                state.Semantic.EnumerateEntities().Count(), state.Semantic.Groups?.Count ?? 0);
        return state;
    }
}
