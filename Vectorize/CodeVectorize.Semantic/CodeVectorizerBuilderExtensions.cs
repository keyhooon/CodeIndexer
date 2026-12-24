// Fluent registration for the Semantic Kernel code vectorizer.

using CodeVectorize.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel.Embeddings;

namespace CodeVectorize.Semantic;

/// <summary>Fluent registration helpers for <see cref="SemanticCodeVectorizer"/>.</summary>
public static class CodeVectorizerBuilderExtensions
{
    /// <summary>
    /// Registers <see cref="SemanticCodeVectorizer"/> as the <see cref="ICodeVectorizer"/> of the container.
    /// The host must also register an <c>ITextEmbeddingGenerationService</c>.
    /// </summary>
    /// <param name="builder">Code vectorizer builder returned by <c>AddCodeVectorizer</c>.</param>
    /// <param name="configuration">Configuration holding the <c>CodeVectorize</c> section.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ICodeVectorizerBuilder AddSemantic(this ICodeVectorizerBuilder builder, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        builder.Services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
        builder.Services.AddSemanticCodeVectorizer();
        return builder;
    }

    /// <summary>
    /// Registers <see cref="SemanticCodeVectorizer"/> together with a ready embedding service.
    /// </summary>
    /// <param name="builder">Code vectorizer builder returned by <c>AddCodeVectorizer</c>.</param>
    /// <param name="configuration">Configuration holding the <c>CodeVectorize</c> section.</param>
    /// <param name="embeddingGeneration">Embedding service to register as a singleton.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ICodeVectorizerBuilder AddSemantic(this ICodeVectorizerBuilder builder, IConfiguration configuration,
        ITextEmbeddingGenerationService embeddingGeneration)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(embeddingGeneration);
        builder.Services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
        builder.Services.AddSemanticCodeVectorizer(embeddingGeneration);
        return builder;
    }

    /// <summary>
    /// Registers <see cref="SemanticCodeVectorizer"/> together with a factory that creates the embedding service
    /// from the container.
    /// </summary>
    /// <param name="builder">Code vectorizer builder returned by <c>AddCodeVectorizer</c>.</param>
    /// <param name="configuration">Configuration holding the <c>CodeVectorize</c> section.</param>
    /// <param name="embeddingGenerationFactory">Factory creating the embedding service.</param>
    /// <returns>The same builder for chaining.</returns>
    public static ICodeVectorizerBuilder AddSemantic(this ICodeVectorizerBuilder builder, IConfiguration configuration,
        Func<IServiceProvider, ITextEmbeddingGenerationService> embeddingGenerationFactory)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(embeddingGenerationFactory);
        builder.Services.Configure<CodeVectorizeOptions>(configuration.GetSection(CodeVectorizeOptions.SectionName));
        builder.Services.AddSemanticCodeVectorizer(embeddingGenerationFactory);
        return builder;
    }
}
