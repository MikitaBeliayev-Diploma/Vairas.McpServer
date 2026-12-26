using System.Net;
using System.Text;
using System.Text.Json;

namespace Vairas.McpServer.Tests;

/// <summary>
/// The owner services as one test sets them up, at the HTTP level: every request is recorded and answered by the
/// test. The adapters under test are the real ones.
/// </summary>
internal sealed class OwnerHttp(Func<OwnerHttp.Call, HttpResponseMessage> answer)
    : HttpMessageHandler,
        IHttpClientFactory
{
    public List<Call> Calls { get; } = [];

    public HttpClient CreateClient(string name)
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
        var call = new Call(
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

    internal sealed record Call(
        string Method,
        string Origin,
        string Path,
        string? Bearer,
        string Body,
        string? Correlation
    )
    {
        /// <summary>The fields of a form body, as a token endpoint receives them.</summary>
        public Dictionary<string, string> Form()
        {
            return Body.Split('&')
                .Select(pair => pair.Split('=', 2))
                .ToDictionary(
                    pair => Uri.UnescapeDataString(pair[0]),
                    pair => Uri.UnescapeDataString(pair[1].Replace('+', ' '))
                );
        }

        public JsonElement Json()
        {
            return JsonDocument.Parse(Body).RootElement;
        }
    }
}
