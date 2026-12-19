using CodeGraph.Domain;
using CodeIndexer.Pipeline;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SyntaxGraphStep(IndexPipelineServices services) : IPipelineStep<IndexPipelineContext>
{
    public string Name => "syntax-graph";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        await services.SaveGraphAsync(CodeGraphProjector.ToGraph(state.Syntax!), state.Syntax!, state.IndexId, cancellationToken)
            .ConfigureAwait(false);
        return state;
    }
}
