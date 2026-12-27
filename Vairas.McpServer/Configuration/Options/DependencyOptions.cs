namespace Vairas.McpServer.Configuration.Options;

/// <summary>Bound from "Dependencies": where the services this server calls are, and how it signs in to them.</summary>
public sealed class DependencyOptions
{
    /// <summary>The address a delegated token is issued for, by service. A token is valid at that address only.</summary>
    public Dictionary<string, string> Resources { get; set; } =
        new(StringComparer.Ordinal)
        {
            [IntegrationConstants.UserManagement] = "https://localhost:7001/",
            [IntegrationConstants.SchoolManagement] = "https://localhost:7200/",
            [IntegrationConstants.Scheduling] = "https://localhost:7300/",
            [IntegrationConstants.LearningTracking] = "https://localhost:7500/",
            [IntegrationConstants.VehicleManagement] = "https://localhost:7400/",
        };
    public string AuthBaseUrl { get; set; } = "https://localhost:7100/";
    public string SchoolBaseUrl { get; set; } = "https://localhost:7200/";

    /// <summary>The gateway: the public API is called through it for the user.</summary>
    public string BusinessApiBaseUrl { get; set; } = "https://localhost:7000/";
    public string ClientId { get; set; } = SecurityConstants.McpServerClient;
    public string ClientSecret { get; set; } = "";
    public string Scope { get; set; } = "identity.validate school.assistant.read";
}
