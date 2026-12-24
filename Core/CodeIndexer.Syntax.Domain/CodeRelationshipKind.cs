// Relationship types available in the graph.

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// Kinds of relationships the domain model supports. The set is intentionally small and syntactic:
/// semantic relations that require compilation, such as overload resolution, are out of scope.
/// </summary>
public enum CodeRelationshipKind
{
    /// <summary>Structural ownership, for example a type that declares a method or a method that declares a local function.</summary>
    Contains,

    /// <summary>Base type of a class or struct, including base types that could not be disambiguated.</summary>
    Inherits,

    /// <summary>Implemented interface, reported when the analyzer can tell an interface from a base class.</summary>
    Implements,

    /// <summary>Member declared with the <c>override</c> modifier.</summary>
    Overrides,

    /// <summary>Invocation of another member, recorded by name only.</summary>
    Calls,

    /// <summary>Object creation through a constructor call.</summary>
    Creates,

    /// <summary>Syntactic reference to a type or symbol, such as a field type.</summary>
    References
}
