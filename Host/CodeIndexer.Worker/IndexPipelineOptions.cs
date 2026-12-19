namespace CodeIndexer.Worker;

/// <summary>Controls the iterative indexing pipeline.</summary>
public sealed class IndexPipelineOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "IndexPipeline";
    /// <summary>Number of semantic refinement passes.</summary>
    public int RefinementIterations { get; set; } = 2;
    /// <summary>Minimum vector-search similarity for candidate neighbors.</summary>
    public float SimilarityThreshold { get; set; } = 0.75f;
    /// <summary>Maximum search results per entity, including the entity itself.</summary>
    public int NeighborsPerEntity { get; set; } = 5;
    /// <summary>Maximum candidate groups processed per pass.</summary>
    public int MaxGroupsPerIteration { get; set; } = 20;
}
