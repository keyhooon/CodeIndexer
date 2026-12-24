// Unit-of-work contracts shared by every module block.

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Marker for a unit of work in the block layer.</summary>
public interface IWorkBlock
{
    /// <summary>Stable name of the block, used for logging and telemetry.</summary>
    string Name { get; }
}

/// <summary>
/// A block that transforms an input into an output. Blocks are facades over a module's existing contracts, so a
/// consumer can run one unit of work without wiring the module's services itself.
/// </summary>
/// <typeparam name="TInput">Input the block accepts.</typeparam>
/// <typeparam name="TOutput">Output the block produces.</typeparam>
public interface IWorkBlock<TInput, TOutput> : IWorkBlock
{
    /// <summary>Runs the block against <paramref name="input"/>.</summary>
    /// <param name="input">Input for this unit of work.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The output produced by the block.</returns>
    Task<TOutput> ExecuteAsync(TInput input, CancellationToken cancellationToken = default);
}
