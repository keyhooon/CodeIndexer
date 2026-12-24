using CodeIndexer.Syntax.Domain;

namespace CodeIndexing.Agent;

/// <summary>Provides read-only search over a compatible prior semantic graph and its vectors.</summary>
public interface ISemanticContextSearch
{
    /// <summary>Searches prior semantic data for the supplied syntax snapshot.</summary>
    Task<string> SearchAsync(CodeIndex syntaxIndex, string sourceContentFingerprint, string query, CancellationToken cancellationToken);
}
