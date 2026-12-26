using System.Net;
using Vairas.McpServer.Business;
using Vairas.McpServer.Configuration.Options;
using Vairas.McpServer.Integrations;
using Xunit;

namespace Vairas.McpServer.Tests;

[Trait("Category", "Unit")]
public sealed class DelegatedTokensTests
{
    private const string AccessTokenType = "urn:ietf:params:oauth:token-type:access_token";

    private static readonly McpActor Actor = new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        "user-token",
        DateTimeOffset.MaxValue,
        Guid.NewGuid(),
        []
    );

    [Fact]
    public async Task The_exchange_names_the_owner_the_scope_and_the_school_of_the_person()
    {
        var http = new OwnerHttp(call => Reply(scope: call.Form()["scope"]));
        var token = await Tokens(http).ForOwnerAsync(Actor, "scheduling", "mcp.get_my_lessons", default);
        var call = Assert.Single(http.Calls);
        var form = call.Form();
        Assert.Equal("delegated-token", token);
        Assert.Equal("https://localhost:7100", call.Origin);
        Assert.Equal("/connect/token", call.Path);
        Assert.Equal("urn:ietf:params:oauth:grant-type:token-exchange", form["grant_type"]);
        Assert.Equal("mcp-server", form["client_id"]);
        Assert.Equal("synthetic-secret", form["client_secret"]);
        Assert.Equal("user-token", form["subject_token"]);
        Assert.Equal(AccessTokenType, form["subject_token_type"]);
        Assert.Equal("https://localhost:7300/", form["resource"]);
        Assert.Equal("mcp.get_my_lessons", form["scope"]);
        Assert.Equal(Actor.SchoolId.ToString("D"), form["school_id"]);
    }

    [Theory]
    [InlineData("scheduling", "mcp.get_my_enrollments")]
    [InlineData("scheduling", "lessons.write")]
    [InlineData("document-management", "mcp.get_my_lessons")]
    public async Task A_scope_the_owner_does_not_offer_is_refused_without_a_call(string owner, string scope)
    {
        var http = new OwnerHttp(_ => Reply(scope: scope));
        var error = await Errors.ThrowsBusinessAsync(() => Tokens(http).ForOwnerAsync(Actor, owner, scope, default));
        Assert.Equal(400, error.HttpStatus());
        Assert.Equal("TOOL_NOT_ALLOWED", error.Code);
        Assert.Empty(http.Calls);
    }

    [Fact]
    public async Task An_owner_without_a_configured_resource_is_refused_without_a_call()
    {
        var options = new DependencyOptions();
        options.Resources.Remove("scheduling");
        var http = new OwnerHttp(_ => Reply(scope: "mcp.get_my_lessons"));
        var error = await Errors.ThrowsBusinessAsync(() =>
            new DelegatedTokens(http, options).ForOwnerAsync(Actor, "scheduling", "mcp.get_my_lessons", default)
        );
        Assert.Equal("TOOL_NOT_ALLOWED", error.Code);
        Assert.Empty(http.Calls);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("type")]
    [InlineData("scope")]
    [InlineData("expired")]
    [InlineData("long")]
    [InlineData("issued")]
    [InlineData("blank")]
    [InlineData("null")]
    public async Task An_exchange_answer_the_server_cannot_rely_on_is_refused(string variant)
    {
        const string scope = "mcp.get_my_lessons";
        var http = new OwnerHttp(_ =>
            variant switch
            {
                "status" => new(HttpStatusCode.BadRequest),
                "type" => Reply(scope, type: "mac"),
                "scope" => Reply("mcp.find_available_lessons"),
                "expired" => Reply(scope, expiresIn: 0),
                "long" => Reply(scope, expiresIn: 61),
                "issued" => Reply(scope, issued: "urn:ietf:params:oauth:token-type:refresh_token"),
                "blank" => Reply(scope, token: " "),
                _ => OwnerHttp.Json("null"),
            }
        );
        var error = await Errors.ThrowsBusinessAsync(() =>
            Tokens(http).ForOwnerAsync(Actor, "scheduling", scope, default)
        );
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("DELEGATION_REJECTED", error.Code);
    }

    private static DelegatedTokens Tokens(OwnerHttp http)
    {
        return new(http, new DependencyOptions { ClientSecret = "synthetic-secret" });
    }

    private static HttpResponseMessage Reply(
        string scope,
        string token = "delegated-token",
        string type = "Bearer",
        int expiresIn = 30,
        string issued = AccessTokenType
    )
    {
        return OwnerHttp.Json(
            new
            {
                access_token = token,
                issued_token_type = issued,
                token_type = type,
                scope,
                expires_in = expiresIn,
            }
        );
    }
}
