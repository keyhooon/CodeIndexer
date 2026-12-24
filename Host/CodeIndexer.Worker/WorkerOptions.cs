namespace CodeIndexer.Worker;

/// <summary>Selects how the host composes the indexing work.</summary>
public sealed class WorkerOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Worker";

    /// <summary>Runs the existing pipeline composition.</summary>
    public const string PipelineMode = "pipeline";

    /// <summary>Runs the module block facades through a <c>BlockPipeline</c>.</summary>
    public const string BlocksMode = "blocks";

    /// <summary>Composition to run: <c>pipeline</c> (default) or <c>blocks</c>.</summary>
    public string Mode { get; set; } = PipelineMode;
}
