using System.ComponentModel;
using System.Text.Json;
using CodeGraph.Domain;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;

namespace CodeIndexing.Agent;

internal sealed class SemanticAgentTools(CodeFile file, string source, CodeGraph.Domain.CodeGraph graph,
    CodeIndex index, string sourceContentFingerprint, IReadOnlyList<SemanticEntity> priorEntities,
    ISemanticContextSearch? contextSearch, int maxCalls, CancellationToken cancellationToken)
{
    private readonly string[] _lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
    private int _calls;
    internal bool SourceInspected { get; private set; }
    internal bool BudgetExceeded => Volatile.Read(ref _calls) > maxCalls;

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

    [Description("List up to 30 syntax entities in this file, beginning at zero-based offset.")]
    public string ListEntities(int offset)
    {
        CountCall();
        if (offset < 0)
            return "Invalid offset.";
        return JsonSerializer.Serialize(new { total = file.Entities.Count, entities = file.Entities.Skip(offset).Take(30)
            .Select(entity => new { entity.Id, entity.Kind, entity.Name, entity.Signature, entity.Span }) });
    }

    [Description("Inspect immediate syntax-graph relationships for an exact entity ID from the repository.")]
    public string GraphNeighbors(string entityId)
    {
        CountCall();
        if (string.IsNullOrWhiteSpace(entityId) || !graph.Nodes.Any(node => node.Id == entityId))
            return "Unknown syntax entity.";
        var edges = graph.Edges.Where(edge => edge.SourceId == entityId || edge.TargetId == entityId).Take(30).ToArray();
        return JsonSerializer.Serialize(new { edges, nodes = graph.Nodes.Where(node => edges.Any(edge => edge.SourceId == node.Id || edge.TargetId == node.Id)).Take(40) });
    }

    [Description("List up to 30 semantic entities inferred from earlier repository files, beginning at zero-based offset.")]
    public string ListPriorSemantics(int offset)
    {
        CountCall();
        if (offset < 0)
            return "Invalid offset.";
        return JsonSerializer.Serialize(new { total = priorEntities.Count, entities = priorEntities.Skip(offset).Take(30)
            .Select(entity => new { entity.Id, entity.Name, entity.SourceEntityId, entity.Properties }) });
    }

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
}
