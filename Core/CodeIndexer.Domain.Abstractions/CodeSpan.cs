// Shared domain model for a source range inside a repository file.

namespace CodeIndexer.Domain.Abstractions;

/// <summary>
/// Source range of a declaration. Lines and columns are one based and refer to the declaring file,
/// which allows consumers to navigate directly to the declaration without re-reading the file.
/// </summary>
/// <param name="FilePath">Repository relative path of the file.</param>
/// <param name="StartLine">One based start line.</param>
/// <param name="StartColumn">One based start column.</param>
/// <param name="EndLine">One based end line.</param>
/// <param name="EndColumn">One based end column.</param>
public sealed record CodeSpan(string FilePath, int StartLine, int StartColumn, int EndLine, int EndColumn);
