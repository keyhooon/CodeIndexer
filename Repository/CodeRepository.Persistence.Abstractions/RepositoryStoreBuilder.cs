// Fluent builder returned by the repository module store registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="RepositoryStoreRegistrationExtensions.AddRepositoryStore"/>.
/// Store extensions such as <c>AddSqlite</c> register the concrete store on it.
/// </summary>
public interface IRepositoryStoreBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class RepositoryStoreBuilder(IServiceCollection services, IConfiguration configuration) : IRepositoryStoreBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
