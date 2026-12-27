namespace Vairas.McpServer.Tests.Integrations;

[Category("Unit")]
public sealed class WorkloadTokensTests
{
    private static readonly DependencyOptions Options = new() { ClientSecret = "synthetic-secret" };

    [Test]
    public async Task The_token_is_asked_for_with_the_client_credentials_of_the_MCP_server()
    {
        var http = new OwnerHttp(_ => Reply());
        using var tokens = new WorkloadTokens(Factory(http), Options, new FakeTimeProvider());
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("issued-1"));
        var call = Expect.Single(http.Calls);
        var form = call.Form();
        Assert.That(call.Method, Is.EqualTo("POST"));
        Assert.That(call.Origin, Is.EqualTo("https://localhost:7100"));
        Assert.That(call.Path, Is.EqualTo("/connect/token"));
        Assert.That(call.Bearer, Is.Null);
        Assert.That(form["grant_type"], Is.EqualTo("client_credentials"));
        Assert.That(form["client_id"], Is.EqualTo("mcp-server"));
        Assert.That(form["client_secret"], Is.EqualTo("synthetic-secret"));
        Assert.That(form["scope"], Is.EqualTo("identity.validate school.assistant.read"));
    }

    [Test]
    public async Task The_token_is_reused_until_30_seconds_before_it_expires()
    {
        var issued = 0;
        var http = new OwnerHttp(_ => Reply(token: "issued-" + ++issued, expiresIn: 120));
        var clock = new FakeTimeProvider();
        using var tokens = new WorkloadTokens(Factory(http), Options, clock);
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("issued-1"));
        clock.Advance(TimeSpan.FromSeconds(89));
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("issued-1"));
        Expect.Single(http.Calls);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("issued-2"));
        Assert.That(http.Calls.Count, Is.EqualTo(2));
    }

    [TestCase("status")]
    [TestCase("type")]
    [TestCase("blank")]
    [TestCase("short")]
    [TestCase("long")]
    [TestCase("scope")]
    [TestCase("null")]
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
        using var tokens = new WorkloadTokens(Factory(http), Options, new FakeTimeProvider());
        var error = await Expect.ThrowsBusinessAsync(() => tokens.GetAsync(default));
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("WORKLOAD_TOKEN_REJECTED"));
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("issued-1"));
    }

    [Test]
    public async Task A_token_with_more_scopes_than_asked_for_and_another_case_of_the_type_is_accepted()
    {
        var http = new OwnerHttp(_ => Reply(type: "bearer", scope: "school.assistant.read extra identity.validate"));
        using var tokens = new WorkloadTokens(Factory(http), Options, new FakeTimeProvider());
        Assert.That(await tokens.GetAsync(default), Is.EqualTo("issued-1"));
    }

    /// <summary>The factory the class asks for its client; the client it gets sends everything to the test.</summary>
    private static IHttpClientFactory Factory(OwnerHttp http)
    {
        var client = http.Client();
        return Mock.Of<IHttpClientFactory>(factory =>
            factory.CreateClient(IntegrationConstants.OwnersClientName) == client
        );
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
