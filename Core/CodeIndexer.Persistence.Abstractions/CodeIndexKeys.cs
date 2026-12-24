// Deterministic keys used to address stored code indexes.

using System.Security.Cryptography;
using System.Text;
using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Persistence.Abstractions;

/// <summary>
/// Creates the keys a store uses for repositories and indexes. Keys are derived from the repository descriptor,
/// so re-indexing the same repository state updates one stored snapshot instead of growing duplicates, and two
/// providers indexing the same location never collide.
/// </summary>
public static class CodeIndexKeys
{
    /// <summary>
    /// Creates the key of a stored code index from its repository state.
    /// </summary>
    /// <param name="repository">Repository the index was produced from.</param>
    /// <returns>Deterministic index key.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="repository"/> is <see langword="null"/>.</exception>
    public static string ForIndex(RepositoryDescriptor repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return Compute(repository.Provider, repository.Location, repository.Revision ?? string.Empty);
    }

    /// <summary>
    /// Creates the key of a repository from its descriptor, ignoring the revision.
    /// </summary>
    /// <param name="repository">Repository descriptor.</param>
    /// <returns>Deterministic repository key.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="repository"/> is <see langword="null"/>.</exception>
    public static string ForRepository(RepositoryDescriptor repository)
    {
        ArgumentNullException.ThrowIfNull(repository);
        return Compute(repository.Provider, repository.Location);
    }

    private static string Compute(params string[] parts)
    {
        // A truncated SHA256 keeps keys short enough for file backed stores while staying collision resistant in
        // practice for the number of repositories and revisions an indexing host sees.
        var payload = string.Join('|', parts);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }
}
