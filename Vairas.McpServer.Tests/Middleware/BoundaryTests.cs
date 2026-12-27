namespace Vairas.McpServer.Tests.Middleware;

[Category("Unit")]
public sealed class BoundaryTests
{
    [TestCase("203.0.113.7", false, null, 403)]
    [TestCase(null, false, null, 403)]
    [TestCase("203.0.113.7", true, "https://evil.example", 403)]
    [TestCase("127.0.0.1", false, "https://evil.example", 403)]
    [TestCase("203.0.113.7", true, null, 200)]
    [TestCase("127.0.0.1", false, null, 200)]
    public async Task Only_HTTPS_or_loopback_requests_without_a_browser_origin_pass(
        string? remote,
        bool https,
        string? origin,
        int expected
    )
    {
        var http = Request("/mcp", remote, https);
        if (origin is not null)
        {
            http.Request.Headers.Origin = origin;
        }

        var passed = await Invoke(http);
        Assert.That(http.Response.StatusCode, Is.EqualTo(expected));
        Assert.That(passed, Is.EqualTo(expected == 200));
    }

    [Test]
    public async Task A_health_probe_passes_over_cleartext_from_anywhere()
    {
        var http = Request("/health/ready", "203.0.113.7", https: false);
        Assert.That(await Invoke(http), Is.True);
        Assert.That(http.Response.StatusCode, Is.EqualTo(200));
    }

    [Test]
    public async Task A_well_formed_correlation_is_kept_for_the_request_and_the_answer()
    {
        var http = Request("/mcp");
        http.Request.Headers["X-Correlation-ID"] = "trace-17.a_b";
        await Invoke(http);
        Assert.That(http.TraceIdentifier, Is.EqualTo("trace-17.a_b"));
        Assert.That(http.Response.Headers["X-Correlation-ID"], Is.EqualTo("trace-17.a_b"));
    }

    [Test]
    public async Task The_correlation_of_the_request_follows_a_call_to_an_owning_service()
    {
        var http = Request("/mcp");
        http.Request.Headers["X-Correlation-ID"] = "trace-17.a_b";
        var owner = new OwnerHttp(_ => OwnerHttp.Json("{}"));
        var transport = new OwnerTransport(
            owner.Client(),
            WorkloadTokenMocks.Fixed(),
            new HttpContextAccessor { HttpContext = http }
        );
        await new RequestBoundaryMiddleware(
            async context =>
                await transport.SendAsync(
                    "https://owner.test/",
                    "api/v1/items",
                    HttpMethod.Get,
                    null,
                    "user-token",
                    context.RequestAborted
                ),
            NullLogger<RequestBoundaryMiddleware>.Instance
        ).InvokeAsync(http);
        Assert.That(Expect.Single(owner.Calls).Correlation, Is.EqualTo("trace-17.a_b"));
    }

    [TestCase("has space")]
    [TestCase("")]
    [TestCase("first,second")]
    public async Task Any_other_correlation_is_replaced_by_a_new_one(string incoming)
    {
        var http = Request("/mcp");
        http.Request.Headers["X-Correlation-ID"] = incoming.Split(',');
        await Invoke(http);
        Assert.That(Guid.TryParse(http.TraceIdentifier, out _), Is.True);
        Assert.That(http.Response.Headers["X-Correlation-ID"], Is.EqualTo(http.TraceIdentifier));
    }

    [TestCase("""{"method":"tools/call","method":"tools/list"}""")]
    [TestCase("""{"params":[{"a":1,"a":2}]}""")]
    [TestCase("""{"method":""")]
    public async Task An_MCP_body_that_is_not_unambiguous_JSON_is_refused_before_the_server_reads_it(string body)
    {
        var http = Request("/mcp", body: body);
        Assert.That(await Invoke(http), Is.False);
        Assert.That(http.Response.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public async Task A_valid_MCP_body_reaches_the_server_from_its_first_byte()
    {
        const string body = """{"method":"tools/list","params":[{"a":1},{"a":2}]}""";
        var http = Request("/mcp", body: body);
        string? seen = null;
        await new RequestBoundaryMiddleware(
            async context => seen = await new StreamReader(context.Request.Body).ReadToEndAsync(),
            NullLogger<RequestBoundaryMiddleware>.Instance
        ).InvokeAsync(http);
        Assert.That(seen, Is.EqualTo(body));
    }

    [Test]
    public async Task A_failure_behind_the_boundary_is_answered_as_unavailable_without_details()
    {
        var http = Request("/mcp");
        await new RequestBoundaryMiddleware(
            _ => throw new InvalidOperationException("Synthetic secret detail"),
            NullLogger<RequestBoundaryMiddleware>.Instance
        ).InvokeAsync(http);
        Assert.That(http.Response.StatusCode, Is.EqualTo(503));
    }

    [Test]
    public async Task A_request_the_client_abandoned_is_aborted_and_not_answered()
    {
        using var abandoned = new CancellationTokenSource();
        var http = Request("/mcp");
        http.RequestAborted = abandoned.Token;
        await abandoned.CancelAsync();
        await new RequestBoundaryMiddleware(
            context => Task.FromCanceled(context.RequestAborted),
            NullLogger<RequestBoundaryMiddleware>.Instance
        ).InvokeAsync(http);
        Assert.That(http.Response.StatusCode, Is.EqualTo(200));
    }

    private static async Task<bool> Invoke(HttpContext http)
    {
        var passed = false;
        await new RequestBoundaryMiddleware(
            _ =>
            {
                passed = true;
                return Task.CompletedTask;
            },
            NullLogger<RequestBoundaryMiddleware>.Instance
        ).InvokeAsync(http);
        return passed;
    }

    private static DefaultHttpContext Request(
        string path,
        string? remote = "127.0.0.1",
        bool https = true,
        string? body = null
    )
    {
        var http = new DefaultHttpContext();
        http.Request.Path = path;
        http.Request.Scheme = https ? "https" : "http";
        http.Connection.RemoteIpAddress = remote is null ? null : IPAddress.Parse(remote);
        if (body is not null)
        {
            http.Request.Method = "POST";
            http.Request.ContentType = "application/json; charset=utf-8";
            http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        }

        return http;
    }
}
