// Fluent builder returned by the vectorization module store registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Persistence.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="VectorStoreRegistrationExtensions.AddVectorize"/>. Store extensions
/// such as <c>AddSqlite</c> and <c>AddQdrant</c> register the concrete store on it.
/// </summary>
public interface IVectorStoreBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class VectorStoreBuilder(IServiceCollection services, IConfiguration configuration) : IVectorStoreBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
