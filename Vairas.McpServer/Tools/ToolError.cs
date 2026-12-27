namespace Vairas.McpServer.Tools;

/// <summary>What the caller of a failed tool call is told: a stable code and where to look in the logs.</summary>
/// <param name="OwnerCode">The code the service that owns the data gave for its refusal, when it gave one.</param>
internal sealed record ToolError(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("correlationId")] string CorrelationId,
    [property: JsonPropertyName("ownerCode")]
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? OwnerCode
);
