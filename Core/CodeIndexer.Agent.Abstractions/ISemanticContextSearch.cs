using CodeIndexer.Semantic.Domain;
using CodeIndexer.Syntax.Domain;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>Provides read-only search over a compatible prior semantic graph and its vectors.</summary>
public interface ISemanticContextSearch
{
    /// <summary>Searches prior semantic data for the supplied syntax snapshot.</summary>
    Task<string> SearchAsync(CodeIndex syntaxIndex, string sourceContentFingerprint, string query, CancellationToken cancellationToken);

    /// <summary>
    /// Loads the stored semantic index when it matches the supplied syntax snapshot and source content, so an agent
    /// can project one combined graph of syntax and semantic nodes. Returns <see langword="null"/> when no compatible
    /// prior semantic index exists.
    /// </summary>
    Task<SemanticIndex?> LoadCompatibleAsync(CodeIndex syntaxIndex, string sourceContentFingerprint, CancellationToken cancellationToken);
}
