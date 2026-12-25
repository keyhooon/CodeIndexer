namespace CodeIndexer.Agent.Abstractions;

/// <summary>Configuration for agent-driven semantic indexing.</summary>
public sealed class SemanticAgentOptions
{
    /// <summary>Configuration section.</summary>
    public const string SectionName = "SemanticIndexing";
    /// <summary>Whether the worker runs the semantic agent.</summary>
    public bool Enabled { get; set; }
    /// <summary>Ollama server endpoint.</summary>
    public string Endpoint { get; set; } = "http://127.0.0.1:11434";
    /// <summary>Tool-capable chat model.</summary>
    public string Model { get; set; } = "qwen3.5:4b";
    /// <summary>Maximum source files accepted in one run; larger repositories fail explicitly.</summary>
    public int MaxFiles { get; set; } = 100;
    /// <summary>Maximum tool calls per file.</summary>
    public int MaxToolCallsPerFile { get; set; } = 12;
    /// <summary>Maximum source file size in characters.</summary>
    public int MaxFileCharacters { get; set; } = 200000;
    /// <summary>Maximum time allowed per file.</summary>
    public int TimeoutSecondsPerFile { get; set; } = 300;
    /// <summary>Number of semantic node-to-edge passes the block pipeline runs; defaults to one.</summary>
    public int Iterations { get; set; } = 1;
}
