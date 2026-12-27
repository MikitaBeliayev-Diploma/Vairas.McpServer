namespace Vairas.McpServer.Tests.Infrastructure;

/// <summary>
/// The owner services as one test sets them up, at the HTTP level: every request is recorded and answered by the
/// test. The adapters under test are the real ones.
/// </summary>
internal sealed class OwnerHttp(Func<OwnerCall, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<OwnerCall> Calls { get; } = [];

    /// <summary>A client whose every request comes here.</summary>
    public HttpClient Client()
    {
        return new(this, false);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    public static HttpResponseMessage Json(object value, HttpStatusCode status = HttpStatusCode.OK)
    {
        return Json(JsonSerializer.Serialize(value), status);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        var call = new OwnerCall(
            request.Method.Method,
            request.RequestUri!.GetLeftPart(UriPartial.Authority),
            request.RequestUri.PathAndQuery,
            request.Headers.Authorization?.Parameter,
            body,
            request.Headers.TryGetValues("X-Correlation-ID", out var correlation) ? correlation.Single() : null
        );
        Calls.Add(call);
        return answer(call);
    }
}
