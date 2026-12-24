// Domain model for arbitrary structured metadata attached to a code entity.

using System.Text.Json.Nodes;

namespace CodeIndexer.Syntax.Domain;

/// <summary>
/// Arbitrary structured metadata attached to a <see cref="CodeEntity"/>. The tag is a JSON object so producers can
/// attach any data shape — scalars, nested objects and arrays — without changing the core model, and every
/// persistence provider can round-trip the whole bag without knowing its keys.
/// </summary>
/// <remarks>
/// The tag deliberately carries no schema: keys and value shapes are chosen by the producer that adds them, for
/// example analyzer specific facts or quality metrics. Consumers that do not understand a key ignore it.
/// </remarks>
public sealed class CodeTag : IEquatable<CodeTag>
{
    /// <summary>Shared empty tag used when an entity carries no metadata.</summary>
    public static CodeTag Empty { get; } = new(new JsonObject());

    /// <summary>
    /// Creates a tag over the supplied JSON object.
    /// </summary>
    /// <param name="values">Entries of the tag.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="values"/> is <see langword="null"/>.</exception>
    public CodeTag(JsonObject values)
    {
        Values = values ?? throw new ArgumentNullException(nameof(values));
    }

    /// <summary>
    /// Entries of the tag. Callers must not mutate the object after attaching it to an entity, because the tag is
    /// shared by every consumer of that entity.
    /// </summary>
    public JsonObject Values { get; }

    /// <summary>
    /// Indicates whether the tag carries no entries.
    /// </summary>
    public bool IsEmpty => Values.Count == 0;

    /// <summary>
    /// Creates a tag from its JSON text representation.
    /// </summary>
    /// <param name="json">JSON object text, for example <c>{"complexity":12}</c>.</param>
    /// <returns>The parsed tag.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="json"/> is blank.</exception>
    /// <exception cref="FormatException">Thrown when the text is not a JSON object.</exception>
    public static CodeTag Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        var node = JsonNode.Parse(json);
        if (node is not JsonObject values)
            throw new FormatException("A code tag must be a JSON object.");

        return new CodeTag(values);
    }

    /// <summary>
    /// Returns the tag as JSON text.
    /// </summary>
    /// <returns>JSON representation of the tag entries.</returns>
    public string ToJsonString() => Values.ToJsonString();

    /// <inheritdoc />
    public bool Equals(CodeTag? other) =>
        other is not null && string.Equals(ToJsonString(), other.ToJsonString(), StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as CodeTag);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(ToJsonString());
}
