// Configuration contract shared by every repository provider.

namespace CodeRepository.Abstractions;

/// <summary>
/// Options bound from the <c>Repository</c> configuration section. Providers read only the values that apply
/// to them: the file system provider uses exclusions, while the git provider additionally uses cloning,
/// revision and untracked file settings.
/// </summary>
public sealed class RepositoryOptions
{
    /// <summary>Configuration section name that binds this type.</summary>
    public const string SectionName = "Repository";

    /// <summary>Provider identifier to use, matching a value in <see cref="RepositoryProviders"/>.</summary>
    public string Provider { get; set; } = RepositoryProviders.FileSystem;

    /// <summary>Repository location: a local path for both providers, or a cloneable remote reference for git.</summary>
    public string Location { get; set; } = ".";

    /// <summary>Optional revision to pin. When omitted, providers index the current state of the repository.</summary>
    public string? Revision { get; set; }

    /// <summary>
    /// Directory used for clones of remote repositories, resolved relative to the process working directory.
    /// </summary>
    public string CloneDirectory { get; set; } = "repositories";

    /// <summary>
    /// Directory names that the file system provider skips at any depth. Matching is case insensitive.
    /// </summary>
    public string[] ExcludedDirectories { get; set; } = [".git", ".vs", "bin", "obj", "_ReSharper.Caches"];

    /// <summary>
    /// When enabled, the git provider also lists untracked files. The setting has no effect on a pinned revision,
    /// because such a revision only contains tracked content.
    /// </summary>
    public bool IncludeUntrackedFiles { get; set; }
}
