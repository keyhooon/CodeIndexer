// Fluent registration for the SQLite vector store.

using CodeVectorize.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeVectorize.Persistence.Sqlite;

/// <summary>Fluent registration helpers for <see cref="SqliteVectorStore"/>.</summary>
public static class VectorStoreBuilderExtensions
{
    /// <summary>
    /// Registers the SQLite vector store as the <see cref="IVectorStore"/> of the container.
    /// </summary>
    /// <param name="builder">Vector store builder returned by <c>AddVectorize</c>.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:Vectorize</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IVectorStoreBuilder AddSqlite(this IVectorStoreBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<VectorStoreOptions>(configuration.GetSection(VectorStoreOptions.SectionName));
        builder.Services.AddSqliteVectorStore();
        return builder;
    }
}
