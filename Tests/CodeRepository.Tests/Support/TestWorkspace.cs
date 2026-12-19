using System.Diagnostics;
using CodeRepository.Abstractions;
using CodeRepository.FileSystem;
using CodeRepository.Git;
using CodeRepository.Persistence.Abstractions;
using CodeRepository.Persistence.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodeRepository.Tests.Support;

internal sealed class TestWorkspace : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "codeindexer-tests-" + Guid.NewGuid().ToString("N"));

    public TestWorkspace() => Directory.CreateDirectory(Root);

    public string DirectoryAt(string name)
    {
        var directory = Path.Combine(Root, name);
        Directory.CreateDirectory(directory);
        return directory;
    }

    public GitRepositoryProvider Git(bool includeUntracked = false) =>
        new(Options.Create(new RepositoryOptions
        {
            CloneDirectory = Path.Combine(Root, "clones"),
            IncludeUntrackedFiles = includeUntracked
        }), NullLogger<GitRepositoryProvider>.Instance);

    public FileSystemRepositoryProvider FileSystem(params string[] excluded) =>
        new(Options.Create(new RepositoryOptions { ExcludedDirectories = excluded }));

    public SqliteRepositoryStore Sqlite() =>
        new(Options.Create(new RepositoryStoreOptions { ConnectionString = $"Data Source={Path.Combine(Root, "data", "repositories.db")};Pooling=False" }),
            NullLogger<SqliteRepositoryStore>.Instance);

    public async Task<string> CreateGitRepositoryAsync(string name, string content = "original content")
    {
        var directory = DirectoryAt(name);
        Directory.CreateDirectory(Path.Combine(directory, "nested"));
        await GitCommandAsync(directory, "init");
        await GitCommandAsync(directory, "config", "user.name", "Integration Tests");
        await GitCommandAsync(directory, "config", "user.email", "integration-tests@example.invalid");
        await File.WriteAllTextAsync(Path.Combine(directory, "nested", "sample.cs"), content);
        await GitCommandAsync(directory, "add", ".");
        await GitCommandAsync(directory, "commit", "-m", "Initial commit");
        await GitCommandAsync(directory, "tag", "test-tag");
        return directory;
    }

    public static async Task<string> GitCommandAsync(string directory, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start Git.");
        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var output = await outputTask;
        var error = await errorTask;
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Git failed: {error}");
        return output.Trim();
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
