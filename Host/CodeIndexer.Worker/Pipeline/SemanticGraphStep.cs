using CodeGraph.Domain;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Pipeline;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SemanticGraphStep(IndexPipelineServices services, int iteration) : IPipelineStep<IndexPipelineContext>
{
    public string Name => $"semantic-graph-{iteration}";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        if (state.Semantic is null)
            return state;
        if (!CodeGraphProjector.MatchesSource(state.Syntax!, state.Semantic, state.IndexId!))
            throw new InvalidOperationException("Semantic index does not match the syntax index.");
        if (services.CodeIndexStoreEnabled)
            await services.Services.GetRequiredService<ISemanticIndexStore>().SaveIndexAsync(state.Semantic, cancellationToken).ConfigureAwait(false);
        var graph = CodeGraphProjector.ToGraph(state.Syntax!, state.Semantic, state.IndexId!);
        await services.SaveGraphAsync(graph, state.Syntax!, state.IndexId, cancellationToken).ConfigureAwait(false);
        services.Logger.LogInformation("Iteration {Iteration} projected {NodeCount} nodes and {EdgeCount} edges",
            iteration, graph.Nodes.Count, graph.Edges.Count);
        return state;
    }
}
