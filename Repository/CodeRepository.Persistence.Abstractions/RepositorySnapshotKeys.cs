// Deterministic keys used to address stored repository snapshots.

using System.Security.Cryptography;
using System.Text;
using CodeRepository.Domain;

namespace CodeRepository.Persistence.Abstractions;

/// <summary>
/// Creates the keys a repository store uses. Keys are derived from the identity and the revision captured in the
/// snapshot, so re-opening the same repository state replaces one stored snapshot instead of growing duplicates,
/// and the same repository reached through two locations never collides.
/// </summary>
public static class RepositorySnapshotKeys
{
    /// <summary>
    /// Creates the key of a repository from its identity, ignoring the revision.
    /// </summary>
    /// <param name="identity">Identity of the repository.</param>
    /// <returns>Deterministic repository key.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="identity"/> is <see langword="null"/>.</exception>
    public static string ForRepository(RepositoryIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        return Compute(identity.Provider.ToString(), identity.Location);
    }

    /// <summary>
    /// Creates the key of a snapshot from the repository identity and the captured revision.
    /// </summary>
    /// <param name="identity">Identity of the repository.</param>
    /// <param name="revision">Revision the snapshot was captured from.</param>
    /// <returns>Deterministic snapshot key.</returns>
    /// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
    public static string ForSnapshot(RepositoryIdentity identity, RepositoryRevision revision)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(revision);
        return Compute(identity.Provider.ToString(), identity.Location, revision.Kind.ToString(), revision.Value);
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
