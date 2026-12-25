using System.Text.Json;
using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeIndexer.Agent.Abstractions;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeVectorize.Persistence.Abstractions;
using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Worker;

/// <summary>Provides the agent read-only search and prior semantic graph over a compatible stored semantic index.</summary>
public sealed class StoredSemanticContextSearch(IServiceProvider services) : ISemanticContextSearch
{
    /// <inheritdoc />
    public async Task<string> SearchAsync(CodeIndex syntaxIndex, string sourceContentFingerprint, string query, CancellationToken cancellationToken)
    {
        var store = services.GetService<ISemanticIndexStore>();
        if (store is null || services.GetService<ISemanticVectorSearch>() is null ||
            services.GetService<IGraphStore>() is null || services.GetService<SemanticGraphSearch>() is null)
            return "No stored semantic graph and vector search is available.";
        var prior = await LoadCompatibleAsync(syntaxIndex, sourceContentFingerprint, cancellationToken)
            .ConfigureAwait(false);
        if (prior is null)
            return "No prior semantic index matches the current syntax snapshot.";
        // Rebuild the combined graph from the prior semantic index instead of reading the graph store, because the
        // current run overwrites the stored graph with the syntax-only projection before semantic indexing starts.
        var indexId = CodeIndexKeys.ForIndex(syntaxIndex.Repository);
        var graph = CodeGraphProjector.ToGraph(syntaxIndex, prior, indexId);
        var search = services.GetRequiredService<SemanticGraphSearch>();
        var matches = await search.SearchAsync(graph, indexId, query, 3, 1, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        return JsonSerializer.Serialize(matches.Select(match => new
        {
            match.Node.Id, match.Node.Label, match.Node.Kind, match.Score,
            neighbors = match.Neighbors.Take(12).Select(node => new { node.Id, node.Label, node.Kind }),
            edges = match.Edges.Take(20).Select(edge => new { edge.SourceId, edge.Kind, edge.TargetId })
        }));
    }

    /// <inheritdoc />
    public async Task<SemanticIndex?> LoadCompatibleAsync(CodeIndex syntaxIndex, string sourceContentFingerprint,
        CancellationToken cancellationToken)
    {
        var store = services.GetService<ISemanticIndexStore>();
        if (store is null)
            return null;
        var indexId = CodeIndexKeys.ForIndex(syntaxIndex.Repository);
        var prior = await store.LoadAsync(indexId, cancellationToken).ConfigureAwait(false);
        if (prior is null || !CodeGraphProjector.MatchesSource(syntaxIndex, prior.Index, indexId) ||
            !string.Equals(prior.Index.SourceContentFingerprint, sourceContentFingerprint, StringComparison.Ordinal))
            return null;
        return prior.Index;
    }
}
