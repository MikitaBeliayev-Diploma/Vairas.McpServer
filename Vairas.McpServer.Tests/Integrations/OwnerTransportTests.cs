namespace Vairas.McpServer.Tests.Integrations;

[Category("Unit")]
public sealed class OwnerTransportTests
{
    private const string Origin = "https://owner.test/";

    [Test]
    public async Task A_call_without_a_user_token_carries_the_workload_token_and_the_correlation_of_the_request()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json("""{"ok":true}"""));
        var context = new DefaultHttpContext();
        context.Items["CorrelationId"] = "request-17";
        var result = await Transport(http, context)
            .SendAsync(Origin, "internal/v1/check", HttpMethod.Post, new { SchoolId = 5 }, null, default);
        var call = Expect.Single(http.Calls);
        Assert.That(result.GetProperty("ok").GetBoolean(), Is.True);
        Assert.That(call.Method, Is.EqualTo("POST"));
        Assert.That(call.Origin, Is.EqualTo("https://owner.test"));
        Assert.That(call.Path, Is.EqualTo("/internal/v1/check"));
        Assert.That(call.Bearer, Is.EqualTo("workload-token"));
        Assert.That(call.Correlation, Is.EqualTo("request-17"));
        Assert.That(call.Json().GetProperty("schoolId").GetInt32(), Is.EqualTo(5));
    }

    [Test]
    public async Task A_call_with_a_user_token_carries_that_token_and_its_own_correlation()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json("[]"));
        await Transport(http).SendAsync(Origin, "api/v1/items", HttpMethod.Get, null, "user-token", default);
        var call = Expect.Single(http.Calls);
        Assert.That(call.Bearer, Is.EqualTo("user-token"));
        Assert.That(call.Body, Is.EqualTo(""));
        Assert.That(Guid.TryParse(call.Correlation, out _), Is.True);
    }

    [TestCase(401, 401, "SESSION_INVALID")]
    [TestCase(403, 404, "RESOURCE_NOT_AVAILABLE")]
    [TestCase(404, 404, "RESOURCE_NOT_AVAILABLE")]
    [TestCase(409, 409, "OWNER_CONFLICT")]
    [TestCase(400, 422, "OWNER_INPUT_REJECTED")]
    [TestCase(422, 422, "OWNER_INPUT_REJECTED")]
    [TestCase(500, 503, "DEPENDENCY_UNAVAILABLE")]
    [TestCase(503, 503, "DEPENDENCY_UNAVAILABLE")]
    public async Task A_refusal_of_the_owner_becomes_the_refusal_of_its_kind(int answered, int expected, string code)
    {
        var http = new OwnerHttp(_ => new((HttpStatusCode)answered));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.HttpStatus(), Is.EqualTo(expected));
        Assert.That(error.Reason.Code, Is.EqualTo(code));
    }

    [Test]
    public async Task A_forbidden_answer_is_named_when_the_caller_asks_not_to_conceal_it()
    {
        var http = new OwnerHttp(_ => new(HttpStatusCode.Forbidden));
        var error = await Expect.ThrowsBusinessAsync(() =>
            Transport(http).SendAsync(Origin, "api/v1/users/me", HttpMethod.Get, null, "user-token", default, false)
        );
        Assert.That(error, Is.TypeOf<ForbiddenException>());
        Assert.That(error.Reason.Code, Is.EqualTo("PROFILE_INACTIVE"));
    }

    [TestCase(409, "RESOURCE_UNAVAILABLE")]
    [TestCase(422, "BUSINESS_RULE_REJECTED")]
    [TestCase(400, "VALIDATION_FAILED")]
    public async Task A_business_refusal_keeps_the_stable_code_of_the_owner(int answered, string ownerCode)
    {
        var http = new OwnerHttp(_ =>
            OwnerHttp.Json(new { code = ownerCode, title = "Not forwarded" }, (HttpStatusCode)answered)
        );
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.OwnerCode, Is.EqualTo(ownerCode));
    }

    [TestCase(409, "RESOURCE_CONFLICT", "RESOURCE_UNAVAILABLE")]
    [TestCase(422, "BUSINESS_RULE_REJECTED", "HARD_CONSTRAINT_VIOLATION")]
    [TestCase(400, "VALIDATION_FAILED", "QUERY_WINDOW_EXCEEDED")]
    public async Task A_business_refusal_that_names_its_reason_keeps_the_reason_and_not_the_kind(
        int answered,
        string kind,
        string reason
    )
    {
        var http = new OwnerHttp(_ =>
            OwnerHttp.Json(
                new
                {
                    code = kind,
                    reason,
                    title = "Not forwarded",
                },
                (HttpStatusCode)answered
            )
        );
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.OwnerCode, Is.EqualTo(reason));
    }

    [TestCase("""{"code":"RESOURCE_CONFLICT","reason":"lower_case"}""")]
    [TestCase("""{"code":"RESOURCE_CONFLICT","reason":7}""")]
    [TestCase("""{"code":"RESOURCE_CONFLICT","reason":null}""")]
    public async Task A_reason_that_is_not_a_stable_code_leaves_the_code_of_the_kind(string body)
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(body, HttpStatusCode.Conflict));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.OwnerCode, Is.EqualTo("RESOURCE_CONFLICT"));
    }

    [TestCase("""{"code":"lower_case"}""")]
    [TestCase("""{"code":7}""")]
    [TestCase("""{"title":"No code"}""")]
    [TestCase("not json")]
    public async Task Anything_but_a_stable_code_is_not_forwarded(string body)
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(body, HttpStatusCode.Conflict));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_CONFLICT"));
        Assert.That(error.Data.Contains("ownerCode"), Is.False);
    }

    [Test]
    public async Task The_code_of_an_oversized_refusal_is_not_forwarded()
    {
        var body = "{\"code\":\"RESOURCE_UNAVAILABLE\",\"padding\":\"" + new string('x', 4096) + "\"}";
        var http = new OwnerHttp(_ => OwnerHttp.Json(body, HttpStatusCode.Conflict));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.Data.Contains("ownerCode"), Is.False);
    }

    [Test]
    public async Task An_answer_larger_than_512_KiB_is_refused()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json("\"" + new string('x', 524288) + "\""));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_RESPONSE_TOO_LARGE"));
    }

    [TestCase("""{"a":1,"a":2}""")]
    [TestCase("""[{"outer":{"b":1,"b":2}}]""")]
    [TestCase("not json")]
    [TestCase("")]
    public async Task An_answer_that_is_not_unambiguous_JSON_is_refused(string body)
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(body));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_RESPONSE_INVALID"));
    }

    [Test]
    public async Task An_answer_nested_deeper_than_32_levels_is_refused()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(new string('[', 40) + new string(']', 40)));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_RESPONSE_INVALID"));
    }

    [Test]
    public async Task An_owner_that_does_not_answer_in_time_is_a_timeout()
    {
        var http = new OwnerHttp(_ => throw new TaskCanceledException());
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_TIMEOUT"));
    }

    [Test]
    public async Task A_cancelled_request_is_not_reported_as_a_timeout()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var http = new OwnerHttp(_ => OwnerHttp.Json("{}"));
        await Expect.CatchAsync<OperationCanceledException>(() =>
            Transport(http).SendAsync(Origin, "api/v1/items", HttpMethod.Get, null, "user-token", cancelled.Token)
        );
    }

    [Test]
    public async Task An_owner_that_cannot_be_reached_is_unavailable()
    {
        var http = new OwnerHttp(_ => throw new HttpRequestException("Synthetic connection failure"));
        var error = await Expect.ThrowsBusinessAsync(() => Send(http));
        Assert.That(error.HttpStatus(), Is.EqualTo(503));
        Assert.That(error.Reason.Code, Is.EqualTo("OWNER_UNAVAILABLE"));
    }

    private static Task Send(OwnerHttp http)
    {
        return Transport(http).SendAsync(Origin, "api/v1/items", HttpMethod.Get, null, "user-token", default);
    }

    private static OwnerTransport Transport(OwnerHttp http, HttpContext? context = null)
    {
        return new(http.Client(), WorkloadTokenMocks.Fixed(), new HttpContextAccessor { HttpContext = context });
    }
}
