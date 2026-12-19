using System.Text.Json;

namespace CodeIndexer.Dashboard;

public sealed class RepositoryEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Provider { get; set; } = "git";
    public string Location { get; set; } = "";
    public string Revision { get; set; } = "";
}

public sealed class DashboardSettings
{
    public List<RepositoryEntry> Repositories { get; set; } = [];
    public string SelectedRepositoryId { get; set; } = "";
    public bool SemanticEnabled { get; set; }
    public bool VectorEnabled { get; set; }
    public bool CodeStoreEnabled { get; set; }
    public bool RepositoryStoreEnabled { get; set; }
    public bool GraphStoreEnabled { get; set; }
    public bool VectorStoreEnabled { get; set; }
    public string CodeStoreProvider { get; set; } = "mongo";
    public string GraphStoreProvider { get; set; } = "neo4j";
    public string VectorStoreProvider { get; set; } = "qdrant";
    public string SemanticEndpoint { get; set; } = "http://127.0.0.1:11434";
    public string SemanticModel { get; set; } = "qwen3.5:4b";
    public string VectorEndpoint { get; set; } = "http://127.0.0.1:11434";
    public string VectorModel { get; set; } = "bge-m3:latest";
    public int Iterations { get; set; }
    public double Similarity { get; set; } = 0.75;
    public int Neighbors { get; set; } = 5;
    public int MaxGroups { get; set; } = 20;
    public bool SeqEnabled { get; set; }
}

public sealed class DashboardStore
{
    private readonly string _path;
    private readonly string _workerDirectory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public DashboardStore(IWebHostEnvironment environment)
        : this(Path.Combine(environment.ContentRootPath, "dashboard.local.json"),
            Path.GetFullPath(Path.Combine(environment.ContentRootPath, "..", "CodeIndexer.Worker"))) { }

    public DashboardStore(string path, string workerDirectory) => (_path, _workerDirectory) = (path, workerDirectory);

    public async Task<DashboardSettings> LoadAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (File.Exists(_path))
                return JsonSerializer.Deserialize<DashboardSettings>(await File.ReadAllTextAsync(_path), JsonOptions)
                    ?? throw new InvalidOperationException("Dashboard settings are empty.");
            var config = new ConfigurationBuilder().SetBasePath(_workerDirectory)
                .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Local.json", optional: true)
                .AddEnvironmentVariables().Build();
            var repository = new RepositoryEntry { Name = "مخزن پیش‌فرض", Provider = config["Repository:Provider"] ?? "git",
                Location = config["Repository:Location"] ?? "", Revision = config["Repository:Revision"] ?? "" };
            return new DashboardSettings
            {
                Repositories = [repository], SelectedRepositoryId = repository.Id,
                SemanticEnabled = config.GetValue<bool>("SemanticIndexing:Enabled"),
                VectorEnabled = config.GetValue<bool>("CodeVectorize:Enabled"),
                CodeStoreEnabled = config.GetValue<bool>("Persistence:CodeIndex:Enabled"),
                RepositoryStoreEnabled = config.GetValue<bool>("Persistence:Repository:Enabled"),
                GraphStoreEnabled = config.GetValue<bool>("Persistence:Graph:Enabled"),
                VectorStoreEnabled = config.GetValue<bool>("Persistence:Vectorize:Enabled"),
                CodeStoreProvider = config["Persistence:CodeIndex:Provider"] ?? "mongo",
                GraphStoreProvider = config["Persistence:Graph:Provider"] ?? "neo4j",
                VectorStoreProvider = config["Persistence:Vectorize:Provider"] ?? "qdrant",
                SemanticEndpoint = config["SemanticIndexing:Endpoint"] ?? "http://127.0.0.1:11434",
                SemanticModel = config["SemanticIndexing:Model"] ?? "qwen3.5:4b",
                VectorEndpoint = config["CodeVectorize:OllamaEndpoint"] ?? "http://127.0.0.1:11434",
                VectorModel = config["CodeVectorize:Model"] ?? "bge-m3:latest",
                Iterations = config.GetValue("IndexPipeline:RefinementIterations", 0),
                Similarity = config.GetValue("IndexPipeline:SimilarityThreshold", 0.75),
                Neighbors = config.GetValue("IndexPipeline:NeighborsPerEntity", 5),
                MaxGroups = config.GetValue("IndexPipeline:MaxGroupsPerIteration", 20),
                SeqEnabled = config.GetValue("Seq:Enabled", true)
            };
        }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(DashboardSettings settings)
    {
        Validate(settings);
        await _gate.WaitAsync();
        try
        {
            var temporary = _path + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporary, _path, overwrite: true);
        }
        finally { _gate.Release(); }
    }

    public static void Validate(DashboardSettings settings)
    {
        if (settings.Repositories.Count == 0 || !settings.Repositories.Any(item => item.Id == settings.SelectedRepositoryId))
            throw new InvalidOperationException("یک مخزن انتخاب کنید.");
        if (settings.Repositories.Any(item => string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Location) || item.Provider is not ("git" or "filesystem")))
            throw new InvalidOperationException("نام، آدرس و نوع همهٔ مخزن‌ها را مشخص کنید.");
        if (settings.Iterations is < 0 or > 20 || !double.IsFinite(settings.Similarity) || settings.Similarity is < -1 or > 1 || settings.Neighbors is < 2 or > 100 || settings.MaxGroups is < 1 or > 1000)
            throw new InvalidOperationException("مقادیر پایپ‌لاین خارج از محدوده هستند.");
        if (settings.SemanticEnabled && settings.Iterations > 0 && (!settings.VectorEnabled || !settings.GraphStoreEnabled || !settings.VectorStoreEnabled || settings.VectorStoreProvider != "qdrant"))
            throw new InvalidOperationException("تکرار معنایی به گراف، بردارسازی و ذخیره‌ساز قابل جست‌وجوی Qdrant نیاز دارد.");
        if (settings.SemanticEnabled && (!Uri.TryCreate(settings.SemanticEndpoint, UriKind.Absolute, out _) || string.IsNullOrWhiteSpace(settings.SemanticModel)) ||
            settings.VectorEnabled && (!Uri.TryCreate(settings.VectorEndpoint, UriKind.Absolute, out _) || string.IsNullOrWhiteSpace(settings.VectorModel)))
            throw new InvalidOperationException("آدرس سرویس و نام مدل را بررسی کنید.");
    }
}
