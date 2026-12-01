using System.Text.Json;

namespace CounterQuote.Api;

/// <summary>
/// Rejects duplicate JSON properties at every object depth.
/// System.Text.Json otherwise keeps the last value for duplicate names.
/// </summary>
public static class StrictJsonValidation
{
    public static void RejectDuplicateProperties(JsonElement element, string path = "$")
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (!seen.Add(property.Name))
                        throw new JsonException($"Duplicate JSON property '{property.Name}' at '{path}'.");

                    RejectDuplicateProperties(property.Value, $"{path}.{property.Name}");
                }

                break;

            case JsonValueKind.Array:
                int index = 0;
                foreach (JsonElement item in element.EnumerateArray())
                {
                    RejectDuplicateProperties(item, $"{path}[{index}]");
                    index++;
                }

                break;
        }
    }
}
