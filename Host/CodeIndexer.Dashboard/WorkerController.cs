using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CodeIndexer.Dashboard;

public sealed record WorkerSnapshot(string Status, string? Stage, string? Repository, IReadOnlyList<string> Events);

public sealed class WorkerController : IHostedService, IDisposable
{
    private const string Prefix = "CODEINDEXER_PROGRESS:";
    private readonly object _sync = new();
    private readonly string _workerDirectory;
    private readonly string _workerDll;
    private Process? _process;
    private string _status = "idle";
    private string? _outcome;
    private string? _stage;
    private string? _repository;
    private readonly List<string> _events = [];
    public event Action? Changed;

    public WorkerController(IWebHostEnvironment environment)
        : this(Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "CodeIndexer.Worker")),
#if DEBUG
            "Debug") { }
#else
            "Release") { }
#endif

    public WorkerController(string workerDirectory, string configuration)
    {
        _workerDirectory = workerDirectory;
        _workerDll = Path.Combine(workerDirectory, "bin", configuration, "net9.0", "CodeIndexer.Worker.dll");
    }

    public WorkerSnapshot Snapshot()
    {
        lock (_sync) return new(_status, _stage, _repository, _events.ToArray());
    }

    public void Start(DashboardSettings settings)
    {
        DashboardStore.Validate(settings);
        var repository = settings.Repositories.Single(item => item.Id == settings.SelectedRepositoryId);
        lock (_sync)
        {
            if (_process is not null) throw new InvalidOperationException("ورکر در حال اجراست.");
            if (!File.Exists(_workerDll)) throw new InvalidOperationException("فایل اجرایی ورکر پیدا نشد؛ ابتدا پروژه را build کنید.");
            var start = new ProcessStartInfo("dotnet") { WorkingDirectory = _workerDirectory, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, CreateNoWindow = true };
            start.ArgumentList.Add(_workerDll);
            void Set(string key, object value) => start.Environment[key.Replace(":", "__")] = Convert.ToString(value, CultureInfo.InvariantCulture);
            Set("Dashboard:ControlEnabled", true);
            Set("Repository:Provider", repository.Provider); Set("Repository:Location", repository.Location); Set("Repository:Revision", repository.Revision);
            Set("SemanticIndexing:Enabled", settings.SemanticEnabled); Set("SemanticIndexing:Endpoint", settings.SemanticEndpoint); Set("SemanticIndexing:Model", settings.SemanticModel);
            Set("CodeVectorize:Enabled", settings.VectorEnabled); Set("CodeVectorize:OllamaEndpoint", settings.VectorEndpoint); Set("CodeVectorize:Model", settings.VectorModel);
            Set("Persistence:CodeIndex:Enabled", settings.CodeStoreEnabled); Set("Persistence:CodeIndex:Provider", settings.CodeStoreProvider);
            Set("Persistence:Repository:Enabled", settings.RepositoryStoreEnabled);
            Set("Persistence:Graph:Enabled", settings.GraphStoreEnabled); Set("Persistence:Graph:Provider", settings.GraphStoreProvider);
            Set("Persistence:Vectorize:Enabled", settings.VectorStoreEnabled); Set("Persistence:Vectorize:Provider", settings.VectorStoreProvider);
            Set("IndexPipeline:RefinementIterations", settings.Iterations); Set("IndexPipeline:SimilarityThreshold", settings.Similarity);
            Set("IndexPipeline:NeighborsPerEntity", settings.Neighbors); Set("IndexPipeline:MaxGroupsPerIteration", settings.MaxGroups);
            Set("Seq:Enabled", settings.SeqEnabled);
            var process = Process.Start(start) ?? throw new InvalidOperationException("اجرای ورکر ناموفق بود.");
            _process = process; _status = "starting"; _outcome = null; _stage = null; _repository = repository.Name; _events.Clear();
            _ = MonitorAsync(process);
        }
        Changed?.Invoke();
    }

    public async Task RequestStopAsync()
    {
        Process? process;
        lock (_sync)
        {
            process = _process;
            if (process is null || _status == "stopping") return;
            _status = "stopping";
        }
        Changed?.Invoke();
        try { await process.StandardInput.WriteLineAsync("stop"); await process.StandardInput.FlushAsync(); }
        catch (InvalidOperationException) { }
        catch (IOException) { }
    }

    private async Task MonitorAsync(Process process)
    {
        var stdout = ReadAsync(process.StandardOutput);
        var stderr = ReadAsync(process.StandardError);
        await process.WaitForExitAsync();
        await Task.WhenAll(stdout, stderr);
        lock (_sync)
        {
            _status = process.ExitCode != 0 ? "failed" : _outcome ?? (_status == "stopping" ? "cancelled" : "completed");
            _process = null;
            _stage = null;
        }
        process.Dispose();
        Changed?.Invoke();
    }

    private async Task ReadAsync(StreamReader reader)
    {
        while (await reader.ReadLineAsync() is { } line)
        {
            lock (_sync)
            {
                if (line.StartsWith(Prefix, StringComparison.Ordinal))
                {
                    try
                    {
                        using var document = JsonDocument.Parse(line[Prefix.Length..]);
                        var root = document.RootElement;
                        var kind = root.GetProperty("kind").GetString();
                        var stage = root.TryGetProperty("stage", out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                        if (kind == "started" && _status != "stopping") _status = "running";
                        if (kind == "stage_started") _stage = stage;
                        if (kind is "stage_started" or "stage_finished" or "stage_failed") AddEvent($"{DateTime.Now:HH:mm:ss}  {kind}  {stage}");
                        if (kind is "completed" or "cancelled" or "failed") _outcome = kind;
                    }
                    catch (JsonException) { AddEvent(line); }
                }
                else AddEvent(line);
            }
            Changed?.Invoke();
        }
    }

    private void AddEvent(string line)
    {
        _events.Add(line);
        if (_events.Count > 200) _events.RemoveAt(0);
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await RequestStopAsync();
        Process? process;
        lock (_sync) process = _process;
        if (process is not null)
            try { await process.WaitForExitAsync(cancellationToken); } catch (OperationCanceledException) { }
    }
    public void Dispose() { }
}
