using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using ModelContextProtocol.Protocol;
using Vairas.McpServer.Business;
using Vairas.McpServer.Configuration;
using Vairas.McpServer.Configuration.Options;
using Vairas.McpServer.Integrations;
using Vairas.McpServer.Security;
using Xunit;

namespace Vairas.McpServer.Tests;

/// <summary>The registrations of the MCP server, resolved from a container without starting a host.</summary>
[Trait("Category", "Unit")]
public sealed class CompositionTests
{
    [Fact]
    public void The_container_builds_the_owner_client_from_the_bound_settings()
    {
        using var provider = Services(
            new() { ["Dependencies:ClientSecret"] = "synthetic-secret", ["Mcp:ToolSeconds"] = "7" }
        );
        using var scope = provider.CreateScope();
        Assert.IsType<McpOwners>(scope.ServiceProvider.GetRequiredService<IMcpOwners>());
        Assert.IsType<WorkloadTokens>(provider.GetRequiredService<IWorkloadTokens>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ToolExecutor>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ConfirmedLessonTransport>());
        Assert.Equal("synthetic-secret", provider.GetRequiredService<DependencyOptions>().ClientSecret);
        Assert.Equal(7, provider.GetRequiredService<McpOptions>().ToolSeconds);
        Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [Fact]
    public void Owner_calls_wait_five_seconds_at_most()
    {
        using var provider = Services([]);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("owners");
        Assert.Equal(TimeSpan.FromSeconds(5), client.Timeout);
    }

    [Theory]
    [InlineData("Mcp:Authority", "http://localhost:7100")]
    [InlineData("Dependencies:ClientId", "another-client")]
    public void Settings_that_are_not_valid_are_refused_when_they_are_first_read(string key, string value)
    {
        using var provider = Services(new() { [key] = value });
        Assert.Throws<OptionsValidationException>(() =>
            key.StartsWith("Mcp", StringComparison.Ordinal)
                ? (object)provider.GetRequiredService<McpOptions>()
                : provider.GetRequiredService<DependencyOptions>()
        );
    }

    [Fact]
    public void A_token_of_a_person_must_be_issued_by_the_authority_for_this_MCP_resource_only()
    {
        using var provider = Services(
            new() { ["Mcp:Authority"] = "https://auth.test", ["Mcp:Resource"] = "https://mcp.test/mcp" }
        );
        var options = provider
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);
        var rules = options.TokenValidationParameters;
        Assert.Equal("https://auth.test", options.Authority);
        Assert.True(options.RequireHttpsMetadata);
        Assert.False(options.IncludeErrorDetails);
        Assert.Equal("https://auth.test", rules.ValidIssuer);
        Assert.Equal("https://mcp.test/mcp", rules.ValidAudience);
        Assert.Equal([SecurityAlgorithms.RsaSha256], rules.ValidAlgorithms);
        Assert.True(
            rules.ValidateIssuer && rules.ValidateAudience && rules.ValidateLifetime && rules.ValidateIssuerSigningKey
        );
        Assert.True(rules.RequireSignedTokens && rules.RequireExpirationTime);
        Assert.Equal(TimeSpan.Zero, rules.ClockSkew);
        Assert.False(
            rules.LifetimeValidator!(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(-1), null!, rules)
        );
        Assert.True(
            rules.LifetimeValidator(DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1), null!, rules)
        );
    }

    [Fact]
    public void A_recovery_token_must_be_issued_for_the_internal_audience_only()
    {
        using var provider = Services(new() { ["Mcp:Authority"] = "https://auth.test" });
        var options = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get("Recovery");
        var rules = options.TokenValidationParameters;
        Assert.Equal("https://auth.test", rules.ValidIssuer);
        Assert.Equal("vairas-mcp-internal", rules.ValidAudience);
        Assert.Equal([SecurityAlgorithms.RsaSha256], rules.ValidAlgorithms);
        Assert.Equal(TimeSpan.Zero, rules.ClockSkew);
        Assert.False(rules.LifetimeValidator!(null, null, null!, rules));
    }

    [Theory]
    [InlineData("vairas-mcp-internal", "Recovery")]
    [InlineData("https://localhost:7900/mcp", JwtBearerDefaults.AuthenticationScheme)]
    [InlineData("vairas-mcp-internal,https://localhost:7900/mcp", JwtBearerDefaults.AuthenticationScheme)]
    [InlineData(null, JwtBearerDefaults.AuthenticationScheme)]
    public void A_request_is_checked_by_the_scheme_of_the_exact_audience_of_its_token(string? audiences, string scheme)
    {
        using var provider = Services([]);
        var selector = provider
            .GetRequiredService<IOptionsMonitor<PolicySchemeOptions>>()
            .Get("McpEntry")
            .ForwardDefaultSelector!;
        var http = new DefaultHttpContext();
        if (audiences is not null)
        {
            var token = new JwtSecurityToken(
                claims: audiences.Split(',').Select(audience => new System.Security.Claims.Claim("aud", audience))
            );
            http.Request.Headers.Authorization = "Bearer " + new JwtSecurityTokenHandler().WriteToken(token);
        }

        Assert.Equal(scheme, selector(http));
    }

    [Theory]
    [InlineData("Bearer not-a-token")]
    [InlineData("Basic dXNlcjpwYXNz")]
    public void A_request_without_a_readable_token_is_checked_by_the_scheme_of_a_person(string header)
    {
        using var provider = Services([]);
        var selector = provider
            .GetRequiredService<IOptionsMonitor<PolicySchemeOptions>>()
            .Get("McpEntry")
            .ForwardDefaultSelector!;
        var http = new DefaultHttpContext();
        http.Request.Headers.Authorization = header;
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, selector(http));
    }

    [Fact]
    public void The_MCP_catalogue_offers_exactly_the_read_and_preview_tools_as_read_only()
    {
        Assert.Equal(ToolCatalog.All.Select(tool => tool.Name), Catalog.Tools.Select(tool => tool.Name));
        Assert.All(Catalog.Tools, (Tool tool) =>
        {
            Assert.True(tool.Annotations!.ReadOnlyHint);
            Assert.False(tool.Annotations.DestructiveHint);
            Assert.False(tool.Annotations.OpenWorldHint);
            Assert.NotNull(tool.OutputSchema);
            Assert.Equal("PreviewOnlyV1", tool.Meta!["executionProfile"]!.GetValue<string>());
            Assert.Equal("chat-tools/1", tool.Meta["toolContractVersion"]!.GetValue<string>());
        });
    }

    private static ServiceProvider Services(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = "Testing" });
        services.AddMcpOptions(configuration).AddMcpServices().AddOwnerHttpClients().AddBearerAuthentication();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
