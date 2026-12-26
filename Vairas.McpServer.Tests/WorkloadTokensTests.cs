using System.Net;
using Microsoft.Extensions.Time.Testing;
using Vairas.McpServer.Configuration.Options;
using Vairas.McpServer.Integrations;
using Xunit;

namespace Vairas.McpServer.Tests;

[Trait("Category", "Unit")]
public sealed class WorkloadTokensTests
{
    private static readonly DependencyOptions Options = new() { ClientSecret = "synthetic-secret" };

    [Fact]
    public async Task The_token_is_asked_for_with_the_client_credentials_of_the_MCP_server()
    {
        var http = new OwnerHttp(_ => Reply());
        using var tokens = new WorkloadTokens(http, Options, new FakeTimeProvider());
        Assert.Equal("issued-1", await tokens.GetAsync(default));
        var call = Assert.Single(http.Calls);
        var form = call.Form();
        Assert.Equal("POST", call.Method);
        Assert.Equal("https://localhost:7100", call.Origin);
        Assert.Equal("/connect/token", call.Path);
        Assert.Null(call.Bearer);
        Assert.Equal("client_credentials", form["grant_type"]);
        Assert.Equal("mcp-server", form["client_id"]);
        Assert.Equal("synthetic-secret", form["client_secret"]);
        Assert.Equal("identity.validate school.assistant.read", form["scope"]);
    }

    [Fact]
    public async Task The_token_is_reused_until_30_seconds_before_it_expires()
    {
        var issued = 0;
        var http = new OwnerHttp(_ => Reply(token: "issued-" + ++issued, expiresIn: 120));
        var clock = new FakeTimeProvider();
        using var tokens = new WorkloadTokens(http, Options, clock);
        Assert.Equal("issued-1", await tokens.GetAsync(default));
        clock.Advance(TimeSpan.FromSeconds(89));
        Assert.Equal("issued-1", await tokens.GetAsync(default));
        Assert.Single(http.Calls);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("issued-2", await tokens.GetAsync(default));
        Assert.Equal(2, http.Calls.Count);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("type")]
    [InlineData("blank")]
    [InlineData("short")]
    [InlineData("long")]
    [InlineData("scope")]
    [InlineData("null")]
    public async Task A_token_answer_the_server_cannot_rely_on_is_refused_and_not_kept(string variant)
    {
        var first = true;
        var http = new OwnerHttp(_ =>
        {
            if (!first)
            {
                return Reply();
            }

            first = false;
            return variant switch
            {
                "status" => new(HttpStatusCode.BadRequest),
                "type" => Reply(type: "mac"),
                "blank" => Reply(token: " "),
                "short" => Reply(expiresIn: 30),
                "long" => Reply(expiresIn: 3601),
                "scope" => Reply(scope: "identity.validate"),
                _ => OwnerHttp.Json("null"),
            };
        });
        using var tokens = new WorkloadTokens(http, Options, new FakeTimeProvider());
        var error = await Errors.ThrowsBusinessAsync(() => tokens.GetAsync(default));
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("WORKLOAD_TOKEN_REJECTED", error.Code);
        Assert.Equal("issued-1", await tokens.GetAsync(default));
    }

    [Fact]
    public async Task A_token_with_more_scopes_than_asked_for_and_another_case_of_the_type_is_accepted()
    {
        var http = new OwnerHttp(_ => Reply(type: "bearer", scope: "school.assistant.read extra identity.validate"));
        using var tokens = new WorkloadTokens(http, Options, new FakeTimeProvider());
        Assert.Equal("issued-1", await tokens.GetAsync(default));
    }

    private static HttpResponseMessage Reply(
        string token = "issued-1",
        string type = "Bearer",
        int expiresIn = 300,
        string scope = "identity.validate school.assistant.read"
    )
    {
        return OwnerHttp.Json(
            new
            {
                access_token = token,
                token_type = type,
                expires_in = expiresIn,
                scope,
            }
        );
    }
}
