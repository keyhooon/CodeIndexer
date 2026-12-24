// Fluent registration entry point for the block layer.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Blocks.Abstractions;

/// <summary>Registers the block layer facades.</summary>
public static class BlocksRegistrationExtensions
{
    /// <summary>
    /// Starts configuring the block layer and returns a builder whose module extensions (for example
    /// <c>AddRepository</c> and <c>AddGraph</c>) register the concrete block facades. The underlying module
    /// services are registered separately by each module's own registration entry point.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="configuration">Configuration the block layer is registered with.</param>
    /// <returns>A builder used to select which module blocks are registered.</returns>
    public static IBlocksBuilder AddBlocks(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        return new BlocksBuilder(services, configuration);
    }
}
