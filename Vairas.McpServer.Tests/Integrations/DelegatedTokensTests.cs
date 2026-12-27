namespace Vairas.McpServer.Tests.Integrations;

[Category("Unit")]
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

    [Test]
    public async Task The_exchange_names_the_owner_the_scope_and_the_school_of_the_person()
    {
        var http = new OwnerHttp(call => Reply(scope: call.Form()["scope"]));
        var token = await Tokens(http).ForOwnerAsync(Actor, "scheduling", "mcp.get_my_lessons", default);
        var call = Expect.Single(http.Calls);
        var form = call.Form();
        Assert.That(token, Is.EqualTo("delegated-token"));
        Assert.That(call.Origin, Is.EqualTo("https://localhost:7100"));
        Assert.That(call.Path, Is.EqualTo("/connect/token"));
        Assert.That(form["grant_type"], Is.EqualTo("urn:ietf:params:oauth:grant-type:token-exchange"));
        Assert.That(form["client_id"], Is.EqualTo("mcp-server"));
        Assert.That(form["client_secret"], Is.EqualTo("synthetic-secret"));
        Assert.That(form["subject_token"], Is.EqualTo("user-token"));
        Assert.That(form["subject_token_type"], Is.EqualTo(AccessTokenType));
        Assert.That(form["resource"], Is.EqualTo("https://localhost:7300/"));
        Assert.That(form["scope"], Is.EqualTo("mcp.get_my_lessons"));
        Assert.That(form["school_id"], Is.EqualTo(Actor.SchoolId.ToString("D")));
    }

    [TestCase("scheduling", "mcp.get_my_enrollments")]
    [TestCase("scheduling", "lessons.write")]
    [TestCase("document-management", "mcp.get_my_lessons")]
    public async Task A_scope_the_owner_does_not_offer_is_refused_without_a_call(string owner, string scope)
    {
        var http = new OwnerHttp(_ => Reply(scope: scope));
        var error = await Expect.ThrowsBusinessAsync(() => Tokens(http).ForOwnerAsync(Actor, owner, scope, default));
        Assert.That(error.HttpStatus(), Is.EqualTo(400));
        Assert.That(error.Reason.Code, Is.EqualTo("TOOL_NOT_ALLOWED"));
        Assert.That(http.Calls, Is.Empty);
    }

    [Test]
    public async Task An_owner_without_a_configured_resource_is_refused_without_a_call()
    {
        var options = new DependencyOptions();
        options.Resources.Remove("scheduling");
        var http = new OwnerHttp(_ => Reply(scope: "mcp.get_my_lessons"));
        var error = await Expect.ThrowsBusinessAsync(() =>
            new DelegatedTokens(http.Client(), options).ForOwnerAsync(
                Actor,
                "scheduling",
                "mcp.get_my_lessons",
                default
            )
        );
        Assert.That(error.Reason.Code, Is.EqualTo("TOOL_NOT_ALLOWED"));
        Assert.That(http.Calls, Is.Empty);
    }

    [TestCase("status")]
    [TestCase("type")]
    [TestCase("scope")]
    [TestCase("expired")]
    [TestCase("long")]
    [TestCase("issued")]
    [TestCase("blank")]
    [TestCase("null")]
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
        var error = await Expect.ThrowsBusinessAsync(() =>
            Tokens(http).ForOwnerAsync(Actor, "scheduling", scope, default)
        );
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("DELEGATION_REJECTED"));
    }

    private static DelegatedTokens Tokens(OwnerHttp http)
    {
        return new(http.Client(), new DependencyOptions { ClientSecret = "synthetic-secret" });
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
