using System.Text.Json;

namespace CodeIndexer.Worker;

internal sealed class DashboardProgress
{
    public const string Prefix = "CODEINDEXER_PROGRESS:";

    public void Write(string kind, string? stage = null) =>
        Console.WriteLine(Prefix + JsonSerializer.Serialize(new { kind, stage, time = DateTimeOffset.UtcNow }));
}

internal sealed class DashboardControlService(IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var line = await Task.Run(Console.In.ReadLine, CancellationToken.None).WaitAsync(stoppingToken);
                if (line is null || line == "stop")
                {
                    lifetime.StopApplication();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
