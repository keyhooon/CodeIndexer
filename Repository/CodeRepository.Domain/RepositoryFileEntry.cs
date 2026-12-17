// Domain model for a file that belongs to a repository.

namespace CodeRepository.Domain;

/// <summary>
/// A file that belongs to a repository, carrying only metadata. Content is read through the provider that
/// produced the snapshot, so listing stays cheap and snapshots stay small.
/// </summary>
/// <param name="RelativePath">Repository relative path using forward slashes, regardless of operating system.</param>
/// <param name="Language">Detected language identifier, typically produced by the code domain layer.</param>
/// <param name="SizeInBytes">
/// Size of the content when the provider can report it, for example from a directory entry or a git object.
/// </param>
public sealed record RepositoryFileEntry(string RelativePath, string Language, long? SizeInBytes = null);
