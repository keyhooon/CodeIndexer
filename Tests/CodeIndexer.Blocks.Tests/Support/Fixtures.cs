using CodeIndexer.Domain.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using CodeRepository.Domain;
using CodeVectorize.Domain;

namespace CodeIndexer.Blocks.Tests.Support;

internal static class Fixtures
{
    public static RepositoryDescriptor Descriptor { get; } = new("sample", "/repo/sample", "filesystem", "rev-1");

    public static CodeIndex CodeIndex { get; } = new(Descriptor, [], [], DateTimeOffset.UnixEpoch);

    public static SemanticIndex SemanticIndex { get; } = new(Descriptor, "index-1", [], [], DateTimeOffset.UnixEpoch);

    public static VectorizeResult VectorizeResult { get; } = new(Descriptor, "model", [], DateTimeOffset.UnixEpoch);

    public static RepositorySnapshot Snapshot { get; } = new(
        new RepositoryIdentity("sample", "/repo/sample", RepositoryProviderKind.FileSystem),
        RepositoryRevision.WorkingTree,
        [],
        DateTimeOffset.UnixEpoch);

    public static RepositorySnapshot PinnedSnapshot { get; } = new(
        new RepositoryIdentity("sample", "/repo/sample", RepositoryProviderKind.FileSystem),
        new RepositoryRevision("rev-1", RepositoryRevisionKind.Commit),
        [],
        DateTimeOffset.UnixEpoch);
}
