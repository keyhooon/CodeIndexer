using System.Net.Http.Json;
using CodeIndexer.Semantic.Domain;
using CodeVectorize.Abstractions;
using CodeVectorize.Domain;
using Microsoft.Extensions.Options;

namespace CodeVectorize.Semantic;

/// <summary>Creates semantic document and query embeddings through Ollama's HTTP API.</summary>
public sealed class OllamaSemanticVectorizer(HttpClient client, IOptions<CodeVectorizeOptions> options) : ISemanticVectorizer
{
    /// <inheritdoc />
    public async Task<VectorizeResult> VectorizeAsync(SemanticIndex index, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(index);
        var documents = index.Files.SelectMany(file => file.Entities.Select(entity =>
                (Id: "semantic:" + entity.Id, entity.Name, Path: file.RelativePath, Text: SemanticDocumentBuilder.ForEntity(entity))))
            .Concat((index.Groups ?? []).Select(group =>
                (Id: "semantic-group:" + group.Id, group.Name, Path: string.Empty, Text: SemanticDocumentBuilder.ForGroup(group))))
            .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        if (documents.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count() != documents.Length)
            throw new ArgumentException("Semantic document identifiers must be unique within each domain.", nameof(index));
        var settings = options.Value;
        if (settings.MaxEntities is > 0)
            documents = documents.Take(settings.MaxEntities.Value).ToArray();
        var vectors = new List<CodeVector>();
        foreach (var batch in documents.Chunk(Math.Max(1, settings.BatchSize)))
        {
            var embeddings = await EmbedAsync(batch.Select(item => Limit(item.Text, settings.MaxInputCharacters)).ToArray(), cancellationToken).ConfigureAwait(false);
            for (var position = 0; position < batch.Length; position++)
                vectors.Add(new CodeVector(batch[position].Id, batch[position].Name, batch[position].Path, embeddings[position], settings.Model));
        }
        return new VectorizeResult(index.Repository, settings.Model, vectors, index.CreatedAtUtc);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<float>> EmbedQueryAsync(string query, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        var embeddings = await EmbedAsync([Limit(query, options.Value.MaxInputCharacters)], cancellationToken).ConfigureAwait(false);
        return embeddings[0];
    }

    private async Task<float[][]> EmbedAsync(string[] input, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        ArgumentException.ThrowIfNullOrWhiteSpace(settings.Model);
        if (!Uri.TryCreate(settings.OllamaEndpoint, UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("OllamaEndpoint must be an absolute HTTP or HTTPS URL.");
        var uri = new Uri(endpoint.AbsoluteUri.TrimEnd('/') + "/api/embed");
        using var response = await client.PostAsJsonAsync(uri, new { model = settings.Model, input, truncate = false }, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result?.Embeddings is null || result.Embeddings.Length != input.Length ||
            result.Embeddings.Any(vector => vector is null || vector.Length == 0 || vector.Any(value => !float.IsFinite(value))) ||
            result.Embeddings.Any(vector => vector.Length != result.Embeddings[0].Length))
            throw new InvalidDataException("Ollama returned invalid embeddings.");
        return result.Embeddings;
    }

    private static string Limit(string text, int maximum) => maximum > 0 && text.Length > maximum ? text[..maximum] : text;
    private sealed record EmbeddingResponse(float[][] Embeddings);
}
