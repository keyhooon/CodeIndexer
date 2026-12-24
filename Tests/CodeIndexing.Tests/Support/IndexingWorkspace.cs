using System.Diagnostics;
using CodeAnalysis;
using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Persistence.Sqlite;
using CodeIndexer.Syntax.Domain;
using CodeIndexing.Roslyn;
using CodeRepository.Abstractions;
using CodeRepository.FileSystem;
using CodeRepository.Git;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace CodeIndexing.Tests.Support;

internal sealed class IndexingWorkspace : IDisposable
{
    public const string Source = """
        namespace Sample;
        public interface IWorker { void Run(); }
        public class Worker : IWorker
        {
            public void Run() { Helper(); }
            private void Helper() { }
        }
        """;

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "codeindexing-tests-" + Guid.NewGuid().ToString("N"));
    public string RepositoryPath => Path.Combine(Root, "source repository");

    public IndexingWorkspace()
    {
        Directory.CreateDirectory(RepositoryPath);
        File.WriteAllText(Path.Combine(RepositoryPath, "Worker.cs"), Source);
        File.WriteAllText(Path.Combine(RepositoryPath, "Broken.cs"), "namespace Sample; public class Broken { void M( }");
        File.WriteAllText(Path.Combine(RepositoryPath, "notes.txt"), "not C#");
    }

    public RoslynCodeIndexer FileSystemIndexer() => CreateIndexer(new FileSystemRepositoryProvider(
        Options.Create(new RepositoryOptions { ExcludedDirectories = [".git"] })));

    public RoslynCodeIndexer GitIndexer() => CreateIndexer(new GitRepositoryProvider(
        Options.Create(new RepositoryOptions { CloneDirectory = Path.Combine(Root, "clones") }),
        NullLogger<GitRepositoryProvider>.Instance));

    public SqliteCodeIndexStore SqliteStore() => new(Options.Create(new CodeIndexStoreOptions
    {
        Provider = CodeIndexStoreProviders.Sqlite,
        ConnectionString = $"Data Source={Path.Combine(Root, "db", "index.db")};Pooling=False"
    }), NullLogger<SqliteCodeIndexStore>.Instance);

    public async Task<string> InitializeGitAsync()
    {
        await GitAsync("init");
        await GitAsync("config", "user.name", "Indexing Tests");
        await GitAsync("config", "user.email", "tests@example.invalid");
        await GitAsync("add", ".");
        await GitAsync("commit", "-m", "Initial source");
        await GitAsync("tag", "indexed-version");
        return new Uri(RepositoryPath + Path.DirectorySeparatorChar).AbsoluteUri;
    }

    private static RoslynCodeIndexer CreateIndexer(IRepositoryProvider provider) =>
        new(provider, new RoslynCodeAnalyzer(), NullLogger<RoslynCodeIndexer>.Instance);

    private async Task GitAsync(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = RepositoryPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Git.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        await output;
        var errorText = await error;
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Git failed: {errorText}");
    }

    public static void AssertRoundTrip(CodeIndex expected, CodeIndex actual)
    {
        Assert.Equal(expected.Repository, actual.Repository);
        Assert.Equal(expected.CreatedAtUtc, actual.CreatedAtUtc);
        Assert.Equal(expected.Relationships, actual.Relationships);
        Assert.Equal(expected.Files.Count, actual.Files.Count);
        for (var index = 0; index < expected.Files.Count; index++)
        {
            var expectedFile = expected.Files[index];
            var actualFile = actual.Files[index];
            Assert.Equal(expectedFile.RelativePath, actualFile.RelativePath);
            Assert.Equal(expectedFile.Language, actualFile.Language);
            Assert.Equal(expectedFile.Relationships, actualFile.Relationships);
            Assert.Equal(expectedFile.Diagnostics, actualFile.Diagnostics);
            Assert.Equal(expectedFile.Entities.Count, actualFile.Entities.Count);
            for (var entityIndex = 0; entityIndex < expectedFile.Entities.Count; entityIndex++)
            {
                var expectedEntity = expectedFile.Entities[entityIndex];
                var actualEntity = actualFile.Entities[entityIndex];
                Assert.Equal(expectedEntity with { Modifiers = actualEntity.Modifiers }, actualEntity);
                Assert.Equal(expectedEntity.Modifiers, actualEntity.Modifiers);
            }
        }
    }

    public void Dispose()
    {
        if (!Directory.Exists(Root))
            return;
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(Root, recursive: true);
    }
}
