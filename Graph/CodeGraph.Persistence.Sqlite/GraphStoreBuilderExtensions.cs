// Fluent registration for the SQLite graph store.

using CodeGraph.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeGraph.Persistence.Sqlite;

/// <summary>Fluent registration helpers for <see cref="SqliteGraphStore"/>.</summary>
public static class GraphStoreBuilderExtensions
{
    /// <summary>
    /// Registers the SQLite graph store as the <see cref="IGraphStore"/> of the container.
    /// </summary>
    /// <param name="builder">Graph store builder returned by <c>AddGraph</c>.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:Graph</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static IGraphStoreBuilder AddSqlite(this IGraphStoreBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<GraphStoreOptions>(configuration.GetSection(GraphStoreOptions.SectionName));
        builder.Services.AddSqliteGraphStore();
        return builder;
    }
}
