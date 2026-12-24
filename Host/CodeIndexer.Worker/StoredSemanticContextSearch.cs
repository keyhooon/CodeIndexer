using System.Text.Json;
using CodeGraph.Domain;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexing.Agent;
using CodeVectorize.Persistence.Abstractions;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Worker;

/// <summary>Provides the agent read-only search over a compatible prior graph and vector set.</summary>
public sealed class StoredSemanticContextSearch(IServiceProvider services) : ISemanticContextSearch
{
    /// <inheritdoc />
    public async Task<string> SearchAsync(CodeIndex syntaxIndex, string sourceContentFingerprint, string query, CancellationToken cancellationToken)
    {
        var store = services.GetService<ISemanticIndexStore>();
        if (store is null || services.GetService<ISemanticVectorSearch>() is null ||
            services.GetService<IGraphStore>() is null || services.GetService<SemanticGraphSearch>() is null)
            return "No stored semantic graph and vector search is available.";
        var indexId = CodeIndexKeys.ForIndex(syntaxIndex.Repository);
        var prior = await store.LoadAsync(indexId, cancellationToken).ConfigureAwait(false);
        if (prior is null || !CodeGraphProjector.MatchesSource(syntaxIndex, prior.Index, indexId) ||
            !string.Equals(prior.Index.SourceContentFingerprint, sourceContentFingerprint, StringComparison.Ordinal))
            return "No prior semantic index matches the current syntax snapshot.";
        var search = services.GetRequiredService<SemanticGraphSearch>();
        var matches = await search.SearchAsync(indexId, query, 3, 1, cancellationToken: cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Serialize(matches.Select(match => new
        {
            match.Node.Id, match.Node.Label, match.Node.Kind, match.Score,
            neighbors = match.Neighbors.Take(12).Select(node => new { node.Id, node.Label, node.Kind }),
            edges = match.Edges.Take(20).Select(edge => new { edge.SourceId, edge.Kind, edge.TargetId })
        }));
    }
}
