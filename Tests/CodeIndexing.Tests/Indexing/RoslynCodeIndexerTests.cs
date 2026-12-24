using CodeIndexer.Syntax.Domain;
using CodeIndexing.Tests.Support;
using CodeRepository.Abstractions;
using Xunit;

namespace CodeIndexing.Tests.Indexing;

public sealed class RoslynCodeIndexerTests
{
    [Fact]
    public async Task IndexesAllFilesAndAggregatesDomainModel()
    {
        using var workspace = new IndexingWorkspace();
        var index = await workspace.FileSystemIndexer().IndexAsync(new RepositoryLocation(workspace.RepositoryPath));

        Assert.Equal("filesystem", index.Repository.Provider);
        Assert.Equal(new[] { "Broken.cs", "Worker.cs", "notes.txt" }, index.Files.Select(file => file.RelativePath));
        Assert.Contains(index.EnumerateEntities(), entity => entity.Kind == CodeEntityKind.Class && entity.Name == "Worker");
        Assert.NotEmpty(index.EnumerateDiagnostics());
        Assert.Equal(index.Files.SelectMany(file => file.Relationships), index.Relationships);
        Assert.Empty(index.Files.Single(file => file.RelativePath == "notes.txt").Entities);
    }

    [Fact]
    public async Task IndexesPinnedGitRevisionInsteadOfModifiedWorkingFile()
    {
        using var workspace = new IndexingWorkspace();
        var address = await workspace.InitializeGitAsync();
        await File.WriteAllTextAsync(Path.Combine(workspace.RepositoryPath, "Worker.cs"), "class Changed {} ");

        var index = await workspace.GitIndexer().IndexAsync(new RepositoryLocation(address, "indexed-version"));

        Assert.Equal("git", index.Repository.Provider);
        Assert.NotNull(index.Repository.Revision);
        Assert.Contains(index.EnumerateEntities(), entity => entity.Name == "Worker");
        Assert.DoesNotContain(index.EnumerateEntities(), entity => entity.Name == "Changed");
    }
}
