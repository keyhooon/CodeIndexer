using System.Text;
using System.Text.Json.Nodes;
using CodeIndexer.Semantic.Domain;

namespace CodeVectorize.Semantic;

/// <summary>Builds searchable text from semantic assertions without embedding their relationships.</summary>
public static class SemanticDocumentBuilder
{
    /// <summary>Builds a document from an entity's name, kind and semantic properties.</summary>
    public static string ForEntity(SemanticEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var builder = new StringBuilder().Append("kind: ").Append(entity.Kind)
            .Append("\nname: ").Append(entity.Name);
        foreach (var property in entity.Properties)
            builder.Append('\n').Append(property.Name).Append(": ").Append(FormatValue(property.Value));
        return builder.ToString();
    }

    /// <summary>Builds a document from a group's name and description.</summary>
    public static string ForGroup(SemanticGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        return $"kind: semantic group\nname: {group.Name}\ndescription: {group.Description ?? string.Empty}";
    }

    private static string FormatValue(JsonNode? value) => value switch
    {
        null => "null",
        JsonValue scalar when scalar.TryGetValue<string>(out var text) => text,
        JsonObject obj => string.Join(", ", obj.Select(item => $"{item.Key}: {FormatValue(item.Value)}")),
        JsonArray array => string.Join(", ", array.Select(FormatValue)),
        _ => value.ToJsonString()
    };
}
