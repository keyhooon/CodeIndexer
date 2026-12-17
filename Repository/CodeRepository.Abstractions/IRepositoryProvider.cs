// Entry point that turns a repository location into an open repository session.

namespace CodeRepository.Abstractions;

/// <summary>
/// Opens repositories for reading. Implementations decide how a location is interpreted,
/// for example as a directory to walk or as a git working tree or remote to clone.
/// </summary>
public interface IRepositoryProvider
{
    /// <summary>Identifier of the provider, matching one of the values in <see cref="RepositoryProviders"/>.</summary>
    string Provider { get; }

    /// <summary>
    /// Opens the repository described by <paramref name="location"/>.
    /// </summary>
    /// <param name="location">Location and optional revision to open.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An open repository session.</returns>
    Task<IRepository> OpenAsync(RepositoryLocation location, CancellationToken cancellationToken = default);
}
