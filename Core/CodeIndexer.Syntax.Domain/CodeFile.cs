// Domain model for a single file that was inspected during indexing.

using CodeIndexer.Domain.Abstractions;

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// Result of analyzing one repository file. Files that no analyzer supports are still reported,
/// with an empty entity, relationship and diagnostic set, so consumers always see the full file inventory.
/// </summary>
/// <param name="RelativePath">Repository relative path using forward slashes.</param>
/// <param name="Language">Detected language identifier, for example <c>csharp</c> or <c>unknown</c>.</param>
/// <param name="Entities">Declarations extracted from the file.</param>
/// <param name="Relationships">Relationships whose source entity is declared in this file.</param>
/// <param name="Diagnostics">Diagnostics reported for this file.</param>
public sealed record CodeFile(
    string RelativePath,
    string Language,
    IReadOnlyList<CodeEntity> Entities,
    IReadOnlyList<CodeRelationship> Relationships,
    IReadOnlyList<CodeDiagnostic> Diagnostics);
