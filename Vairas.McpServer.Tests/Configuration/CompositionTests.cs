namespace Vairas.McpServer.Tests.Configuration;

/// <summary>The registrations of the MCP server, resolved from a container without starting a host.</summary>
[Category("Unit")]
public sealed class CompositionTests
{
    [Test]
    public void The_container_builds_the_owner_client_from_the_bound_settings()
    {
        using var provider = Services(
            new() { ["Dependencies:ClientSecret"] = "synthetic-secret", ["Mcp:ToolSeconds"] = "7" }
        );
        using var scope = provider.CreateScope();
        Assert.That(scope.ServiceProvider.GetRequiredService<IMcpOwners>(), Is.TypeOf<McpOwners>());
        Assert.That(provider.GetRequiredService<IWorkloadTokens>(), Is.TypeOf<WorkloadTokens>());
        Assert.That(scope.ServiceProvider.GetRequiredService<IToolExecutor>(), Is.Not.Null);
        Assert.That(scope.ServiceProvider.GetRequiredService<ConfirmedLessonTransport>(), Is.Not.Null);
        Assert.That(provider.GetRequiredService<DependencyOptions>().ClientSecret, Is.EqualTo("synthetic-secret"));
        Assert.That(provider.GetRequiredService<McpOptions>().ToolSeconds, Is.EqualTo(7));
        Assert.That(provider.GetRequiredService<TimeProvider>(), Is.SameAs(TimeProvider.System));
    }

    [Test]
    public void Owner_calls_wait_five_seconds_at_most()
    {
        using var provider = Services([]);
        using var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("owners");
        Assert.That(client.Timeout, Is.EqualTo(TimeSpan.FromSeconds(5)));
    }

    [TestCase("Mcp:Authority", "http://localhost:7100")]
    [TestCase("Dependencies:ClientId", "another-client")]
    public void Settings_that_are_not_valid_are_refused_when_they_are_first_read(string key, string value)
    {
        using var provider = Services(new() { [key] = value });
        Assert.Throws<OptionsValidationException>(() =>
        {
            _ = key.StartsWith("Mcp", StringComparison.Ordinal)
                ? (object)provider.GetRequiredService<McpOptions>()
                : provider.GetRequiredService<DependencyOptions>();
        });
    }

    [Test]
    public void A_token_of_a_person_must_be_issued_by_the_authority_for_this_MCP_resource_only()
    {
        using var provider = Services(
            new() { ["Mcp:Authority"] = "https://auth.test", ["Mcp:Resource"] = "https://mcp.test/mcp" }
        );
        var options = provider
            .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
            .Get(JwtBearerDefaults.AuthenticationScheme);
        var rules = options.TokenValidationParameters;
        Assert.That(options.Authority, Is.EqualTo("https://auth.test"));
        Assert.That(options.RequireHttpsMetadata, Is.True);
        Assert.That(options.IncludeErrorDetails, Is.False);
        Assert.That(rules.ValidIssuer, Is.EqualTo("https://auth.test"));
        Assert.That(rules.ValidAudience, Is.EqualTo("https://mcp.test/mcp"));
        Assert.That(rules.ValidAlgorithms, Is.EqualTo([SecurityAlgorithms.RsaSha256]));
        Assert.That(
            rules.ValidateIssuer && rules.ValidateAudience && rules.ValidateLifetime && rules.ValidateIssuerSigningKey,
            Is.True
        );
        Assert.That(rules.RequireSignedTokens && rules.RequireExpirationTime, Is.True);
        Assert.That(rules.ClockSkew, Is.EqualTo(TimeSpan.Zero));
        Assert.That(
            rules.LifetimeValidator!(DateTime.UtcNow.AddMinutes(-2), DateTime.UtcNow.AddMinutes(-1), null!, rules),
            Is.False
        );
        Assert.That(
            rules.LifetimeValidator(DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1), null!, rules),
            Is.True
        );
    }

    [Test]
    public void A_recovery_token_must_be_issued_for_the_internal_audience_only()
    {
        using var provider = Services(new() { ["Mcp:Authority"] = "https://auth.test" });
        var options = provider.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get("Recovery");
        var rules = options.TokenValidationParameters;
        Assert.That(rules.ValidIssuer, Is.EqualTo("https://auth.test"));
        Assert.That(rules.ValidAudience, Is.EqualTo("vairas-mcp-internal"));
        Assert.That(rules.ValidAlgorithms, Is.EqualTo([SecurityAlgorithms.RsaSha256]));
        Assert.That(rules.ClockSkew, Is.EqualTo(TimeSpan.Zero));
        Assert.That(rules.LifetimeValidator!(null, null, null!, rules), Is.False);
    }

    [TestCase("vairas-mcp-internal", "Recovery")]
    [TestCase("https://localhost:7900/mcp", JwtBearerDefaults.AuthenticationScheme)]
    [TestCase("vairas-mcp-internal,https://localhost:7900/mcp", JwtBearerDefaults.AuthenticationScheme)]
    [TestCase(null, JwtBearerDefaults.AuthenticationScheme)]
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

        Assert.That(selector(http), Is.EqualTo(scheme));
    }

    [TestCase("Bearer not-a-token")]
    [TestCase("Basic dXNlcjpwYXNz")]
    public void A_request_without_a_readable_token_is_checked_by_the_scheme_of_a_person(string header)
    {
        using var provider = Services([]);
        var selector = provider
            .GetRequiredService<IOptionsMonitor<PolicySchemeOptions>>()
            .Get("McpEntry")
            .ForwardDefaultSelector!;
        var http = new DefaultHttpContext();
        http.Request.Headers.Authorization = header;
        Assert.That(selector(http), Is.EqualTo(JwtBearerDefaults.AuthenticationScheme));
    }

    [Test]
    public void The_MCP_catalogue_offers_exactly_the_read_and_preview_tools_as_read_only()
    {
        Assert.That(
            ReadPreviewCatalog.Tools.Select(tool => tool.Name),
            Is.EqualTo(ToolCatalog.All.Select(tool => tool.Name))
        );
        Expect.All(ReadPreviewCatalog.Tools, (Tool tool) =>
        {
            Assert.That(tool.Annotations!.ReadOnlyHint, Is.True);
            Assert.That(tool.Annotations.DestructiveHint, Is.False);
            Assert.That(tool.Annotations.OpenWorldHint, Is.False);
            Assert.That(tool.OutputSchema, Is.Not.Null);
            Assert.That(tool.Meta!["executionProfile"]!.GetValue<string>(), Is.EqualTo("PreviewOnlyV1"));
            Assert.That(tool.Meta["toolContractVersion"]!.GetValue<string>(), Is.EqualTo("chat-tools/1"));
        });
    }

    private static ServiceProvider Services(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new HostingEnvironment { EnvironmentName = "Testing" });
        services.AddBusiness().AddApi(configuration);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
