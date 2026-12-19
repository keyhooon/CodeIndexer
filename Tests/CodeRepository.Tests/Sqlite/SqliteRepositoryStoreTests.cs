using CodeRepository.Domain;
using CodeRepository.Tests.Support;
using Xunit;

namespace CodeRepository.Tests.Sqlite;

public sealed class SqliteRepositoryStoreTests
{
    [Fact]
    public async Task SavesAndLoadsSnapshotWithOrderedFilesAndNullableMetadata()
    {
        using var workspace = new TestWorkspace();
        var store = workspace.Sqlite();
        var snapshot = Snapshot("first", "revision", [new("z.cs", "C#", 12), new("a.txt", "text", null)]);

        var id = await store.SaveSnapshotAsync(snapshot);
        var loaded = await workspace.Sqlite().LoadSnapshotAsync(id);

        Assert.NotNull(loaded);
        Assert.Equal(id, loaded.Id);
        Assert.Equal(snapshot.Identity, loaded.Snapshot.Identity);
        Assert.Equal(snapshot.Revision, loaded.Snapshot.Revision);
        Assert.Equal(snapshot.CapturedAtUtc, loaded.Snapshot.CapturedAtUtc);
        Assert.Equal(snapshot.Files, loaded.Snapshot.Files);
        var summary = Assert.Single(await store.ListSnapshotsAsync("first"));
        Assert.Equal(2, summary.FileCount);
        Assert.Equal(12, summary.TotalSizeInBytes);
    }

    [Fact]
    public async Task ReplacesExistingSnapshotWithoutLeavingOldFiles()
    {
        using var workspace = new TestWorkspace();
        var store = workspace.Sqlite();
        var initial = Snapshot("first", "revision", [new("old.cs", "C#", 1)]);
        var replacement = initial with { Files = [new("new.cs", "C#", 2)] };

        var firstId = await store.SaveSnapshotAsync(initial);
        var secondId = await store.SaveSnapshotAsync(replacement);

        Assert.Equal(firstId, secondId);
        var loaded = await store.LoadSnapshotAsync(firstId);
        Assert.NotNull(loaded);
        Assert.Equal(replacement.Files, loaded.Snapshot.Files);
        Assert.Single(await store.ListSnapshotsAsync());
    }

    [Fact]
    public async Task ListsSeparateRevisionsAndFiltersByRepositoryName()
    {
        using var workspace = new TestWorkspace();
        var store = workspace.Sqlite();
        await Task.WhenAll(store.InitializeAsync(), store.InitializeAsync());
        var firstId = await store.SaveSnapshotAsync(Snapshot("first", "one", []));
        var secondId = await store.SaveSnapshotAsync(Snapshot("first", "two", []));
        await store.SaveSnapshotAsync(Snapshot("second", "one", []));

        var firstSnapshots = await store.ListSnapshotsAsync("first");

        Assert.NotEqual(firstId, secondId);
        Assert.Equal(2, firstSnapshots.Count);
        Assert.All(firstSnapshots, summary => Assert.Equal("first", summary.Identity.Name));
        Assert.Empty(await store.ListSnapshotsAsync("missing"));
        Assert.Null(await store.LoadSnapshotAsync("missing"));
    }

    private static RepositorySnapshot Snapshot(string name, string revision, IReadOnlyList<RepositoryFileEntry> files) =>
        new(new RepositoryIdentity(name, $"/repositories/{name}", RepositoryProviderKind.Git, "main"),
            new RepositoryRevision(revision, RepositoryRevisionKind.Commit), files,
            new DateTimeOffset(2025, 1, 2, 3, 4, 5, TimeSpan.Zero));
}
