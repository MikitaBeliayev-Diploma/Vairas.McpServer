namespace Vairas.McpServer.Constants;

/// <summary>Names and limits that are part of the HTTP contract of the server.</summary>
public static class ApiConstants
{
    /// <summary>The one address of the tool protocol.</summary>
    public const string McpPath = "/mcp";

    public const string HealthPathPrefix = "/health";
    public const string HealthLivePath = "/health/live";
    public const string HealthReadyPath = "/health/ready";

    public const string CorrelationIdHeader = "X-Correlation-ID";
    public const string OriginHeader = "Origin";
    public const string JsonContentType = "application/json";

    /// <summary>
    /// Where the identifier of the request is kept for the calls made while it is served. The shared policies and
    /// the other services use the same name.
    /// </summary>
    public const string CorrelationIdItem = "CorrelationId";

    /// <summary>A caller may name its own correlation identifier when it looks like one.</summary>
    public const string CorrelationIdPattern = "^[A-Za-z0-9._-]{1,64}$";

    /// <summary>A tool call carries short JSON arguments; a larger body is not read.</summary>
    public const int MaxRequestBodyBytes = 64 * 1024;

    public const int MaxJsonDepth = 32;

    /// <summary>The name of the limit on how often one caller may use the tools.</summary>
    public const string RateLimitPolicy = "mcp";

    public const int CallsPerMinute = 120;

    /// <summary>The caller of a request that carries no subject; such requests share one allowance.</summary>
    public const string UnknownCaller = "unknown";
}
