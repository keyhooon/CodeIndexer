// Fluent registration for the git repository provider.

using CodeRepository.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Git;

/// <summary>Fluent registration helpers for <see cref="GitRepositoryProvider"/>.</summary>
public static class RepositoryBuilderExtensions
{
    /// <summary>
    /// Registers the git provider as the <see cref="IRepositoryProvider"/> of the container.
    /// </summary>
    /// <param name="builder">Repository builder returned by <c>AddRepository</c>.</param>
    /// <param name="configuration">Configuration holding the <c>Repository</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IRepositoryBuilder AddGit(this IRepositoryBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<RepositoryOptions>(configuration.GetSection(RepositoryOptions.SectionName));
        builder.Services.AddGitRepositoryProvider();
        return builder;
    }
}
