using System.Text.Json;

namespace Bonyan.Http.Client;

public sealed record BonRemoteServiceError(
    string? Type,
    string? Code,
    string? Message,
    int? Status,
    IReadOnlyDictionary<string, string[]> ValidationErrors)
{
    internal static BonRemoteServiceError? TryParse(string? responseBody, int fallbackStatus)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var root = document.RootElement;
            var type = GetString(root, "type");
            var code = GetString(root, "code");
            var message = GetString(root, "message")
                          ?? GetString(root, "detail")
                          ?? GetString(root, "title");
            var status = GetInt32(root, "status") ?? fallbackStatus;
            var validationErrors = ReadValidationErrors(root);

            return new BonRemoteServiceError(type, code, message, status, validationErrors);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IReadOnlyDictionary<string, string[]> ReadValidationErrors(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors) ||
            errors.ValueKind != JsonValueKind.Object)
        {
            return new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        }

        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in errors.EnumerateObject())
        {
            var messages = property.Value.ValueKind switch
            {
                JsonValueKind.Array => property.Value.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString())
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Cast<string>()
                    .ToArray(),
                JsonValueKind.String when !string.IsNullOrWhiteSpace(property.Value.GetString()) =>
                    [property.Value.GetString()!],
                _ => []
            };

            if (messages.Length > 0)
            {
                result[property.Name] = messages;
            }
        }

        return result;
    }

    private static string? GetString(JsonElement root, string propertyName)
    {
        return root.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static int? GetInt32(JsonElement root, string propertyName)
    {
        return root.TryGetProperty(propertyName, out var value) &&
               value.ValueKind == JsonValueKind.Number &&
               value.TryGetInt32(out var result)
            ? result
            : null;
    }
}
