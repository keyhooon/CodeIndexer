// Fluent registration for the SQLite repository store.

using CodeRepository.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeRepository.Persistence.Sqlite;

/// <summary>Fluent registration helpers for <see cref="SqliteRepositoryStore"/>.</summary>
public static class RepositoryStoreBuilderExtensions
{
    /// <summary>
    /// Registers the SQLite repository store as the <see cref="IRepositoryStore"/> of the container.
    /// </summary>
    /// <param name="builder">Repository store builder returned by <c>AddRepositoryStore</c>.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:Repository</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IRepositoryStoreBuilder AddSqlite(this IRepositoryStoreBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<RepositoryStoreOptions>(configuration.GetSection(RepositoryStoreOptions.SectionName));
        builder.Services.AddSqliteRepositoryStore();
        return builder;
    }
}
