using Microsoft.Extensions.Hosting.Internal;
using Vairas.McpServer.Configuration.Options;
using Xunit;

namespace Vairas.McpServer.Tests;

[Trait("Category", "Unit")]
public sealed class OptionsValidatorTests
{
    [Fact]
    public void The_shipped_dependencies_with_a_credential_are_valid()
    {
        Assert.True(Validate(new() { ClientSecret = "synthetic-secret" }).Succeeded);
    }

    [Theory]
    [InlineData("Production", false)]
    [InlineData("Development", false)]
    [InlineData("Testing", true)]
    public void A_missing_workload_credential_stops_start_up_outside_tests(string environment, bool valid)
    {
        Assert.Equal(valid, Validate(new(), environment).Succeeded);
    }

    [Theory]
    [InlineData("auth")]
    [InlineData("school")]
    [InlineData("api")]
    [InlineData("fewer")]
    [InlineData("unknownOwner")]
    [InlineData("cleartextResource")]
    [InlineData("client")]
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
        Assert.True(result.Failed);
        Assert.Equal("Configure private HTTPS MCP and owner resources.", result.FailureMessage);
    }

    [Theory]
    [InlineData(1, "https://localhost:7100", "https://localhost:7900/mcp", true)]
    [InlineData(20, "https://localhost:7100", "https://localhost:7900/mcp", true)]
    [InlineData(0, "https://localhost:7100", "https://localhost:7900/mcp", false)]
    [InlineData(21, "https://localhost:7100", "https://localhost:7900/mcp", false)]
    [InlineData(20, "http://localhost:7100", "https://localhost:7900/mcp", false)]
    [InlineData(20, "https://localhost:7100", "https://localhost:7900/mcp#fragment", false)]
    [InlineData(20, "localhost:7100", "https://localhost:7900/mcp", false)]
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
        Assert.Equal(valid, new McpOptionsValidator().Validate(null, options).Succeeded);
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
