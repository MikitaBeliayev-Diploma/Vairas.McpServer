using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Vairas.McpServer.Tests;

[Trait("Category", "Unit")]
public sealed class BoundaryTests
{
    [Theory]
    [InlineData("203.0.113.7", false, null, 403)]
    [InlineData(null, false, null, 403)]
    [InlineData("203.0.113.7", true, "https://evil.example", 403)]
    [InlineData("127.0.0.1", false, "https://evil.example", 403)]
    [InlineData("203.0.113.7", true, null, 200)]
    [InlineData("127.0.0.1", false, null, 200)]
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
        Assert.Equal(expected, http.Response.StatusCode);
        Assert.Equal(expected == 200, passed);
    }

    [Fact]
    public async Task A_health_probe_passes_over_cleartext_from_anywhere()
    {
        var http = Request("/health/ready", "203.0.113.7", https: false);
        Assert.True(await Invoke(http));
        Assert.Equal(200, http.Response.StatusCode);
    }

    [Fact]
    public async Task A_well_formed_correlation_is_kept_for_the_request_and_the_answer()
    {
        var http = Request("/mcp");
        http.Request.Headers["X-Correlation-ID"] = "trace-17.a_b";
        await Invoke(http);
        Assert.Equal("trace-17.a_b", http.TraceIdentifier);
        Assert.Equal("trace-17.a_b", http.Response.Headers["X-Correlation-ID"]);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("")]
    [InlineData("first,second")]
    public async Task Any_other_correlation_is_replaced_by_a_new_one(string incoming)
    {
        var http = Request("/mcp");
        http.Request.Headers["X-Correlation-ID"] = incoming.Split(',');
        await Invoke(http);
        Assert.True(Guid.TryParse(http.TraceIdentifier, out _));
        Assert.Equal(http.TraceIdentifier, http.Response.Headers["X-Correlation-ID"]);
    }

    [Theory]
    [InlineData("""{"method":"tools/call","method":"tools/list"}""")]
    [InlineData("""{"params":[{"a":1,"a":2}]}""")]
    [InlineData("""{"method":""")]
    public async Task An_MCP_body_that_is_not_unambiguous_JSON_is_refused_before_the_server_reads_it(string body)
    {
        var http = Request("/mcp", body: body);
        Assert.False(await Invoke(http));
        Assert.Equal(400, http.Response.StatusCode);
    }

    [Fact]
    public async Task A_valid_MCP_body_reaches_the_server_from_its_first_byte()
    {
        const string body = """{"method":"tools/list","params":[{"a":1},{"a":2}]}""";
        var http = Request("/mcp", body: body);
        string? seen = null;
        await new Boundary(
            async context => seen = await new StreamReader(context.Request.Body).ReadToEndAsync(),
            NullLogger<Boundary>.Instance
        ).InvokeAsync(http);
        Assert.Equal(body, seen);
    }

    [Fact]
    public async Task A_failure_behind_the_boundary_is_answered_as_unavailable_without_details()
    {
        var http = Request("/mcp");
        await new Boundary(
            _ => throw new InvalidOperationException("Synthetic secret detail"),
            NullLogger<Boundary>.Instance
        ).InvokeAsync(http);
        Assert.Equal(503, http.Response.StatusCode);
    }

    [Fact]
    public async Task A_request_the_client_abandoned_is_aborted_and_not_answered()
    {
        using var abandoned = new CancellationTokenSource();
        var http = Request("/mcp");
        http.RequestAborted = abandoned.Token;
        await abandoned.CancelAsync();
        await new Boundary(
            context => Task.FromCanceled(context.RequestAborted),
            NullLogger<Boundary>.Instance
        ).InvokeAsync(http);
        Assert.Equal(200, http.Response.StatusCode);
    }

    private static async Task<bool> Invoke(HttpContext http)
    {
        var passed = false;
        await new Boundary(
            _ =>
            {
                passed = true;
                return Task.CompletedTask;
            },
            NullLogger<Boundary>.Instance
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
