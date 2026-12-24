// Classification of the declarations the domain model understands.

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// Kinds of declarations that can be extracted from a repository and projected into the graph.
/// Producers should use <see cref="CodeEntityKind.Unknown"/> instead of inventing new values.
/// </summary>
public enum CodeEntityKind
{
    /// <summary>Declaration kind that the analyzer could not classify.</summary>
    Unknown,

    /// <summary>Namespace declaration, including file scoped namespaces.</summary>
    Namespace,

    /// <summary>Class declaration.</summary>
    Class,

    /// <summary>Interface declaration.</summary>
    Interface,

    /// <summary>Struct declaration.</summary>
    Struct,

    /// <summary>Record class declaration.</summary>
    Record,

    /// <summary>Record struct declaration.</summary>
    RecordStruct,

    /// <summary>Enum declaration.</summary>
    Enum,

    /// <summary>Delegate declaration.</summary>
    Delegate,

    /// <summary>Method declaration.</summary>
    Method,

    /// <summary>Constructor declaration.</summary>
    Constructor,

    /// <summary>Destructor declaration.</summary>
    Destructor,

    /// <summary>User defined operator declaration.</summary>
    Operator,

    /// <summary>Implicit or explicit conversion operator declaration.</summary>
    ConversionOperator,

    /// <summary>Property declaration.</summary>
    Property,

    /// <summary>Indexer declaration.</summary>
    Indexer,

    /// <summary>Field declaration, reported once per declared variable.</summary>
    Field,

    /// <summary>Event declaration, reported once per declared variable.</summary>
    Event,

    /// <summary>Enum member declaration.</summary>
    EnumMember,

    /// <summary>Local function declaration.</summary>
    LocalFunction
}

/// <summary>
/// Helpers for <see cref="CodeEntityKind"/>.
/// </summary>
public static class CodeEntityKindExtensions
{
    /// <summary>
    /// Indicates whether the kind declares members of its own and can therefore act as a scope for other entities.
    /// </summary>
    /// <param name="kind">Kind to inspect.</param>
    /// <returns><see langword="true"/> for namespaces, types and enums; otherwise <see langword="false"/>.</returns>
    public static bool IsContainer(this CodeEntityKind kind) => kind is
        CodeEntityKind.Namespace or CodeEntityKind.Class or CodeEntityKind.Interface or
        CodeEntityKind.Struct or CodeEntityKind.Record or CodeEntityKind.RecordStruct or
        CodeEntityKind.Enum;
}
