// Domain classification of the state a repository snapshot was captured from.

namespace CodeRepository.Domain;

/// <summary>
/// Kind of revision a snapshot represents.
/// </summary>
public enum RepositoryRevisionKind
{
    /// <summary>Uncommitted state of a working tree, optionally with the commit it is based on.</summary>
    WorkingTree,

    /// <summary>Immutable commit identified by its object id.</summary>
    Commit,

    /// <summary>Named branch, local or remote.</summary>
    Branch,

    /// <summary>Tagged commit.</summary>
    Tag,

    /// <summary>Provider could not classify the requested reference.</summary>
    Unknown
}
