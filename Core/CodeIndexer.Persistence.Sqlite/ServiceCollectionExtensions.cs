// Dependency injection entry point for the SQLite code index store.

using CodeIndexer.Persistence.Abstractions;
using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Persistence.Sqlite;

/// <summary>
/// Registration helpers for <see cref="SqliteCodeIndexStore"/>.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SQLite store as the <see cref="ICodeIndexStore"/> of the container.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSqliteCodeIndexStore(this IServiceCollection services)
    {
        services.AddOptions<CodeIndexStoreOptions>();

        // The store keeps its schema flag and connection factory, so one instance serves the whole process.
        services.AddSingleton<ICodeIndexStore, SqliteCodeIndexStore>();
        services.AddSingleton<IIndexStore<CodeIndex, StoredCodeIndex, StoredCodeIndexSummary>>(
            provider => provider.GetRequiredService<ICodeIndexStore>());
        return services;
    }

    /// <summary>Registers the SQLite semantic index store.</summary>
    public static IServiceCollection AddSqliteSemanticIndexStore(this IServiceCollection services)
    {
        services.AddOptions<CodeIndexStoreOptions>();
        services.AddSingleton<ISemanticIndexStore, SqliteSemanticIndexStore>();
        services.AddSingleton<IIndexStore<SemanticIndex, StoredSemanticIndex, StoredSemanticIndexSummary>>(
            provider => provider.GetRequiredService<ISemanticIndexStore>());
        return services;
    }
}
