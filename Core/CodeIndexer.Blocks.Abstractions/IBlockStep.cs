// Step contract used by BlockPipeline to chain blocks over a shared context.

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// A step that transforms the shared <see cref="BlockContext"/>. Module block facades implement this so they can be
/// chained directly in a <see cref="BlockPipeline"/>.
/// </summary>
public interface IBlockStep
{
    /// <summary>Stable name of the step, used for logging and telemetry.</summary>
    string Name { get; }

    /// <summary>
    /// Runs the step against <paramref name="context"/>, reading what it needs and writing its result back.
    /// </summary>
    /// <param name="context">Shared state for the run.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The same context, updated with the step's result.</returns>
    Task<BlockContext> ExecuteAsync(BlockContext context, CancellationToken cancellationToken = default);
}
