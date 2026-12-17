// File system implementation of the repository contract: lists the files of a working directory.
// Content is read from disk on demand, and the provider is intentionally revision agnostic.

using CodeRepository.Abstractions;
using CodeRepository.Domain;
using Microsoft.Extensions.Options;

namespace CodeRepository.FileSystem;

/// <summary>
/// Repository provider that walks a directory tree. It covers repositories that are not tracked by git and
/// stays cheap on large trees because listing only enumerates metadata.
/// </summary>
/// <param name="options">Options controlling the excluded directory names.</param>
public sealed class FileSystemRepositoryProvider(IOptions<RepositoryOptions> options) : IRepositoryProvider
{
    /// <inheritdoc />
    public string Provider => RepositoryProviders.FileSystem;

    /// <summary>
    /// Walks <see cref="RepositoryLocation.Location"/> and returns a session over every file it finds.
    /// </summary>
    /// <param name="location">
    /// Directory to walk. The revision is ignored because a working directory has no revision semantics.
    /// </param>
    /// <param name="cancellationToken">Cancellation token observed while walking.</param>
    /// <returns>An open repository session.</returns>
    /// <exception cref="DirectoryNotFoundException">Thrown when the directory does not exist.</exception>
    public Task<IRepository> OpenAsync(RepositoryLocation location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentException.ThrowIfNullOrWhiteSpace(location.Location);

        var root = Path.GetFullPath(location.Location);
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Repository directory does not exist: {root}");

        // Exclusions are matched by directory name so generated or tool specific folders stay out of the
        // index regardless of where they appear in the tree.
        var excluded = new HashSet<string>(options.Value.ExcludedDirectories ?? [], StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        var paths = new List<string>();
        pending.Push(root);

        // An iterative walk is used instead of recursion: repository trees can be deep enough to overflow the stack.
        while (pending.TryPop(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            paths.AddRange(Directory.EnumerateFiles(directory));

            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                if (excluded.Contains(Path.GetFileName(child)))
                    continue;

                // Symbolic links are skipped so a link pointing back to an ancestor cannot create a cycle.
                if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                    continue;
                pending.Push(child);
            }
        }

        // Ordinal ordering keeps the index deterministic across machines and stable when diffing two runs.
        var files = paths
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => ToFileEntry(root, path))
            .ToArray();

        var identity = new RepositoryIdentity(Path.GetFileName(root), root, RepositoryProviderKind.FileSystem);
        var snapshot = new RepositorySnapshot(identity, RepositoryRevision.WorkingTree, files, DateTimeOffset.UtcNow);

        return Task.FromResult<IRepository>(new FileSystemRepository(root, snapshot));
    }

    /// <summary>
    /// Builds the domain entry for a directory entry, keeping the repository relative path portable.
    /// </summary>
    /// <param name="root">Repository root used to compute the relative path.</param>
    /// <param name="path">Absolute path of the file.</param>
    /// <returns>The domain file entry.</returns>
    private static RepositoryFileEntry ToFileEntry(string root, string path)
    {
        var relativePath = Path.GetRelativePath(root, path).Replace('\\', '/');
        return new RepositoryFileEntry(relativePath, CodeLanguages.Detect(relativePath), TryGetSizeInBytes(path));
    }

    /// <summary>
    /// Reads the size of a file, tolerating files that disappeared or cannot be inspected.
    /// </summary>
    /// <param name="path">Absolute path of the file.</param>
    /// <returns>Size in bytes, or <see langword="null"/> when it could not be determined.</returns>
    private static long? TryGetSizeInBytes(string path)
    {
        try
        {
            // The stat is best effort: a file can disappear or be locked between enumeration and inspection.
            return new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Session over the files of a directory tree, reading content from disk.
    /// </summary>
    /// <param name="rootPath">Absolute path of the repository root.</param>
    /// <param name="snapshot">Domain description of the repository that was opened.</param>
    private sealed class FileSystemRepository(string rootPath, RepositorySnapshot snapshot) : IRepository
    {
        /// <inheritdoc />
        public RepositorySnapshot Snapshot => snapshot;

        /// <inheritdoc />
        public Task<string> ReadFileAsync(RepositoryFileEntry file, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(file);

            // Relative paths use forward slashes for portability; Path.Combine normalizes them per platform.
            return File.ReadAllTextAsync(Path.Combine(rootPath, file.RelativePath), cancellationToken);
        }
    }
}
