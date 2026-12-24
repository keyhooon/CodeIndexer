using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Abstractions;
using CodeVectorize.Domain;

namespace CodeIndexer.Worker.Pipeline;

internal sealed class IndexPipelineContext(RepositoryLocation location)
{
    public RepositoryLocation Location { get; } = location;
    public CodeIndex? Syntax { get; set; }
    public string? IndexId { get; set; }
    public SemanticIndex? Semantic { get; set; }
    public VectorizeResult? Vectors { get; set; }
}
