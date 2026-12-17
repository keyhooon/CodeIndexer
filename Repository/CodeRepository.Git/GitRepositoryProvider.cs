// Git implementation of the repository contract.
// Opens a local repository or clones a remote one, lists tracked (optionally untracked) files and reads
// content from the working tree or from a pinned revision through the git executable.

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using CodeRepository.Abstractions;
using CodeRepository.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodeRepository.Git;

/// <summary>
/// Repository provider backed by the git executable. A location is either a path to an existing repository
/// or a cloneable remote reference; a revision selects a snapshot, and without one the working tree is indexed.
/// </summary>
/// <param name="options">Options controlling cloning, revision and untracked file handling.</param>
/// <param name="logger">Logger used to trace clone, fetch and revision resolution decisions.</param>
public sealed class GitRepositoryProvider(IOptions<RepositoryOptions> options, ILogger<GitRepositoryProvider> logger)
    : IRepositoryProvider
{
    // The executable is used instead of a managed library so credentials, hooks and repository formats behave
    // exactly like a developer's git installation. It also keeps the dependency surface of the solution small.
    private const string GitExecutable = "git";

    /// <inheritdoc />
    public string Provider => RepositoryProviders.Git;

    /// <summary>
    /// Opens the repository described by <paramref name="location"/>.
    /// </summary>
    /// <param name="location">Local path or remote reference, plus an optional revision to pin.</param>
    /// <param name="cancellationToken">Cancellation token forwarded to every git invocation.</param>
    /// <returns>An open repository session.</returns>
    /// <exception cref="GitCommandException">
    /// Thrown when the location is not a git repository, when the requested revision cannot be resolved,
    /// or when git is not installed.
    /// </exception>
    public async Task<IRepository> OpenAsync(RepositoryLocation location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentException.ThrowIfNullOrWhiteSpace(location.Location);

        var localPath = await ResolveLocalPathAsync(location.Location, cancellationToken).ConfigureAwait(false);

        // rev-parse --show-toplevel normalizes a path inside the repository into its root, so callers can point
        // at any directory of the working tree.
        var root = (await RunAsync(localPath, cancellationToken, "rev-parse", "--show-toplevel").ConfigureAwait(false))
            .Trim();
        if (root.Length == 0)
            throw new GitCommandException($"Not a git repository: {localPath}");

        // A pinned revision means the caller wants a reproducible snapshot; otherwise the working tree is indexed.
        var pinnedRevision = await ResolvePinnedRevisionAsync(root, location.Revision, cancellationToken)
            .ConfigureAwait(false);
        var revision = await ResolveRevisionAsync(root, location.Revision, pinnedRevision, cancellationToken)
            .ConfigureAwait(false);
        var defaultBranch = await TryResolveDefaultBranchAsync(root, cancellationToken).ConfigureAwait(false);

        var files = pinnedRevision is not null
            ? await ListRevisionFilesAsync(root, pinnedRevision, cancellationToken).ConfigureAwait(false)
            : await ListWorkingTreeFilesAsync(root, cancellationToken).ConfigureAwait(false);

        var identity = new RepositoryIdentity(Path.GetFileName(root), root, RepositoryProviderKind.Git, defaultBranch);
        var snapshot = new RepositorySnapshot(identity, revision, files, DateTimeOffset.UtcNow);

        logger.LogInformation("Opened git repository {RootPath} at {Revision} with {FileCount} files", root, revision,
            files.Count);
        return new GitRepository(root, snapshot, pinnedRevision);
    }

    /// <summary>
    /// Resolves a local path for the requested location, cloning a remote reference when necessary.
    /// </summary>
    /// <param name="location">Local path or remote reference.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Path of the local repository to open.</returns>
    private async Task<string> ResolveLocalPathAsync(string location, CancellationToken cancellationToken)
    {
        if (!IsRemote(location))
            return location;

        // Clones are cached per repository name so repeated runs fetch instead of cloning the whole history again.
        var cloneDirectory = Path.GetFullPath(options.Value.CloneDirectory);
        var target = Path.Combine(cloneDirectory, SanitizeRepositoryName(location));

        if (Directory.Exists(Path.Combine(target, ".git")))
        {
            logger.LogInformation("Fetching existing clone at {TargetPath}", target);
            await RunAsync(target, cancellationToken, "fetch", "--prune", "origin").ConfigureAwait(false);
        }
        else
        {
            Directory.CreateDirectory(cloneDirectory);
            logger.LogInformation("Cloning {Location} into {TargetPath}", location, target);
            await RunAsync(cloneDirectory, cancellationToken, "clone", location, target).ConfigureAwait(false);
        }

        return target;
    }

    /// <summary>
    /// Resolves the requested revision into an object id.
    /// </summary>
    /// <param name="root">Repository root.</param>
    /// <param name="revision">Revision requested by the caller, possibly blank.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Resolved object id, or <see langword="null"/> when no revision was requested.</returns>
    private static async Task<string?> ResolvePinnedRevisionAsync(string root, string? revision,
        CancellationToken cancellationToken)
    {
        // Configuration frequently binds nullable values to empty strings, so blank input means "no revision".
        if (string.IsNullOrWhiteSpace(revision))
            return null;

        // rev-parse fails for an unknown revision; that failure is surfaced instead of silently indexing HEAD.
        return (await RunAsync(root, cancellationToken, "rev-parse", "--verify", revision).ConfigureAwait(false))
            .Trim();
    }

    /// <summary>
    /// Builds the domain revision for the requested location.
    /// </summary>
    /// <param name="root">Repository root.</param>
    /// <param name="requested">Revision requested by the caller, possibly blank.</param>
    /// <param name="pinnedRevision">Resolved object id when a revision was requested.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The domain revision, including the commit a working tree is based on.</returns>
    private static async Task<RepositoryRevision> ResolveRevisionAsync(string root, string? requested,
        string? pinnedRevision, CancellationToken cancellationToken)
    {
        if (pinnedRevision is null || string.IsNullOrWhiteSpace(requested))
        {
            // A repository without commits has no HEAD yet; the working tree is still indexable.
            return RepositoryRevision.ForWorkingTree(
                await TryResolveHeadRevisionAsync(root, cancellationToken).ConfigureAwait(false));
        }

        // --symbolic-full-name distinguishes tags, local branches and remote branches from raw object ids, so the
        // domain revision can report what the caller actually asked for.
        var symbolicName = (await TryRunAsync(root, cancellationToken, "rev-parse", "--symbolic-full-name", requested)
                .ConfigureAwait(false))
            .Trim();
        return new RepositoryRevision(pinnedRevision, ClassifyRevision(symbolicName));
    }

    /// <summary>
    /// Classifies a symbolic reference name into a domain revision kind.
    /// </summary>
    /// <param name="symbolicName">Output of <c>git rev-parse --symbolic-full-name</c>.</param>
    /// <returns>The revision kind.</returns>
    private static RepositoryRevisionKind ClassifyRevision(string symbolicName) => symbolicName switch
    {
        var name when name.StartsWith("refs/tags/", StringComparison.Ordinal) => RepositoryRevisionKind.Tag,
        var name when name.StartsWith("refs/heads/", StringComparison.Ordinal) => RepositoryRevisionKind.Branch,
        var name when name.StartsWith("refs/remotes/", StringComparison.Ordinal) => RepositoryRevisionKind.Branch,
        "HEAD" => RepositoryRevisionKind.Branch,
        _ => RepositoryRevisionKind.Commit
    };

    /// <summary>
    /// Resolves the commit HEAD points at, if the repository has any commits.
    /// </summary>
    /// <param name="root">Repository root.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Commit id, or <see langword="null"/> for a repository without commits.</returns>
    private static async Task<string?> TryResolveHeadRevisionAsync(string root, CancellationToken cancellationToken)
    {
        try
        {
            return (await RunAsync(root, cancellationToken, "rev-parse", "--verify", "HEAD").ConfigureAwait(false))
                .Trim();
        }
        catch (GitCommandException)
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves the branch HEAD points at, when the repository is not in a detached state.
    /// </summary>
    /// <param name="root">Repository root.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Branch name, or <see langword="null"/> when it cannot be determined.</returns>
    private static async Task<string?> TryResolveDefaultBranchAsync(string root, CancellationToken cancellationToken)
    {
        var branch = (await TryRunAsync(root, cancellationToken, "symbolic-ref", "--short", "-q", "HEAD")
                .ConfigureAwait(false))
            .Trim();
        return branch.Length == 0 ? null : branch;
    }

    /// <summary>
    /// Lists the files of a pinned revision, including blob sizes from the object database.
    /// </summary>
    /// <param name="root">Repository root.</param>
    /// <param name="pinnedRevision">Resolved revision to list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Domain file entries in ordinal path order.</returns>
    private static async Task<IReadOnlyList<RepositoryFileEntry>> ListRevisionFilesAsync(string root,
        string pinnedRevision, CancellationToken cancellationToken)
    {
        // -l adds the blob size to the listing, so sizes are known without reading content. Submodules are reported
        // with a dash instead of a size and therefore carry no size.
        var listing = await RunAsync(root, cancellationToken, "ls-tree", "-r", "-l", pinnedRevision)
            .ConfigureAwait(false);

        var entries = new List<RepositoryFileEntry>();
        foreach (var line in SplitLines(listing))
        {
            var separator = line.IndexOf('\t');
            if (separator < 0)
                continue;

            var metadata = line[..separator].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var relativePath = line[(separator + 1)..];
            var size = metadata.Length >= 4 && long.TryParse(metadata[3], out var parsedSize) ? parsedSize : (long?)null;
            entries.Add(new RepositoryFileEntry(relativePath, CodeLanguages.Detect(relativePath), size));
        }

        return entries.OrderBy(entry => entry.RelativePath, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// Lists the files of the working tree, optionally including untracked files.
    /// </summary>
    /// <param name="root">Repository root.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Domain file entries in ordinal path order.</returns>
    private async Task<IReadOnlyList<RepositoryFileEntry>> ListWorkingTreeFilesAsync(string root,
        CancellationToken cancellationToken)
    {
        var tracked = await RunAsync(root, cancellationToken, "ls-files").ConfigureAwait(false);
        var listing = options.Value.IncludeUntrackedFiles
            ? string.Concat(tracked, Environment.NewLine,
                await RunAsync(root, cancellationToken, "ls-files", "--others", "--exclude-standard")
                    .ConfigureAwait(false))
            : tracked;

        return SplitLines(listing)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(relativePath => relativePath, StringComparer.Ordinal)
            .Select(relativePath => new RepositoryFileEntry(relativePath, CodeLanguages.Detect(relativePath),
                TryGetSizeInBytes(Path.Combine(root, relativePath))))
            .ToArray();
    }

    /// <summary>
    /// Reads the size of a working tree file, tolerating files that are missing or cannot be inspected.
    /// </summary>
    /// <param name="path">Absolute path of the file.</param>
    /// <returns>Size in bytes, or <see langword="null"/> when it could not be determined.</returns>
    private static long? TryGetSizeInBytes(string path)
    {
        try
        {
            // A tracked file can be deleted from the working tree, so the stat is best effort.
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
    /// Indicates whether a location is a cloneable remote reference rather than a local path.
    /// </summary>
    /// <param name="location">Configured location.</param>
    /// <returns><see langword="true"/> when the location should be cloned.</returns>
    private static bool IsRemote(string location) =>
        location.StartsWith("git@", StringComparison.Ordinal) ||
        location.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
        location.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
        location.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase) ||
        location.StartsWith("git://", StringComparison.OrdinalIgnoreCase) ||
        location.StartsWith("file://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Derives a safe clone directory name from a remote reference.
    /// </summary>
    /// <param name="location">Remote reference.</param>
    /// <returns>Directory name that is valid on the current platform.</returns>
    private static string SanitizeRepositoryName(string location)
    {
        // The last path segment is used as the clone directory name, stripped of characters that are invalid
        // for a file name on the current platform.
        var trimmed = location.TrimEnd('/', '\\');
        var separator = trimmed.LastIndexOfAny(['/', '\\', '@']);
        var name = separator >= 0 ? trimmed[(separator + 1)..] : trimmed;
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];

        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            if (character is ':' or '@' || invalid.Contains(character))
                builder.Append('_');
            else
                builder.Append(character);
        }

        var sanitized = builder.ToString().Trim('_');
        return sanitized.Length == 0 ? "repository" : sanitized;
    }

    /// <summary>
    /// Splits a git listing into individual lines.
    /// </summary>
    /// <param name="value">Raw command output.</param>
    /// <returns>Trimmed, non empty lines.</returns>
    private static IEnumerable<string> SplitLines(string value) =>
        value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Runs a git command whose failure is not fatal.
    /// </summary>
    /// <param name="workingDirectory">Directory to run in.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="arguments">Git arguments.</param>
    /// <returns>Standard output, or an empty string when the command failed.</returns>
    private static async Task<string> TryRunAsync(string workingDirectory, CancellationToken cancellationToken,
        params string[] arguments)
    {
        try
        {
            return await RunAsync(workingDirectory, cancellationToken, arguments).ConfigureAwait(false);
        }
        catch (GitCommandException)
        {
            // Probes such as symbolic-ref or symbolic-full-name report absence through a non zero exit code.
            return string.Empty;
        }
    }

    /// <summary>
    /// Runs a git command and returns its standard output.
    /// </summary>
    /// <param name="workingDirectory">Directory to run in.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <param name="arguments">Git arguments.</param>
    /// <returns>Standard output.</returns>
    /// <exception cref="GitCommandException">Thrown when git cannot be started or exits with a non zero code.</exception>
    private static async Task<string> RunAsync(string workingDirectory, CancellationToken cancellationToken,
        params string[] arguments)
    {
        // Arguments are passed through ProcessStartInfo.ArgumentList so paths and revisions containing
        // spaces or special characters are quoted by the runtime instead of by hand.
        var startInfo = new ProcessStartInfo(GitExecutable)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };

        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            // Win32Exception is raised when the executable cannot be found, which is the common case when
            // git is not installed or PATH is not configured.
            throw new GitCommandException(
                $"Failed to start '{GitExecutable}'. Ensure git is installed and available on PATH: {exception.Message}");
        }

        var outputTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errorTask = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        var output = await outputTask.ConfigureAwait(false);
        var error = await errorTask.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            // Standard error carries the git explanation, for example a missing revision or missing remote.
            throw new GitCommandException(
                $"git {string.Join(' ', arguments)} failed with exit code {process.ExitCode}: {error.Trim()}");
        }

        return output;
    }

    /// <summary>
    /// Session over a git repository. Content is read from the working tree, or from the pinned revision
    /// through <c>git show</c> when one was requested.
    /// </summary>
    /// <param name="rootPath">Absolute path of the repository root.</param>
    /// <param name="snapshot">Domain description of the repository that was opened.</param>
    /// <param name="pinnedRevision">Resolved revision the snapshot was pinned to, when one was requested.</param>
    private sealed class GitRepository(string rootPath, RepositorySnapshot snapshot, string? pinnedRevision)
        : IRepository
    {
        /// <inheritdoc />
        public RepositorySnapshot Snapshot => snapshot;

        /// <inheritdoc />
        public async Task<string> ReadFileAsync(RepositoryFileEntry file, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(file);

            if (pinnedRevision is null)
                return await File.ReadAllTextAsync(Path.Combine(rootPath, file.RelativePath), cancellationToken)
                    .ConfigureAwait(false);

            // <revision>:<path> reads the blob from the object database, so the working tree may be dirty
            // or checked out elsewhere.
            return await RunAsync(rootPath, cancellationToken, "show", $"{pinnedRevision}:{file.RelativePath}")
                .ConfigureAwait(false);
        }
    }
}
