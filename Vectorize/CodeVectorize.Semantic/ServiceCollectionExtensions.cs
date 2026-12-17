// Dependency injection entry point for the Semantic Kernel vectorizer.

using CodeVectorize.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.Embeddings;

namespace CodeVectorize.Semantic;

/// <summary>
/// Registration helpers for <see cref="SemanticCodeVectorizer"/>. The host supplies the embedding service,
/// because credentials and endpoints must not be baked into the indexing library.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the vectorizer and its options. The host must register an
    /// <see cref="ITextEmbeddingGenerationService"/> as well, for example through a Semantic Kernel connector.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSemanticCodeVectorizer(this IServiceCollection services)
    {
        services.AddOptions<CodeVectorizeOptions>();
        services.AddSingleton<ICodeVectorizer, SemanticCodeVectorizer>();
        return services;
    }

    /// <summary>
    /// Registers the vectorizer together with a ready embedding service.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="embeddingGeneration">Embedding service to register as a singleton.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSemanticCodeVectorizer(this IServiceCollection services,
        ITextEmbeddingGenerationService embeddingGeneration)
    {
        ArgumentNullException.ThrowIfNull(embeddingGeneration);
        services.AddSingleton(embeddingGeneration);
        return services.AddSemanticCodeVectorizer();
    }

    /// <summary>
    /// Registers the vectorizer together with a factory that creates the embedding service from the container.
    /// This overload is useful when the service depends on configuration resolved at build time.
    /// </summary>
    /// <param name="services">Service collection to configure.</param>
    /// <param name="embeddingGenerationFactory">Factory creating the embedding service.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddSemanticCodeVectorizer(this IServiceCollection services,
        Func<IServiceProvider, ITextEmbeddingGenerationService> embeddingGenerationFactory)
    {
        ArgumentNullException.ThrowIfNull(embeddingGenerationFactory);
        // The factory is registered instead of an instance so the embedding service is created lazily,
        // which keeps the container buildable when vectorization is disabled.
        services.AddSingleton(embeddingGenerationFactory);
        return services.AddSemanticCodeVectorizer();
    }
}
