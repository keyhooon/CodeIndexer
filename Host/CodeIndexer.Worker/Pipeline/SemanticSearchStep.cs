using CodeIndexer.Pipeline;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SemanticSearchStep(IndexPipelineServices services, string query) : IPipelineStep<IndexPipelineContext>
{
    public string Name => "semantic-search";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        var search = services.Services.GetRequiredService<SemanticGraphSearch>();
        var matches = await search.SearchAsync(state.IndexId!, query, 5, 1, cancellationToken: cancellationToken).ConfigureAwait(false);
        foreach (var match in matches)
            services.Logger.LogInformation("Semantic match {NodeId} ({Label}), score {Score}, {NeighborCount} neighboring nodes",
                match.Node.Id, match.Node.Label, match.Score, match.Neighbors.Count);
        return state;
    }
}
