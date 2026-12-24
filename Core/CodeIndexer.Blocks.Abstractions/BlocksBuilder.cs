// Fluent builder returned by the block layer registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="BlocksRegistrationExtensions.AddBlocks"/>. Module extensions such as
/// <c>AddRepository</c> and <c>AddGraph</c> register the concrete block facade on it.
/// </summary>
public interface IBlocksBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the block layer was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class BlocksBuilder(IServiceCollection services, IConfiguration configuration) : IBlocksBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
