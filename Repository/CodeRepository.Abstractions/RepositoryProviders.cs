// Canonical provider identifiers used in configuration and dependency injection.

using CodeRepository.Domain;

namespace CodeRepository.Abstractions;

/// <summary>
/// Provider identifiers shared by configuration and hosting code so that a provider name is never
/// duplicated as a string literal. Compare values case insensitively when binding configuration.
/// </summary>
public static class RepositoryProviders
{
    /// <summary>Walks a working directory on disk.</summary>
    public const string FileSystem = "filesystem";

    /// <summary>Reads a git repository through the git executable.</summary>
    public const string Git = "git";

    /// <summary>
    /// Parses a configured provider name into its domain kind.
    /// </summary>
    /// <param name="provider">Configured provider name, compared case insensitively.</param>
    /// <param name="kind">Parsed domain kind when the name is recognized.</param>
    /// <returns><see langword="true"/> when the name maps to a known provider.</returns>
    public static bool TryParseKind(string? provider, out RepositoryProviderKind kind)
    {
        switch (provider?.ToLowerInvariant())
        {
            case FileSystem:
                kind = RepositoryProviderKind.FileSystem;
                return true;
            case Git:
                kind = RepositoryProviderKind.Git;
                return true;
            default:
                kind = RepositoryProviderKind.FileSystem;
                return false;
        }
    }

    /// <summary>
    /// Formats a domain kind back into the configuration name, for example when an index descriptor is built.
    /// </summary>
    /// <param name="kind">Domain kind to format.</param>
    /// <returns>Provider name used in configuration.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for unknown kinds.</exception>
    public static string ToName(RepositoryProviderKind kind) => kind switch
    {
        RepositoryProviderKind.FileSystem => FileSystem,
        RepositoryProviderKind.Git => Git,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported repository provider kind.")
    };
}
