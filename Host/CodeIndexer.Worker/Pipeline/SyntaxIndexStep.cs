using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Pipeline;
using CodeIndexing.Abstractions;
using System.Diagnostics;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SyntaxIndexStep(ICodeIndexer indexer, IndexPipelineServices services) : IPipelineStep<IndexPipelineContext>
{
    public string Name => "syntax-index";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        await services.SaveRepositorySnapshotAsync(state.Location, cancellationToken).ConfigureAwait(false);
        state.Syntax = await indexer.IndexAsync(state.Location, cancellationToken).ConfigureAwait(false);
        state.IndexId = await services.SaveCodeIndexAsync(state.Syntax, cancellationToken).ConfigureAwait(false)
            ?? CodeIndexKeys.ForIndex(state.Syntax.Repository);
        Activity.Current?.SetTag("code.repository.name", state.Syntax.Repository.Name);
        Activity.Current?.SetTag("code.repository.provider", state.Syntax.Repository.Provider);
        services.Logger.LogInformation("Indexed repository {RepositoryName} using {Provider}: {FileCount} files, {EntityCount} entities and {RelationshipCount} relationships",
            state.Syntax.Repository.Name, state.Syntax.Repository.Provider, state.Syntax.Files.Count,
            state.Syntax.EnumerateEntities().Count(), state.Syntax.Relationships.Count);
        foreach (var diagnostic in state.Syntax.EnumerateDiagnostics())
            services.Logger.LogWarning("Syntax diagnostic {DiagnosticId} at {FilePath}:{Line}: {Message}",
                diagnostic.Id, diagnostic.FilePath, diagnostic.Line, diagnostic.Message);
        return state;
    }
}
