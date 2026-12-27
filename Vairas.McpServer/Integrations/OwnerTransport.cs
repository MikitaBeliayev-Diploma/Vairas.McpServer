using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Vairas.McpServer.Business;

namespace Vairas.McpServer.Integrations;

public sealed class OwnerTransport(IHttpClientFactory clients, IWorkloadTokens workload, IHttpContextAccessor context)
{
    public async Task<JsonElement> SendAsync(
        string origin,
        string path,
        HttpMethod method,
        object? body,
        string? userBearer,
        CancellationToken ct,
        bool concealForbidden = true
    )
    {
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(new Uri(origin), path));
            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                userBearer ?? await workload.GetAsync(ct)
            );
            request.Headers.Add(
                "X-Correlation-ID",
                context.HttpContext?.Items["CorrelationId"]?.ToString() ?? Guid.NewGuid().ToString("D")
            );
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Wire.Json);
            }

            using var response = await clients
                .CreateClient("owners")
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw await Refusal(response, ct)
                    ?? (int)response.StatusCode switch
                    {
                        401 => new UnauthorizedException("SESSION_INVALID"),
                        403 when !concealForbidden => new ForbiddenException("PROFILE_INACTIVE"),
                        403 or 404 => McpErrors.Missing(),
                        409 => McpErrors.Conflict("OWNER_CONFLICT"),
                        400 or 422 => new UnprocessableEntityException("OWNER_INPUT_REJECTED"),
                        _ => McpErrors.Dependency(),
                    };
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var bytes = new MemoryStream();
            var buffer = new byte[8192];
            for (
                var length = await stream.ReadAsync(buffer, ct);
                length != 0;
                length = await stream.ReadAsync(buffer, ct)
            )
            {
                if (bytes.Length + length > 524288)
                {
                    throw McpErrors.Dependency("OWNER_RESPONSE_TOO_LARGE");
                }

                await bytes.WriteAsync(buffer.AsMemory(0, length), ct);
            }
            using var document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
            ValidateObject(document.RootElement);
            return document.RootElement.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw McpErrors.Dependency("OWNER_TIMEOUT");
        }
        catch (HttpRequestException)
        {
            throw McpErrors.Dependency("OWNER_UNAVAILABLE");
        }
        catch (JsonException)
        {
            throw McpErrors.Dependency("OWNER_RESPONSE_INVALID");
        }
    }

    /// <summary>
    /// A business refusal (400, 409, 422) keeps the owner's stable machine code, so the assistant can tell the person why.
    /// An owner that answers the kind of the refusal in <c>code</c> names what exactly was refused in <c>reason</c>; that is
    /// the code kept. Owner codes never identify another school's data; the response text itself is not forwarded.
    /// </summary>
    private static async Task<BusinessException?> Refusal(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        if (status is not (400 or 409 or 422))
        {
            return null;
        }

        BusinessException refusal =
            status == 409
                ? McpErrors.Conflict("OWNER_CONFLICT")
                : new UnprocessableEntityException("OWNER_INPUT_REJECTED");
        try
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (text.Length <= 4096)
            {
                var problem = JsonDocument.Parse(text).RootElement;
                var ownerCode = StableCode(problem, "reason") ?? StableCode(problem, "code");
                if (ownerCode is not null)
                {
                    refusal.Data["ownerCode"] = ownerCode;
                }
            }
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or InvalidOperationException) { }
        return refusal;
    }

    private static string? StableCode(JsonElement problem, string name) =>
        problem.ValueKind == JsonValueKind.Object
        && problem.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
        && System.Text.RegularExpressions.Regex.IsMatch(value.GetString()!, "^[A-Z][A-Z_]{2,63}$")
            ? value.GetString()
            : null;

    private static void ValidateObject(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            if (properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
            {
                throw McpErrors.Dependency("OWNER_RESPONSE_INVALID");
            }

            foreach (var property in properties)
            {
                ValidateObject(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                ValidateObject(item);
            }
        }
    }
}
