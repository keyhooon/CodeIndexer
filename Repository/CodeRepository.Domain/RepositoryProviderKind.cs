// Domain classification of the repository technologies the solution can read.

namespace CodeRepository.Domain;

/// <summary>
/// Technology that produced a repository snapshot. Configuration strings and provider identifiers stay in the
/// contract layer, which maps them to this enum so the domain model never carries configuration vocabulary.
/// </summary>
public enum RepositoryProviderKind
{
    /// <summary>Repository read from a directory tree without version control metadata.</summary>
    FileSystem,

    /// <summary>Repository read through git.</summary>
    Git
}
