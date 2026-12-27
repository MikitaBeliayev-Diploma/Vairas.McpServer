namespace Vairas.McpServer.Tests.Api;

[Category("Integration")]
public sealed class ProtocolTests
{
    [Test]
    public async Task Duplicate_JSON_and_server_deadline_are_enforced_before_disclosure()
    {
        await using var factory = new McpFactory { ToolSeconds = 1 };
        using var http = factory.Http();
        await using var client = await factory.Sdk(http);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Authorization = new("Bearer", factory.Token());
        request.Content = new StringContent(
            "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"get_my_enrollments\",\"arguments\":{\"x\":1,\"x\":2}}}",
            Encoding.UTF8,
            "application/json"
        );
        using var response = await http.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(factory.Owners.Reads(), Is.EqualTo(0));
        factory.Owners.AnswerReads(before: ct => Task.Delay(Timeout.Infinite, ct));
        var result = await client.CallToolAsync("get_my_enrollments");
        Assert.That(result.IsError, Is.True);
        Assert.That(result.StructuredContent, Is.Null);
        Assert.That(result.Content.OfType<TextContentBlock>().Single().Text, Does.Contain("TOOL_TIMEOUT"));
    }

    [Test]
    public async Task Actual_SDK_discovers_exactly_seven_stateless_read_preview_tools_and_structured_results()
    {
        await using var factory = new McpFactory();
        using var http = factory.Http();
        await using var client = await factory.Sdk(http);
        var tools = await client.ListToolsAsync();
        Assert.That(tools.Count, Is.EqualTo(7));
        Assert.That(tools.Select(t => t.Name).Order(), Is.EqualTo(ToolCatalog.All.Select(t => t.Name).Order()));
        Expect.All(tools, t =>
        {
            Assert.That(t.ProtocolTool.Annotations!.ReadOnlyHint, Is.True);
            Assert.That(t.ProtocolTool.Annotations.DestructiveHint, Is.False);
            Assert.That(t.ProtocolTool.OutputSchema, Is.Not.Null);
        });
        var result = await client.CallToolAsync("get_my_enrollments");
        Assert.That(result.IsError == true, Is.False);
        Assert.That(result.StructuredContent, Is.Not.Null);
        Assert.That(result.StructuredContent!.Value.GetProperty("enrollments").GetArrayLength(), Is.EqualTo(0));
        Assert.That(factory.Owners.Admissions(), Is.EqualTo(2));
        if (Environment.GetEnvironmentVariable("VAIRAS_MCP_EXPORT_CONTRACTS") == "on")
        {
            var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../api"));
            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(
                Path.Combine(directory, "tools.json"),
                JsonSerializer.Serialize(
                    new
                    {
                        toolContractVersion = "chat-tools/1",
                        executionProfile = "PreviewOnlyV1",
                        tools = tools.Select(t => t.ProtocolTool),
                    },
                    new JsonSerializerOptions { WriteIndented = true }
                )
            );
        }
    }

    [TestCase("audience")]
    [TestCase("actor")]
    [TestCase("binding")]
    public async Task Wrong_audience_actor_and_duplicate_identity_binding_are_denied_before_dispatch(string variant)
    {
        await using var factory = new McpFactory();
        using var http = factory.Http();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Authorization = new("Bearer", factory.Token(variant));
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(factory.Owners.Reads(), Is.EqualTo(0));
    }

    [TestCase("scope")]
    [TestCase("school")]
    [TestCase("extra")]
    [TestCase("missing")]
    [TestCase("unknown")]
    [TestCase("revoked")]
    [TestCase("membership")]
    public async Task Tool_errors_are_safe_and_never_execute_a_business_command(string variant)
    {
        await using var factory = new McpFactory();
        using var http = factory.Http();
        if (variant == "revoked")
        {
            factory.Owners.RevokeSession();
        }

        if (variant == "membership")
        {
            factory.Owners.AnswerAccess(allowed: false);
        }

        await using var client = await factory.Sdk(
            http,
            factory.Token(scope: variant == "scope" ? "mcp.context.read" : null)
        );
        var name =
            variant == "unknown" ? "create_lesson_booking"
            : variant == "missing" ? "get_my_lessons"
            : "get_my_enrollments";
        var args = variant switch
        {
            "school" => new Dictionary<string, object?> { ["schoolId"] = Guid.NewGuid().ToString() },
            "extra" => new Dictionary<string, object?> { ["url"] = "private-sentinel" },
            _ => new Dictionary<string, object?>(),
        };
        var result = await client.CallToolAsync(name, args);
        Assert.That(result.IsError, Is.True);
        Assert.That(result.StructuredContent, Is.Null);
        Assert.That(result.Content.OfType<TextContentBlock>().Single().Text, Does.Not.Contain("private-sentinel"));
        Assert.That(factory.Owners.Reads(), Is.EqualTo(0));
    }

    [Test]
    public async Task Access_change_during_owner_read_prevents_disclosure_and_cancellation_reaches_owner()
    {
        await using var factory = new McpFactory();
        using var http = factory.Http();
        await using var client = await factory.Sdk(http);
        factory.Owners.AnswerReads(before: _ =>
        {
            factory.Owners.AnswerAccess(stamp: 'b');
            return Task.CompletedTask;
        });
        var result = await client.CallToolAsync("get_my_enrollments");
        Assert.That(result.IsError, Is.True);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        factory.Owners.AnswerReads(before: async ct =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            finally
            {
                cancelled.TrySetResult();
            }
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        await Expect.CatchAsync<OperationCanceledException>(() =>
            client.CallToolAsync("get_my_enrollments", cancellationToken: timeout.Token).AsTask()
        );
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task Browser_origin_anonymous_and_legacy_SSE_do_not_offer_an_alternate_entry()
    {
        await using var factory = new McpFactory();
        using var http = factory.Http();
        using var anonymous = await http.PostAsync("/mcp", new StringContent("{}", Encoding.UTF8, "application/json"));
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Add("Origin", "https://localhost:4200");
        request.Headers.Authorization = new("Bearer", factory.Token());
        request.Content = new StringContent("{}");
        using var origin = await http.SendAsync(request);
        Assert.That(origin.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var legacy = await http.GetAsync("/sse");
        Assert.That(legacy.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
