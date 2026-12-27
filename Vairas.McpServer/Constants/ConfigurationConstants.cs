namespace Vairas.McpServer.Constants;

/// <summary>Names of configuration sections and keys.</summary>
public static class ConfigurationConstants
{
    public const string McpSection = "Mcp";
    public const string DependenciesSection = "Dependencies";
    public const string OtlpEndpointKey = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The environment the automated tests run the service in; it starts without a client secret.</summary>
    public const string TestingEnvironment = "Testing";
}
