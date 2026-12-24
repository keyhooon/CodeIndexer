// Shared domain model identifying the repository an index was produced from.

namespace CodeIndexer.Domain.Abstractions;

/// <summary>
/// Identity of the indexed repository. The descriptor is diagnostic metadata: it tells consumers which provider
/// produced the index and which revision was requested or resolved, so results can be compared across runs.
/// </summary>
/// <param name="Name">Short repository name, usually the root directory name.</param>
/// <param name="Location">Provider specific location, such as a absolute path or remote URL.</param>
/// <param name="Provider">Provider identifier, for example <c>git</c> or <c>filesystem</c>.</param>
/// <param name="Revision">Resolved revision when the provider is revision aware.</param>
public sealed record RepositoryDescriptor(string Name, string Location, string Provider, string? Revision = null);
