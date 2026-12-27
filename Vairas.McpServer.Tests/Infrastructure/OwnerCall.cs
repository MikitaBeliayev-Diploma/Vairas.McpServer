namespace Vairas.McpServer.Tests.Infrastructure;

/// <summary>One request an owner service received.</summary>
internal sealed record OwnerCall(
    string Method,
    string Origin,
    string Path,
    string? Bearer,
    string Body,
    string? Correlation
)
{
    /// <summary>The fields of a form body, as a token endpoint receives them.</summary>
    public Dictionary<string, string> Form()
    {
        return Body.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' '))
            );
    }

    public JsonElement Json()
    {
        return JsonDocument.Parse(Body).RootElement;
    }
}
