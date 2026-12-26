// Controlled vocabulary for semantic relationship kinds.

using System.Text;

namespace CodeGraph.Semantic;

/// <summary>Outcome of normalizing a model-supplied relationship kind against the controlled vocabulary.</summary>
internal enum RelationshipKindResolution
{
    /// <summary>The kind maps to a canonical allowed kind.</summary>
    Allowed,
    /// <summary>The kind duplicates a syntax relationship or a reserved link kind and should be dropped.</summary>
    Drop,
    /// <summary>The kind is not part of the vocabulary and should be dropped.</summary>
    Unknown,
}

/// <summary>
/// Normalizes relationship kinds emitted by the semantic agent into a small, controlled vocabulary. Kinds that merely
/// restate deterministic syntax relationships (calls, contains, inherits, ...) are dropped so the semantic layer adds
/// meaning instead of duplicating the syntax graph.
/// </summary>
internal static class SemanticRelationshipVocabulary
{
    /// <summary>Canonical semantic relationship kinds allowed in the semantic graph.</summary>
    public static readonly IReadOnlyList<string> AllowedKinds =
    [
        "DEPENDS_ON", "USES", "USED_BY", "PART_OF", "COMPOSES", "ENCAPSULATES", "PROVIDES",
        "PROVIDES_CONTEXT", "PROVIDES_NAMESPACE", "REGISTERS", "CONFIGURES", "VALIDATES",
        "AUTHORIZES", "TESTS", "DELEGATES_TO", "CONVERTS_TO", "CONVERTS_FROM", "MIRRORS",
        "EXPOSES", "SHARED_PROPERTY", "COMPLEMENTARY", "OPPOSITE_LIFECYCLE", "USES_POLICY",
        "USES_CONSTANT", "DEFINES", "REQUIRES", "HANDLES", "MAPS_TO", "IMPLEMENTS",
        "OVERRIDES_BEHAVIOR", "ENABLES", "CONSTRAINS",
    ];

    private static readonly HashSet<string> Allowed = new(AllowedKinds, StringComparer.Ordinal);

    private static readonly Dictionary<string, string> CompactToCanonical =
        AllowedKinds.ToDictionary(kind => kind.Replace("_", string.Empty), kind => kind, StringComparer.Ordinal);

    private static readonly Dictionary<string, string> Synonyms = new(StringComparer.Ordinal)
    {
        ["TESTS_ENDPOINT"] = "TESTS",
        ["IS_TEST_METHOD_OF"] = "TESTS",
        ["AUTHENTICATION_VALIDATION"] = "VALIDATES",
        ["OWNERSHIP_CHECK"] = "VALIDATES",
        ["REQUEST_VALIDATION"] = "VALIDATES",
        ["ADMIN_OVERRIDE"] = "OVERRIDES_BEHAVIOR",
        ["WRAPS"] = "ENCAPSULATES",
        ["WRAPES"] = "ENCAPSULATES",
        ["MIRRORED_BY"] = "MIRRORS",
        ["PROVIDES_NAMESPACE_CONTEXT"] = "PROVIDES_NAMESPACE",
        ["DEFINED_IN"] = "PART_OF",
    };

    // Kinds that restate deterministic syntax relationships (calls, contains, inherits, ...) or the reserved link kind
    // that connects semantic nodes to their syntax source. These are dropped instead of persisted.
    private static readonly HashSet<string> DuplicatesSyntax = new(StringComparer.Ordinal)
    {
        "CALLS", "CONTAINS", "CREATES", "OVERRIDES", "INHERITS", "REFERENCES", "INVOKES", "DERIVES_FROM",
        "HAS_METHOD", "HAS_PROPERTY", "HAS_FIELD", "HAS_MEMBER", "DECLARES", "PARAMETER", "RETURNS_TYPE",
        "CONTAINS_METHOD", "CONTAINS_CLASS", "CONTAINS_MEMBER", "CONTAINS_TEST_METHOD", "CONTAINS_PROPERTY",
        "NAMESPACE_CONTAINS_CLASS", "CLASS_IMPLEMENTS_METHOD", "DESCRIBES_CODE", "HAS",
    };

    private static readonly HashSet<string> DuplicatesSyntaxCompact =
        DuplicatesSyntax.Select(kind => kind.Replace("_", string.Empty)).ToHashSet(StringComparer.Ordinal);

    /// <summary>Normalizes a raw relationship kind against the vocabulary.</summary>
    public static (RelationshipKindResolution Resolution, string? Canonical) Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return (RelationshipKindResolution.Unknown, null);
        var token = ToUpperSnake(raw);
        if (Allowed.Contains(token))
            return (RelationshipKindResolution.Allowed, token);
        if (Synonyms.TryGetValue(token, out var synonym))
            return (RelationshipKindResolution.Allowed, synonym);
        if (CompactToCanonical.TryGetValue(token, out var canonical))
            return (RelationshipKindResolution.Allowed, canonical);
        if (DuplicatesSyntax.Contains(token) || DuplicatesSyntaxCompact.Contains(token))
            return (RelationshipKindResolution.Drop, null);
        return (RelationshipKindResolution.Unknown, token);
    }

    private static string ToUpperSnake(string raw)
    {
        var builder = new StringBuilder(raw.Length + 4);
        var previousWasLowerOrDigit = false;
        var pendingSeparator = false;
        foreach (var character in raw.Trim())
        {
            if (!char.IsLetterOrDigit(character))
            {
                pendingSeparator = true;
                previousWasLowerOrDigit = false;
                continue;
            }
            if (char.IsUpper(character) && previousWasLowerOrDigit && !pendingSeparator)
                builder.Append('_');
            if (pendingSeparator && builder.Length > 0 && builder[^1] != '_')
                builder.Append('_');
            builder.Append(char.ToUpperInvariant(character));
            pendingSeparator = false;
            previousWasLowerOrDigit = char.IsLower(character) || char.IsDigit(character);
        }
        return builder.ToString();
    }
}
