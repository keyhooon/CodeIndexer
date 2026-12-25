using System.Diagnostics;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>Activity source for semantic analysis and group refinement.</summary>
public static class SemanticAgentTelemetry
{
    /// <summary>Name used to subscribe to semantic agent activities.</summary>
    public const string SourceName = "CodeIndexer.SemanticAgent";
    /// <summary>Source used to create semantic agent spans.</summary>
    public static readonly ActivitySource Source = new(SourceName);
}
