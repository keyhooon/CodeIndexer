using CodeGraph.Domain;
using CodeGraph.Persistence.Abstractions;
using CodeVectorize.Abstractions;
using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Options;

namespace CodeIndexer.Worker;

/// <summary>Finds semantic nodes by similarity and traverses their graph neighborhood.</summary>
public sealed class SemanticGraphSearch(ISemanticVectorizer vectorizer, ISemanticVectorSearch vectors,
    IGraphStore graphs, IOptions<CodeVectorizeOptions> options)
{
    /// <summary>Searches one index and follows resolved edges in either direction up to the requested depth.</summary>
    public async Task<IReadOnlyList<SemanticGraphMatch>> SearchAsync(string indexId, string query, int limit,
        int depth, IReadOnlyCollection<string>? relationshipKinds = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        ValidateDepth(depth);
        var graph = await graphs.LoadGraphAsync(indexId, cancellationToken).ConfigureAwait(false);
        if (graph is null)
            return [];
        return await SearchAsync(graph.Graph, indexId, query, limit, depth, relationshipKinds, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Searches a supplied combined graph and follows resolved edges in either direction up to the requested depth.
    /// Callers that hold a freshly projected graph, such as the semantic agent reading a prior semantic index, use
    /// this overload instead of loading the graph from the store.
    /// </summary>
    public async Task<IReadOnlyList<SemanticGraphMatch>> SearchAsync(CodeGraph.Domain.CodeGraph graph, string indexId,
        string query, int limit, int depth, IReadOnlyCollection<string>? relationshipKinds = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentException.ThrowIfNullOrWhiteSpace(indexId);
        ValidateDepth(depth);
        if (graph.SemanticCreatedAtUtc is null)
            return [];
        var embedding = await vectorizer.EmbedQueryAsync(query, cancellationToken).ConfigureAwait(false);
        var hits = await vectors.SearchAsync("semantic:" + indexId, options.Value.Model, embedding, limit,
            graph.SemanticCreatedAtUtc, cancellationToken).ConfigureAwait(false);
        var nodes = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var matches = new List<SemanticGraphMatch>();
        foreach (var hit in hits)
        {
            if (!nodes.TryGetValue(hit.NodeId, out var node))
                continue;
            var visited = new HashSet<string>(StringComparer.Ordinal) { node.Id };
            var frontier = new HashSet<string>(visited, StringComparer.Ordinal);
            var traversed = new List<CodeGraphEdge>();
            for (var level = 0; level < depth && frontier.Count > 0; level++)
            {
                var next = new HashSet<string>(StringComparer.Ordinal);
                foreach (var edge in graph.Edges.Where(edge => edge.IsResolved && edge.TargetId is not null &&
                    (relationshipKinds is null || relationshipKinds.Contains(edge.Kind)) &&
                    (frontier.Contains(edge.SourceId) || frontier.Contains(edge.TargetId))))
                {
                    traversed.Add(edge);
                    var other = frontier.Contains(edge.SourceId) ? edge.TargetId! : edge.SourceId;
                    if (nodes.ContainsKey(other) && visited.Add(other))
                        next.Add(other);
                }
                frontier = next;
            }
            matches.Add(new SemanticGraphMatch(node, hit.Score,
                visited.Where(id => id != node.Id).Select(id => nodes[id]).ToArray(), traversed.Distinct().ToArray()));
        }
        return matches;
    }

    private static void ValidateDepth(int depth)
    {
        if (depth is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(depth), "Depth must be between zero and three.");
    }
}

/// <summary>A similarity match and its resolved graph neighborhood.</summary>
public sealed record SemanticGraphMatch(CodeGraphNode Node, float Score, IReadOnlyList<CodeGraphNode> Neighbors,
    IReadOnlyList<CodeGraphEdge> Edges);
