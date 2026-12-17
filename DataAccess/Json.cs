using System.Text.Json;
using System.Text.Json.Serialization;

namespace DefaulterDetectionSystem.DataAccess;

internal static class Json
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    public static T? Read<T>(object? value) where T : class => value is string json ? JsonSerializer.Deserialize<T>(json, Options) : null;
}
