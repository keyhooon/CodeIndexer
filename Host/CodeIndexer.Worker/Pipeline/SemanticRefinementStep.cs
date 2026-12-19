using System.Text.Json;
using CodeIndexer.Pipeline;
using CodeIndexing.Agent;
using CodeVectorize.Persistence.Abstractions;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class SemanticRefinementStep(IndexPipelineServices services, int iteration) : IPipelineStep<IndexPipelineContext>
{
    public string Name => $"semantic-refinement-{iteration}";

    public async Task<IndexPipelineContext> ExecuteAsync(IndexPipelineContext state, CancellationToken cancellationToken)
    {
        if (state.Semantic is null || state.Vectors is null)
            return state;
        var search = services.Services.GetRequiredService<ISemanticVectorSearch>();
        var refiner = services.Services.GetRequiredService<ISemanticGroupRefiner>();
        var semanticIds = state.Semantic.EnumerateEntities().Select(entity => entity.Id).ToHashSet(StringComparer.Ordinal);
        var candidates = new List<string[]>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var vector in state.Vectors.Vectors.Where(vector => vector.EntityId.StartsWith("semantic:", StringComparison.Ordinal)))
        {
            var sourceId = vector.EntityId["semantic:".Length..];
            if (!semanticIds.Contains(sourceId))
                continue;
            var matches = await search.SearchAsync("semantic:" + state.IndexId, state.Vectors.Model, vector.Values,
                services.PipelineOptions.NeighborsPerEntity, state.Semantic.CreatedAtUtc, cancellationToken).ConfigureAwait(false);
            var ids = matches.Where(match => match.Score >= services.PipelineOptions.SimilarityThreshold &&
                    match.NodeId.StartsWith("semantic:", StringComparison.Ordinal))
                .Select(match => match.NodeId["semantic:".Length..]).Append(sourceId).Where(semanticIds.Contains)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if (ids.Length >= 2 && seen.Add(JsonSerializer.Serialize(ids)))
                candidates.Add(ids);
            if (candidates.Count >= services.PipelineOptions.MaxGroupsPerIteration)
                break;
        }
        foreach (var ids in candidates)
            state.Semantic = await refiner.RefineAsync(state.Semantic, ids, cancellationToken).ConfigureAwait(false);
        services.Logger.LogInformation("Semantic refinement iteration {Iteration} processed {CandidateCount} candidate groups",
            iteration, candidates.Count);
        return state;
    }
}
