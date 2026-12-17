// Opened repository session returned by a provider.

using CodeRepository.Domain;

namespace CodeRepository.Abstractions;

/// <summary>
/// An opened repository. The provider lists files once and the session serves their content on demand,
/// so large repositories are not read into memory up front and revision aware providers can resolve
/// content lazily.
/// </summary>
public interface IRepository
{
    /// <summary>
    /// Domain description of the repository state that was opened: identity, revision and file inventory.
    /// </summary>
    RepositorySnapshot Snapshot { get; }

    /// <summary>
    /// Reads the content of a listed file.
    /// </summary>
    /// <param name="file">File previously returned by <see cref="RepositorySnapshot.Files"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>File content decoded as text.</returns>
    Task<string> ReadFileAsync(RepositoryFileEntry file, CancellationToken cancellationToken = default);
}
