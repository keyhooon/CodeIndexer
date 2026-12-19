using CodeRepository.Abstractions;
using CodeRepository.Domain;
using CodeRepository.Tests.Support;
using Xunit;

namespace CodeRepository.Tests.FileSystem;

public sealed class FileSystemRepositoryProviderTests
{
    [Fact]
    public async Task ListsSortedFilesExcludesFoldersAndReadsContents()
    {
        using var workspace = new TestWorkspace();
        var root = workspace.DirectoryAt("repository");
        Directory.CreateDirectory(Path.Combine(root, "nested", "BIN"));
        await File.WriteAllTextAsync(Path.Combine(root, "z.txt"), "text");
        await File.WriteAllTextAsync(Path.Combine(root, "nested", "a.cs"), "class A {}");
        await File.WriteAllTextAsync(Path.Combine(root, "nested", "BIN", "ignored.cs"), "ignored");

        var repository = await workspace.FileSystem("bin").OpenAsync(new RepositoryLocation(root));

        Assert.Equal(RepositoryProviderKind.FileSystem, repository.Snapshot.Identity.Provider);
        Assert.True(repository.Snapshot.Revision.IsWorkingTree);
        Assert.Equal(new[] { "nested/a.cs", "z.txt" }, repository.Snapshot.Files.Select(file => file.RelativePath));
        var file = repository.Snapshot.Files[0];
        Assert.Equal(10, file.SizeInBytes);
        Assert.Equal("class A {}", await repository.ReadFileAsync(file));
    }

    [Fact]
    public async Task RejectsMissingDirectory()
    {
        using var workspace = new TestWorkspace();
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => workspace.FileSystem().OpenAsync(new RepositoryLocation(Path.Combine(workspace.Root, "missing"))));
    }

    [Fact]
    public async Task HonorsCancellation()
    {
        using var workspace = new TestWorkspace();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => workspace.FileSystem().OpenAsync(new RepositoryLocation(workspace.Root), cancellation.Token));
    }
}
