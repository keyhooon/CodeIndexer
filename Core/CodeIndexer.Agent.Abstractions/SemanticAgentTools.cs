using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using CodeGraph.Domain;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>
/// Read-only tools shared by the agentic semantic blocks. The tools expose source, syntax entities, the combined
/// graph and prior semantic context so an agent can inspect the repository without any write access.
/// </summary>
public sealed class SemanticAgentTools(CodeFile file, string source, CodeGraph.Domain.CodeGraph graph,
    CodeIndex index, string sourceContentFingerprint, IReadOnlyList<SemanticEntity> priorEntities,
    ISemanticContextSearch? contextSearch, int maxCalls, CancellationToken cancellationToken)
{
    private readonly string[] _lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    private int _calls;

    /// <summary>Whether the agent has read at least one source line for the current file.</summary>
    public bool SourceInspected { get; private set; }

    /// <summary>Whether the agent exceeded the configured tool call budget.</summary>
    public bool BudgetExceeded => Volatile.Read(ref _calls) > maxCalls;

    /// <summary>Reads source lines from the current repository file.</summary>
    [Description("Read source lines from the current repository file. Lines are one-based; request at most 100 lines.")]
    public string ReadSource(int startLine, int lineCount)
    {
        CountCall();
        if (startLine < 1 || startLine > _lines.Length || lineCount is < 1 or > 100)
            return "Invalid line range.";
        SourceInspected = true;
        return JsonSerializer.Serialize(new
        {
            file = file.RelativePath, startLine, totalLines = _lines.Length,
            lines = _lines.Skip(startLine - 1).Take(lineCount).Select((line, offset) => new
            {
                line = startLine + offset,
                text = line.Length > 4000 ? line[..4000] : line,
                truncated = line.Length > 4000
            })
        });
    }

    /// <summary>Lists syntax entities of the current file.</summary>
    [Description("List up to 30 syntax entities in this file, beginning at zero-based offset.")]
    public string ListEntities(int offset)
    {
        CountCall();
        if (offset < 0)
            return "Invalid offset.";
        return JsonSerializer.Serialize(new { total = file.Entities.Count, entities = file.Entities.Skip(offset).Take(30)
            .Select(entity => new { entity.Id, entity.Kind, entity.Name, entity.Signature, entity.Span }) });
    }

    /// <summary>Inspects the combined graph around an entity identifier.</summary>
    [Description("Inspect graph relationships for an entity ID from the repository. Returns syntax and semantic neighbors together.")]
    public string GraphNeighbors(string entityId)
    {
        CountCall();
        if (string.IsNullOrWhiteSpace(entityId))
            return "Unknown entity.";
        var resolved = ResolveNodeId(entityId);
        if (resolved is null)
            return "Unknown entity.";
        var edges = NeighborhoodEdges(resolved);
        var nodeIds = edges.SelectMany(edge => new[] { edge.SourceId, edge.TargetId })
            .Where(id => id is not null).Select(id => id!).Append(resolved).ToHashSet(StringComparer.Ordinal);
        var nodes = graph.Nodes.Where(node => nodeIds.Contains(node.Id)).Take(40).Select(NodeView).ToArray();
        return JsonSerializer.Serialize(new
        {
            edges = edges.Select(edge => new { edge.SourceId, edge.Kind, edge.TargetId, edge.TargetName, edge.IsResolved }),
            nodes
        });
    }

    /// <summary>Lists semantic entities supplied to the agent as context.</summary>
    [Description("List up to 30 semantic entities available as context, beginning at zero-based offset.")]
    public string ListPriorSemantics(int offset)
    {
        CountCall();
        if (offset < 0)
            return "Invalid offset.";
        return JsonSerializer.Serialize(new { total = priorEntities.Count, entities = priorEntities.Skip(offset).Take(30)
            .Select(entity => new { entity.Id, entity.Name, entity.SourceEntityId, entity.Properties }) });
    }

    /// <summary>Searches a compatible prior semantic index and its graph.</summary>
    [Description("Search a compatible previously stored semantic index and its graph for a short concept query.")]
    public async Task<string> SearchSemanticsAsync(string query)
    {
        CountCall();
        if (contextSearch is null)
            return "No previous semantic search is available.";
        if (string.IsNullOrWhiteSpace(query) || query.Length > 500)
            return "Query must contain between 1 and 500 characters.";
        return await contextSearch.SearchAsync(index, sourceContentFingerprint, query, cancellationToken).ConfigureAwait(false);
    }

    private void CountCall()
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.Increment(ref _calls) > maxCalls)
            throw new InvalidOperationException("Semantic agent tool call limit exceeded for this file.");
    }

    // The combined graph prefixes syntax and semantic node identifiers, while the agent also receives raw identifiers
    // from list_entities and list_prior_semantics. Accept either form so one tool reads both domains.
    private string? ResolveNodeId(string nodeId)
    {
        foreach (var candidate in new[] { nodeId, "syntax:" + nodeId, "semantic:" + nodeId, "semantic-group:" + nodeId })
            if (graph.Nodes.Any(node => node.Id == candidate))
                return candidate;
        return null;
    }

    // First hop returns every incident edge (syntax and semantic). Later hops follow only semantic and link edges so
    // the response stays small and does not pull in the whole syntax neighborhood.
    private IReadOnlyList<CodeGraphEdge> NeighborhoodEdges(string nodeId)
    {
        var result = new List<CodeGraphEdge>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { nodeId };
        var frontier = new HashSet<string>(StringComparer.Ordinal) { nodeId };
        for (var level = 0; level < 2 && frontier.Count > 0; level++)
        {
            var next = new HashSet<string>(StringComparer.Ordinal);
            foreach (var edge in graph.Edges.Where(edge =>
                (level == 0 || edge.Domain is "semantic" or "link") &&
                (frontier.Contains(edge.SourceId) || (edge.TargetId is not null && frontier.Contains(edge.TargetId)))))
            {
                result.Add(edge);
                if (!edge.IsResolved || edge.TargetId is null)
                    continue;
                var other = frontier.Contains(edge.SourceId) ? edge.TargetId : edge.SourceId;
                if (visited.Add(other))
                    next.Add(other);
            }
            frontier = next;
        }
        return result.Distinct().Take(60).ToArray();
    }

    private static object NodeView(CodeGraphNode node) => new
    {
        node.Id, node.Label, node.Kind, node.FilePath, node.Line,
        metadata = node.MetadataJson is null ? null : JsonNode.Parse(node.MetadataJson)
    };
}
