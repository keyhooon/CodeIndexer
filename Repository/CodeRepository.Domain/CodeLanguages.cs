// Language identification owned by the repository module.

namespace CodeRepository.Domain;

/// <summary>
/// Maps file extensions to language identifiers so repository providers and the analyzers of other modules agree
/// on the same vocabulary. The helper lives in the repository module because it describes repository files, not
/// the code model that is extracted from them.
/// </summary>
public static class CodeLanguages
{
    /// <summary>Identifier for C# sources.</summary>
    public const string CSharp = "csharp";

    /// <summary>Identifier used when the language cannot be determined.</summary>
    public const string Unknown = "unknown";

    /// <summary>
    /// Detects the language of a file from its extension.
    /// Unknown extensions yield the bare extension without the leading dot, and extensionless or blank
    /// paths yield <see cref="Unknown"/>.
    /// </summary>
    /// <param name="path">Absolute or repository relative path.</param>
    /// <returns>Language identifier.</returns>
    public static string Detect(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return Unknown;

        var extension = Path.GetExtension(path);
        if (extension.Length == 0)
            return Unknown;

        return extension.ToLowerInvariant() switch
        {
            ".cs" or ".csx" => CSharp,
            ".fs" or ".fsx" or ".fsi" => "fsharp",
            ".vb" => "visualbasic",
            ".ts" or ".tsx" => "typescript",
            ".js" or ".jsx" or ".mjs" or ".cjs" => "javascript",
            ".py" => "python",
            ".java" => "java",
            ".go" => "go",
            ".rs" => "rust",
            ".kt" or ".kts" => "kotlin",
            ".rb" => "ruby",
            ".php" => "php",
            ".sql" => "sql",
            ".md" => "markdown",
            ".json" => "json",
            ".xml" or ".xaml" => "xml",
            ".yml" or ".yaml" => "yaml",
            ".sh" => "shell",
            ".ps1" or ".psm1" => "powershell",
            ".csproj" or ".props" or ".targets" or ".sln" => "msbuild",
            ".html" or ".htm" => "html",
            ".css" or ".scss" => "css",
            _ => extension.TrimStart('.').ToLowerInvariant()
        };
    }
}
