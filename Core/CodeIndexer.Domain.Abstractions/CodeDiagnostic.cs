// Domain model for a parser or compiler diagnostic reported against a repository file.

namespace CodeIndexer.Domain.Abstractions;

/// <summary>
/// A diagnostic produced while analyzing a file, for example a Roslyn syntax error.
/// Diagnostics are attached to the file that produced them and are never dropped implicitly.
/// </summary>
/// <param name="Id">Provider specific identifier, such as <c>CS1002</c>.</param>
/// <param name="Severity">Severity reported by the provider, for example <c>Error</c> or <c>Warning</c>.</param>
/// <param name="Message">Human readable description of the problem.</param>
/// <param name="FilePath">Repository relative path of the file that produced the diagnostic.</param>
/// <param name="Line">One based line number.</param>
/// <param name="Column">One based column number.</param>
public sealed record CodeDiagnostic(string Id, string Severity, string Message, string FilePath, int Line, int Column);
