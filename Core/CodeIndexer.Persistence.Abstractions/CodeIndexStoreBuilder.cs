// Fluent builder returned by the core module store registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="CodeIndexStoreRegistrationExtensions.AddCodeIndexStore"/>.
/// Store extensions such as <c>AddMongo</c> and <c>AddSqlite</c> register the concrete store on it.
/// </summary>
public interface ICodeIndexStoreBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class CodeIndexStoreBuilder(IServiceCollection services, IConfiguration configuration) : ICodeIndexStoreBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
