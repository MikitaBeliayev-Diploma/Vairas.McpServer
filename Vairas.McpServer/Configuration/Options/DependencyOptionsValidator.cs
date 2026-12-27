namespace Vairas.McpServer.Configuration.Options;

public sealed class DependencyOptionsValidator(IHostEnvironment environment) : IValidateOptions<DependencyOptions>
{
    public ValidateOptionsResult Validate(string? name, DependencyOptions dependencies)
    {
        if (
            !HttpsOrigin.IsValid(dependencies.AuthBaseUrl)
            || !HttpsOrigin.IsValid(dependencies.SchoolBaseUrl)
            || !HttpsOrigin.IsValid(dependencies.BusinessApiBaseUrl)
            || dependencies.Resources.Count != IntegrationConstants.ResourceCount
            // Every resource is a service the delegation policy knows, at an HTTPS address.
            || dependencies.Resources.Any(resource =>
                ReadPreviewDelegation.ResourceScopes(resource.Key).Length == 0 || !HttpsOrigin.IsValid(resource.Value)
            )
            || dependencies.ClientId != SecurityConstants.McpServerClient
        )
        {
            return ValidateOptionsResult.Fail("Configure private HTTPS MCP and owner resources.");
        }

        if (
            !environment.IsEnvironment(ConfigurationConstants.TestingEnvironment)
            && string.IsNullOrWhiteSpace(dependencies.ClientSecret)
        )
        {
            return ValidateOptionsResult.Fail("Configure the MCP workload credential.");
        }

        return ValidateOptionsResult.Success;
    }
}
