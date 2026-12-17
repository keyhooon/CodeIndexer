// Domain model for the revision a snapshot was captured from.

namespace CodeRepository.Domain;

/// <summary>
/// Revision a snapshot was captured from. <see cref="Value"/> always holds the resolved object id when the
/// provider can resolve one, so a working tree snapshot can still report the commit it is based on.
/// </summary>
/// <param name="Value">Resolved object id, or <see cref="string.Empty"/> when nothing could be resolved.</param>
/// <param name="Kind">Kind of the revision.</param>
public sealed record RepositoryRevision(string Value, RepositoryRevisionKind Kind)
{
    /// <summary>
    /// Revision used when the uncommitted state of a working tree is indexed.
    /// </summary>
    public static RepositoryRevision WorkingTree { get; } = new(string.Empty, RepositoryRevisionKind.WorkingTree);

    /// <summary>
    /// Creates a working tree revision that still reports the commit the tree is based on.
    /// </summary>
    /// <param name="commitId">Resolved commit id, or <see langword="null"/> when the repository has no commits.</param>
    /// <returns>The working tree revision.</returns>
    public static RepositoryRevision ForWorkingTree(string? commitId) =>
        new(commitId ?? string.Empty, RepositoryRevisionKind.WorkingTree);

    /// <summary>
    /// Indicates whether the snapshot represents uncommitted working tree content.
    /// </summary>
    public bool IsWorkingTree => Kind == RepositoryRevisionKind.WorkingTree;

    /// <summary>
    /// Formats the revision for logs and reporting, keeping the working tree state explicit.
    /// </summary>
    /// <returns>Human readable revision.</returns>
    public override string ToString() => Kind switch
    {
        RepositoryRevisionKind.WorkingTree when Value.Length == 0 => "working tree",
        RepositoryRevisionKind.WorkingTree => $"working tree based on {Value}",
        _ when Value.Length == 0 => Kind.ToString().ToLowerInvariant(),
        _ => $"{Value} ({Kind.ToString().ToLowerInvariant()})"
    };
}
