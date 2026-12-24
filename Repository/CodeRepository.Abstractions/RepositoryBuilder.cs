// Fluent builder returned by the repository module registration entry point.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Abstractions;

/// <summary>
/// Fluent builder returned by <see cref="RepositoryRegistrationExtensions.AddRepository"/>. Provider
/// extensions such as <c>AddGit</c> and <c>AddFileSystem</c> register the concrete provider on it.
/// </summary>
public interface IRepositoryBuilder
{
    /// <summary>Service collection being configured.</summary>
    IServiceCollection Services { get; }

    /// <summary>Configuration the module was registered with.</summary>
    IConfiguration Configuration { get; }
}

internal sealed class RepositoryBuilder(IServiceCollection services, IConfiguration configuration) : IRepositoryBuilder
{
    public IServiceCollection Services { get; } = services;
    public IConfiguration Configuration { get; } = configuration;
}
