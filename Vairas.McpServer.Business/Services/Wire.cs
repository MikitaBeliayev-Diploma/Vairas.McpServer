namespace Vairas.McpServer.Business.Services;

/// <summary>
/// How values are written to and read from JSON between the services: camel-case names, enumerations as words, and
/// a document with an unknown or repeated property is refused.
/// </summary>
public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public static JsonElement Element<T>(T value)
    {
        return JsonSerializer.SerializeToElement(value, Json);
    }
}
