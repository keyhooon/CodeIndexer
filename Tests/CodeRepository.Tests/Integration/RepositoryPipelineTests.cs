using CodeRepository.Abstractions;
using CodeRepository.Domain;
using CodeRepository.Tests.Support;
using Xunit;

namespace CodeRepository.Tests.Integration;

public sealed class RepositoryPipelineTests
{
    [Theory]
    [InlineData("first source", "first content")]
    [InlineData("second source", "second content")]
    public async Task ClonesGitReadsFilesAndPersistsSnapshotToSqlite(string repositoryName, string content)
    {
        using var workspace = new TestWorkspace();
        var source = await workspace.CreateGitRepositoryAsync(repositoryName, content);
        var address = new Uri(source + Path.DirectorySeparatorChar).AbsoluteUri;
        var repository = await workspace.Git().OpenAsync(new RepositoryLocation(address, "test-tag"));
        var file = Assert.Single(repository.Snapshot.Files);
        Assert.Equal(content, await repository.ReadFileAsync(file));

        var store = workspace.Sqlite();
        var id = await store.SaveSnapshotAsync(repository.Snapshot);
        var restored = await workspace.Sqlite().LoadSnapshotAsync(id);

        Assert.NotNull(restored);
        Assert.Equal(repository.Snapshot.Identity, restored.Snapshot.Identity);
        Assert.Equal(RepositoryRevisionKind.Tag, restored.Snapshot.Revision.Kind);
        Assert.Equal(repository.Snapshot.Revision, restored.Snapshot.Revision);
        Assert.Equal(repository.Snapshot.Files, restored.Snapshot.Files);
        Assert.Equal(file.SizeInBytes, Assert.Single(await store.ListSnapshotsAsync()).TotalSizeInBytes);
    }

    [Fact]
    public async Task PersistsFileSystemSnapshotToSqlite()
    {
        using var workspace = new TestWorkspace();
        var root = workspace.DirectoryAt("source");
        await File.WriteAllTextAsync(Path.Combine(root, "source.cs"), "class Source {}");
        var repository = await workspace.FileSystem().OpenAsync(new RepositoryLocation(root));

        var store = workspace.Sqlite();
        var id = await store.SaveSnapshotAsync(repository.Snapshot);
        var restored = await store.LoadSnapshotAsync(id);

        Assert.NotNull(restored);
        Assert.Equal(RepositoryProviderKind.FileSystem, restored.Snapshot.Identity.Provider);
        Assert.Equal(repository.Snapshot.Files, restored.Snapshot.Files);
    }
}
