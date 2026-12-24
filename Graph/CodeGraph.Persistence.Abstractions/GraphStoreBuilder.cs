// Fluent builder returned by the graph module store registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Persistence.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="GraphStoreRegistrationExtensions.AddGraph"/>. Store extensions
/// such as <c>AddSqlite</c> and <c>AddNeo4j</c> register the concrete store on it.
/// </summary>
public interface IGraphStoreBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class GraphStoreBuilder(IServiceCollection services, IConfiguration configuration) : IGraphStoreBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
