// Domain model for a named code element extracted from a repository file.

using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// A named element extracted from a repository file: a namespace, type, member or local function.
/// The <see cref="Id"/> is the stable key used by <see cref="CodeRelationship"/>, while <see cref="DisplayName"/>
/// is the value used for reporting and display.
/// </summary>
/// <param name="Id">Identity of the entity, unique inside the owning <see cref="CodeIndex"/>.</param>
/// <param name="Kind">Kind of the declaration that produced the entity.</param>
/// <param name="Name">Simple name, such as the type or member identifier.</param>
/// <param name="QualifiedName">Name qualified by its enclosing namespaces and types, when known.</param>
/// <param name="ParentId">Identity of the enclosing entity, or <see langword="null"/> for top level entities.</param>
/// <param name="Signature">Declaration header with bodies removed, used for display.</param>
/// <param name="FilePath">Repository relative path of the declaring file.</param>
/// <param name="Span">Source range of the declaration.</param>
/// <param name="Modifiers">Declaration modifiers such as <c>public</c>, <c>static</c> or <c>override</c>.</param>
/// <param name="Tag">
/// Arbitrary structured metadata attached to the entity. Producers that have nothing to add pass
/// <see cref="CodeTag.Empty"/>; consumers that do not understand a key ignore it.
/// </param>
public sealed record CodeEntity(
    string Id,
    CodeEntityKind Kind,
    string Name,
    string? QualifiedName,
    string? ParentId,
    string Signature,
    string FilePath,
    CodeSpan Span,
    IReadOnlyList<string> Modifiers,
    CodeTag Tag)
{
    /// <summary>
    /// Preference label for logs and reports: the qualified name when available, otherwise the simple name.
    /// </summary>
    public string DisplayName => QualifiedName is { Length: > 0 } ? QualifiedName : Name;
}
