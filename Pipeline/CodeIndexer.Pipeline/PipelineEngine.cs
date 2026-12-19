using System.Threading.Tasks.Dataflow;
using System.Diagnostics;

namespace CodeIndexer.Pipeline;

public sealed record PipelineStep<T>(string Name, Func<T, CancellationToken, Task<T>> Execute);

public interface IPipelineStep<T>
{
    string Name { get; }
    Task<T> ExecuteAsync(T state, CancellationToken cancellationToken);
}

public static class PipelineTelemetry
{
    public const string SourceName = "CodeIndexer.Pipeline";
    public static readonly ActivitySource Source = new(SourceName);
}

public sealed class PipelineEngine<T>
{
    private readonly List<PipelineStep<T>> _steps = [];
    private readonly Action<string, TimeSpan?, Exception?>? _observe;

    public PipelineEngine(Action<string, TimeSpan?, Exception?>? observe = null) => _observe = observe;

    public PipelineEngine<T> Add(IPipelineStep<T> step)
    {
        ArgumentNullException.ThrowIfNull(step);
        return Add(step.Name, step.ExecuteAsync);
    }

    public PipelineEngine<T> Add(string name, Func<T, CancellationToken, Task<T>> execute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(execute);
        _steps.Add(new PipelineStep<T>(name, execute));
        return this;
    }

    public async Task<T> RunAsync(T input, CancellationToken cancellationToken = default)
    {
        foreach (var step in _steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var activity = PipelineTelemetry.Source.StartActivity(step.Name, ActivityKind.Internal);
            activity?.SetTag("pipeline.step", step.Name);
            var started = Stopwatch.GetTimestamp();
            _observe?.Invoke(step.Name, null, null);
            try
            {
                var block = new TransformBlock<T, T>(value => step.Execute(value, cancellationToken),
                    new ExecutionDataflowBlockOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = 1 });
                await block.SendAsync(input, cancellationToken).ConfigureAwait(false);
                block.Complete();
                if (!await block.OutputAvailableAsync(cancellationToken).ConfigureAwait(false))
                    await block.Completion.ConfigureAwait(false);
                input = await block.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                await block.Completion.ConfigureAwait(false);
                _observe?.Invoke(step.Name, Stopwatch.GetElapsedTime(started), null);
            }
            catch (Exception exception)
            {
                activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
                _observe?.Invoke(step.Name, Stopwatch.GetElapsedTime(started), exception);
                throw;
            }
        }
        return input;
    }
}
