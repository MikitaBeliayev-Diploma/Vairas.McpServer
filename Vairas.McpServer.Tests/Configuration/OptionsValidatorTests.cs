namespace Vairas.McpServer.Tests.Configuration;

[Category("Unit")]
public sealed class OptionsValidatorTests
{
    [Test]
    public void The_shipped_dependencies_with_a_credential_are_valid()
    {
        Assert.That(Validate(new() { ClientSecret = "synthetic-secret" }).Succeeded, Is.True);
    }

    [TestCase("Production", false)]
    [TestCase("Development", false)]
    [TestCase("Testing", true)]
    public void A_missing_workload_credential_stops_start_up_outside_tests(string environment, bool valid)
    {
        Assert.That(Validate(new(), environment).Succeeded, Is.EqualTo(valid));
    }

    [TestCase("auth")]
    [TestCase("school")]
    [TestCase("api")]
    [TestCase("fewer")]
    [TestCase("unknownOwner")]
    [TestCase("cleartextResource")]
    [TestCase("client")]
    public void Dependencies_that_are_not_the_private_HTTPS_owners_stop_start_up(string variant)
    {
        var options = new DependencyOptions { ClientSecret = "synthetic-secret" };
        switch (variant)
        {
            case "auth":
                options.AuthBaseUrl = "http://localhost:7100/";
                break;
            case "school":
                options.SchoolBaseUrl = "https://user:password@localhost:7200/";
                break;
            case "api":
                options.BusinessApiBaseUrl = "https://localhost:7000/?debug=1";
                break;
            case "fewer":
                options.Resources.Remove("scheduling");
                break;
            case "unknownOwner":
                options.Resources.Remove("scheduling");
                options.Resources["document-management"] = "https://localhost:7600/";
                break;
            case "cleartextResource":
                options.Resources["scheduling"] = "http://localhost:7300/";
                break;
            default:
                options.ClientId = "another-client";
                break;
        }

        var result = Validate(options);
        Assert.That(result.Failed, Is.True);
        Assert.That(result.FailureMessage, Is.EqualTo("Configure private HTTPS MCP and owner resources."));
    }

    [TestCase(1, "https://localhost:7100", "https://localhost:7900/mcp", true)]
    [TestCase(20, "https://localhost:7100", "https://localhost:7900/mcp", true)]
    [TestCase(0, "https://localhost:7100", "https://localhost:7900/mcp", false)]
    [TestCase(21, "https://localhost:7100", "https://localhost:7900/mcp", false)]
    [TestCase(20, "http://localhost:7100", "https://localhost:7900/mcp", false)]
    [TestCase(20, "https://localhost:7100", "https://localhost:7900/mcp#fragment", false)]
    [TestCase(20, "localhost:7100", "https://localhost:7900/mcp", false)]
    public void The_MCP_settings_are_valid_only_with_HTTPS_origins_and_a_tool_limit_of_1_to_20_seconds(
        int toolSeconds,
        string authority,
        string resource,
        bool valid
    )
    {
        var options = new McpOptions
        {
            ToolSeconds = toolSeconds,
            Authority = authority,
            Resource = resource,
        };
        Assert.That(new McpOptionsValidator().Validate(null, options).Succeeded, Is.EqualTo(valid));
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(
        DependencyOptions options,
        string environment = "Production"
    )
    {
        return new DependencyOptionsValidator(new HostingEnvironment { EnvironmentName = environment }).Validate(
            null,
            options
        );
    }
}
