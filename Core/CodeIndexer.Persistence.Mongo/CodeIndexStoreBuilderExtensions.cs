// Fluent registration for the MongoDB core module stores.

using CodeIndexer.Persistence.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CodeIndexer.Persistence.Mongo;

/// <summary>Fluent registration helpers for the MongoDB core module stores.</summary>
public static class CodeIndexStoreBuilderExtensions
{
    /// <summary>
    /// Registers the MongoDB code index and semantic index stores as the core module stores of the container.
    /// </summary>
    /// <param name="builder">Core store builder returned by <c>AddCodeIndexStore</c>.</param>
    /// <param name="configuration">Configuration holding the <c>Persistence:CodeIndex</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ICodeIndexStoreBuilder AddMongo(this ICodeIndexStoreBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<CodeIndexStoreOptions>(configuration.GetSection(CodeIndexStoreOptions.SectionName));
        builder.Services.AddMongoCodeIndexStore();
        builder.Services.AddMongoSemanticIndexStore();
        return builder;
    }
}
