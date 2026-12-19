using CodeRepository.Abstractions;
using CodeRepository.Domain;
using CodeRepository.Git;
using CodeRepository.Tests.Support;
using Xunit;

namespace CodeRepository.Tests.Git;

public sealed class GitRepositoryProviderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpensLocalPathAndFileUrl(bool useUrl)
    {
        using var workspace = new TestWorkspace();
        var path = await workspace.CreateGitRepositoryAsync("repository with spaces");
        var address = useUrl ? new Uri(path + Path.DirectorySeparatorChar).AbsoluteUri : Path.Combine(path, "nested");

        var repository = await workspace.Git().OpenAsync(new RepositoryLocation(address));

        Assert.Equal(RepositoryProviderKind.Git, repository.Snapshot.Identity.Provider);
        Assert.True(repository.Snapshot.Revision.IsWorkingTree);
        Assert.NotEmpty(repository.Snapshot.Revision.Value);
        var file = Assert.Single(repository.Snapshot.Files);
        Assert.Equal("nested/sample.cs", file.RelativePath);
        Assert.Equal("original content", await repository.ReadFileAsync(file));
    }

    [Fact]
    public async Task PinnedTagReadsCommittedContentInsteadOfWorkingTree()
    {
        using var workspace = new TestWorkspace();
        var path = await workspace.CreateGitRepositoryAsync("repo");
        await File.WriteAllTextAsync(Path.Combine(path, "nested", "sample.cs"), "modified");
        var provider = workspace.Git();

        var working = await provider.OpenAsync(new RepositoryLocation(path));
        var pinned = await provider.OpenAsync(new RepositoryLocation(path, "test-tag"));

        Assert.Equal("modified", await working.ReadFileAsync(Assert.Single(working.Snapshot.Files)));
        Assert.Equal(RepositoryRevisionKind.Tag, pinned.Snapshot.Revision.Kind);
        Assert.Equal("original content", await pinned.ReadFileAsync(Assert.Single(pinned.Snapshot.Files)));
    }

    [Fact]
    public async Task IncludesUntrackedFilesOnlyWhenEnabled()
    {
        using var workspace = new TestWorkspace();
        var path = await workspace.CreateGitRepositoryAsync("repo");
        await File.WriteAllTextAsync(Path.Combine(path, "untracked.cs"), "untracked");

        var excluded = await workspace.Git().OpenAsync(new RepositoryLocation(path));
        var included = await workspace.Git(true).OpenAsync(new RepositoryLocation(path));
        var pinned = await workspace.Git(true).OpenAsync(new RepositoryLocation(path, "test-tag"));

        Assert.DoesNotContain(excluded.Snapshot.Files, file => file.RelativePath == "untracked.cs");
        Assert.Contains(included.Snapshot.Files, file => file.RelativePath == "untracked.cs");
        Assert.DoesNotContain(pinned.Snapshot.Files, file => file.RelativePath == "untracked.cs");
    }

    [Fact]
    public async Task FetchesNewTagsForExistingClone()
    {
        using var workspace = new TestWorkspace();
        var path = await workspace.CreateGitRepositoryAsync("repo");
        var address = new Uri(path + Path.DirectorySeparatorChar).AbsoluteUri;
        var provider = workspace.Git();
        await provider.OpenAsync(new RepositoryLocation(address));
        await TestWorkspace.GitCommandAsync(path, "tag", "new-tag");

        var fetched = await provider.OpenAsync(new RepositoryLocation(address, "new-tag"));

        Assert.Equal(RepositoryRevisionKind.Tag, fetched.Snapshot.Revision.Kind);
    }

    [Fact]
    public async Task RejectsUnknownRevision()
    {
        using var workspace = new TestWorkspace();
        var path = await workspace.CreateGitRepositoryAsync("repo");
        await Assert.ThrowsAsync<GitCommandException>(() => workspace.Git().OpenAsync(new RepositoryLocation(path, "missing-revision")));
    }
}
