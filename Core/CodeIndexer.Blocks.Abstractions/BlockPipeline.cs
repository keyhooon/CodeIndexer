// Small pipeline that runs block steps in order over one shared context.

using System.Diagnostics;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// Runs block steps in order, passing one <see cref="BlockContext"/> through them. A consumer adds the steps it
/// needs (for example repository, indexing, graph and vectorization) and calls <see cref="RunAsync"/> once to run
/// the whole flow.
/// </summary>
public sealed class BlockPipeline
{
    private readonly List<IBlockStep> _steps = [];
    private readonly Action<string, TimeSpan?, Exception?>? _observe;

    /// <summary>Creates a pipeline with an optional observer called after each step.</summary>
    /// <param name="observe">Callback receiving the step name, elapsed time and failure, when any.</param>
    public BlockPipeline(Action<string, TimeSpan?, Exception?>? observe = null) => _observe = observe;

    /// <summary>Steps added to the pipeline, in execution order.</summary>
    public IReadOnlyList<IBlockStep> Steps => _steps;

    /// <summary>Appends a block step to the pipeline.</summary>
    /// <param name="step">Step to run.</param>
    /// <returns>The same pipeline, for chaining.</returns>
    public BlockPipeline Add(IBlockStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        _steps.Add(step);
        return this;
    }

    /// <summary>Appends a named delegate step to the pipeline.</summary>
    /// <param name="name">Stable name of the step.</param>
    /// <param name="execute">Work to run against the shared context.</param>
    /// <returns>The same pipeline, for chaining.</returns>
    public BlockPipeline Add(string name, Func<BlockContext, CancellationToken, Task<BlockContext>> execute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(execute);
        _steps.Add(new DelegateBlockStep(name, execute));
        return this;
    }

    /// <summary>Runs every step in order, passing the context from one step to the next.</summary>
    /// <param name="context">Initial context for the run.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The context after the last step.</returns>
    public async Task<BlockContext> RunAsync(BlockContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        foreach (var step in _steps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _observe?.Invoke(step.Name, null, null);
            var started = Stopwatch.GetTimestamp();
            try
            {
                context = await step.ExecuteAsync(context, cancellationToken).ConfigureAwait(false);
                _observe?.Invoke(step.Name, Stopwatch.GetElapsedTime(started), null);
            }
            catch (Exception exception)
            {
                _observe?.Invoke(step.Name, Stopwatch.GetElapsedTime(started), exception);
                throw;
            }
        }
        return context;
    }

    private sealed class DelegateBlockStep(string name, Func<BlockContext, CancellationToken, Task<BlockContext>> execute)
        : IBlockStep
    {
        public string Name { get; } = name;

        public Task<BlockContext> ExecuteAsync(BlockContext context, CancellationToken cancellationToken = default) =>
            execute(context, cancellationToken);
    }
}
