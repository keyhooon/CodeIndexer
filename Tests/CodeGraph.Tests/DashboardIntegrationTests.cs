using CodeIndexer.Dashboard;
using CodeIndexing.Tests.Support;
using Xunit;

namespace CodeGraph.Tests;

public sealed class DashboardIntegrationTests
{
    [Fact]
    public async Task SavesSettingsAndRunsRealWorkerWithStageEvents()
    {
        using var workspace = new IndexingWorkspace();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CodeIndexer.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var workerDirectory = Path.Combine(root!.FullName, "Host", "CodeIndexer.Worker");
        var store = new DashboardStore(Path.Combine(workspace.Root, "dashboard.json"), workerDirectory);
        var settings = new DashboardSettings { SemanticEnabled = false, VectorEnabled = false, SeqEnabled = false,
            Iterations = 0, Neighbors = 5, MaxGroups = 10 };
        var repository = new RepositoryEntry { Name = "fixture", Provider = "filesystem", Location = workspace.RepositoryPath };
        settings.Repositories.Add(repository);
        settings.SelectedRepositoryId = repository.Id;
        await store.SaveAsync(settings);
        var loaded = await store.LoadAsync();
        Assert.Equal(repository.Location, Assert.Single(loaded.Repositories).Location);
#if DEBUG
        using var worker = new WorkerController(workerDirectory, "Debug");
#else
        using var worker = new WorkerController(workerDirectory, "Release");
#endif
        worker.Start(loaded);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (worker.Snapshot().Status is "starting" or "running" or "stopping")
            await Task.Delay(100, timeout.Token);
        var result = worker.Snapshot();
        Assert.True(result.Status == "completed", string.Join(Environment.NewLine, result.Events));
        Assert.Equal("fixture", result.Repository);
        Assert.Contains(result.Events, item => item.Contains("stage_started  syntax-index"));
        Assert.Contains(result.Events, item => item.Contains("stage_finished  syntax-graph"));
    }

    [Fact]
    public async Task StopRequestsCancellationOfRealWorker()
    {
        using var workspace = new IndexingWorkspace();
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "CodeIndexer.sln"))) root = root.Parent;
        Assert.NotNull(root);
        var repository = new RepositoryEntry { Name = "fixture", Provider = "filesystem", Location = workspace.RepositoryPath };
        var settings = new DashboardSettings { Repositories = [repository], SelectedRepositoryId = repository.Id,
            Iterations = 0, Neighbors = 5, MaxGroups = 10 };
#if DEBUG
        using var worker = new WorkerController(Path.Combine(root!.FullName, "Host", "CodeIndexer.Worker"), "Debug");
#else
        using var worker = new WorkerController(Path.Combine(root!.FullName, "Host", "CodeIndexer.Worker"), "Release");
#endif
        worker.Start(settings);
        await worker.RequestStopAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (worker.Snapshot().Status is "starting" or "running" or "stopping")
            await Task.Delay(100, timeout.Token);
        var result = worker.Snapshot();
        Assert.True(result.Status == "cancelled", string.Join(Environment.NewLine, result.Events));
    }

    [Fact]
    public void RejectsSemanticRefinementWithoutSearchableVectorStore()
    {
        var repository = new RepositoryEntry { Name = "fixture", Provider = "filesystem", Location = "." };
        var settings = new DashboardSettings { Repositories = [repository], SelectedRepositoryId = repository.Id,
            SemanticEnabled = true, Iterations = 1, Neighbors = 5, MaxGroups = 10 };
        Assert.Throws<InvalidOperationException>(() => DashboardStore.Validate(settings));
    }
}
