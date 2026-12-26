using System.Text.Json;

namespace CodeIndexer.Agent.Abstractions;

/// <summary>Shared helpers for reading JSON returned by an agent model.</summary>
public static class SemanticAgentJson
{
    // Models may wrap the JSON in a sentence or a Markdown code fence. Locate the first complete JSON object instead
    // of requiring the response to be only JSON; the deserializer still validates its shape.
    /// <summary>Extracts the first complete JSON object from a model response.</summary>
    public static string ExtractJsonObject(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var start = text.IndexOf('{');
        while (start >= 0)
        {
            var value = ReadBalanced(text, start, '{', '}');
            if (value is not null)
                return value;
            start = text.IndexOf('{', start + 1);
        }
        return text.Trim();
    }

    /// <summary>
    /// Extracts the first complete JSON array whose first element is an object or which is empty, or returns
    /// <see langword="null"/> when the response contains no such array.
    /// </summary>
    public static string? ExtractJsonArray(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var start = text.IndexOf('[');
        while (start >= 0)
        {
            var next = start + 1;
            while (next < text.Length && char.IsWhiteSpace(text[next]))
                next++;
            if (next < text.Length && (text[next] == '{' || text[next] == ']'))
            {
                var value = ReadBalanced(text, start, '[', ']');
                if (value is not null)
                    return value;
            }
            start = text.IndexOf('[', start + 1);
        }
        return null;
    }

    /// <summary>Deserializes the first JSON object in a model response, wrapping invalid output explicitly.</summary>
    public static T Deserialize<T>(string text, string errorMessage)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(ExtractJsonObject(text),
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? throw new JsonException("The agent response was empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(errorMessage, exception);
        }
    }

    private static string? ReadBalanced(string text, int start, char open, char close)
    {
        var depth = 0;
        var inString = false;
        var escaped = false;
        for (var index = start; index < text.Length; index++)
        {
            var character = text[index];
            if (inString)
            {
                if (escaped) escaped = false;
                else if (character == '\\') escaped = true;
                else if (character == '"') inString = false;
                continue;
            }
            if (character == '"') inString = true;
            else if (character == open) depth++;
            else if (character == close && --depth == 0)
                return text[start..(index + 1)];
        }
        return null;
    }
}
