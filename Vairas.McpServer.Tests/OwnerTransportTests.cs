using System.Net;
using Microsoft.AspNetCore.Http;
using Vairas.McpServer.Business;
using Vairas.McpServer.Integrations;
using Xunit;

namespace Vairas.McpServer.Tests;

[Trait("Category", "Unit")]
public sealed class OwnerTransportTests
{
    private const string Origin = "https://owner.test/";

    [Fact]
    public async Task A_call_without_a_user_token_carries_the_workload_token_and_the_correlation_of_the_request()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json("""{"ok":true}"""));
        var context = new DefaultHttpContext();
        context.Items["CorrelationId"] = "request-17";
        var result = await Transport(http, context)
            .SendAsync(Origin, "internal/v1/check", HttpMethod.Post, new { SchoolId = 5 }, null, default);
        var call = Assert.Single(http.Calls);
        Assert.True(result.GetProperty("ok").GetBoolean());
        Assert.Equal("POST", call.Method);
        Assert.Equal("https://owner.test", call.Origin);
        Assert.Equal("/internal/v1/check", call.Path);
        Assert.Equal("workload-token", call.Bearer);
        Assert.Equal("request-17", call.Correlation);
        Assert.Equal(5, call.Json().GetProperty("schoolId").GetInt32());
    }

    [Fact]
    public async Task A_call_with_a_user_token_carries_that_token_and_its_own_correlation()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json("[]"));
        await Transport(http).SendAsync(Origin, "api/v1/items", HttpMethod.Get, null, "user-token", default);
        var call = Assert.Single(http.Calls);
        Assert.Equal("user-token", call.Bearer);
        Assert.Equal("", call.Body);
        Assert.True(Guid.TryParse(call.Correlation, out _));
    }

    [Theory]
    [InlineData(401, 401, "SESSION_INVALID")]
    [InlineData(403, 404, "RESOURCE_NOT_AVAILABLE")]
    [InlineData(404, 404, "RESOURCE_NOT_AVAILABLE")]
    [InlineData(409, 409, "OWNER_CONFLICT")]
    [InlineData(400, 422, "OWNER_INPUT_REJECTED")]
    [InlineData(422, 422, "OWNER_INPUT_REJECTED")]
    [InlineData(500, 503, "DEPENDENCY_UNAVAILABLE")]
    [InlineData(503, 503, "DEPENDENCY_UNAVAILABLE")]
    public async Task A_refusal_of_the_owner_becomes_the_refusal_of_its_kind(int answered, int expected, string code)
    {
        var http = new OwnerHttp(_ => new((HttpStatusCode)answered));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(expected, error.HttpStatus());
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task A_forbidden_answer_is_named_when_the_caller_asks_not_to_conceal_it()
    {
        var http = new OwnerHttp(_ => new(HttpStatusCode.Forbidden));
        var error = await Errors.ThrowsBusinessAsync(() =>
            Transport(http).SendAsync(Origin, "api/v1/users/me", HttpMethod.Get, null, "user-token", default, false)
        );
        Assert.IsType<ForbiddenException>(error);
        Assert.Equal("PROFILE_INACTIVE", error.Code);
    }

    [Theory]
    [InlineData(409, "RESOURCE_UNAVAILABLE")]
    [InlineData(422, "BUSINESS_RULE_REJECTED")]
    [InlineData(400, "VALIDATION_FAILED")]
    public async Task A_business_refusal_keeps_the_stable_code_of_the_owner(int answered, string ownerCode)
    {
        var http = new OwnerHttp(_ =>
            OwnerHttp.Json(new { code = ownerCode, title = "Not forwarded" }, (HttpStatusCode)answered)
        );
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(ownerCode, error.Data["ownerCode"]);
    }

    [Theory]
    [InlineData(409, "RESOURCE_CONFLICT", "RESOURCE_UNAVAILABLE")]
    [InlineData(422, "BUSINESS_RULE_REJECTED", "HARD_CONSTRAINT_VIOLATION")]
    [InlineData(400, "VALIDATION_FAILED", "QUERY_WINDOW_EXCEEDED")]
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
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(reason, error.Data["ownerCode"]);
    }

    [Theory]
    [InlineData("""{"code":"RESOURCE_CONFLICT","reason":"lower_case"}""")]
    [InlineData("""{"code":"RESOURCE_CONFLICT","reason":7}""")]
    [InlineData("""{"code":"RESOURCE_CONFLICT","reason":null}""")]
    public async Task A_reason_that_is_not_a_stable_code_leaves_the_code_of_the_kind(string body)
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(body, HttpStatusCode.Conflict));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal("RESOURCE_CONFLICT", error.Data["ownerCode"]);
    }

    [Theory]
    [InlineData("""{"code":"lower_case"}""")]
    [InlineData("""{"code":7}""")]
    [InlineData("""{"title":"No code"}""")]
    [InlineData("not json")]
    public async Task Anything_but_a_stable_code_is_not_forwarded(string body)
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(body, HttpStatusCode.Conflict));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal("OWNER_CONFLICT", error.Code);
        Assert.False(error.Data.Contains("ownerCode"));
    }

    [Fact]
    public async Task The_code_of_an_oversized_refusal_is_not_forwarded()
    {
        var body = "{\"code\":\"RESOURCE_UNAVAILABLE\",\"padding\":\"" + new string('x', 4096) + "\"}";
        var http = new OwnerHttp(_ => OwnerHttp.Json(body, HttpStatusCode.Conflict));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.False(error.Data.Contains("ownerCode"));
    }

    [Fact]
    public async Task An_answer_larger_than_512_KiB_is_refused()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json("\"" + new string('x', 524288) + "\""));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("OWNER_RESPONSE_TOO_LARGE", error.Code);
    }

    [Theory]
    [InlineData("""{"a":1,"a":2}""")]
    [InlineData("""[{"outer":{"b":1,"b":2}}]""")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task An_answer_that_is_not_unambiguous_JSON_is_refused(string body)
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(body));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("OWNER_RESPONSE_INVALID", error.Code);
    }

    [Fact]
    public async Task An_answer_nested_deeper_than_32_levels_is_refused()
    {
        var http = new OwnerHttp(_ => OwnerHttp.Json(new string('[', 40) + new string(']', 40)));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal("OWNER_RESPONSE_INVALID", error.Code);
    }

    [Fact]
    public async Task An_owner_that_does_not_answer_in_time_is_a_timeout()
    {
        var http = new OwnerHttp(_ => throw new TaskCanceledException());
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("OWNER_TIMEOUT", error.Code);
    }

    [Fact]
    public async Task A_cancelled_request_is_not_reported_as_a_timeout()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var http = new OwnerHttp(_ => OwnerHttp.Json("{}"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Transport(http).SendAsync(Origin, "api/v1/items", HttpMethod.Get, null, "user-token", cancelled.Token)
        );
    }

    [Fact]
    public async Task An_owner_that_cannot_be_reached_is_unavailable()
    {
        var http = new OwnerHttp(_ => throw new HttpRequestException("Synthetic connection failure"));
        var error = await Errors.ThrowsBusinessAsync(() => Send(http));
        Assert.Equal(503, error.HttpStatus());
        Assert.Equal("OWNER_UNAVAILABLE", error.Code);
    }

    private static Task Send(OwnerHttp http)
    {
        return Transport(http).SendAsync(Origin, "api/v1/items", HttpMethod.Get, null, "user-token", default);
    }

    private static OwnerTransport Transport(OwnerHttp http, HttpContext? context = null)
    {
        return new(http, new FixedWorkloadToken(), new HttpContextAccessor { HttpContext = context });
    }
}
