namespace Vairas.McpServer.Integrations;

/// <summary>
/// Sends one JSON request to a service that owns data and returns its JSON reply. A refusal becomes the exception
/// of its kind with a reason of this server; of what the owner wrote only its stable code is kept. A reply that is
/// too large, nested too deep or repeats a property name is treated as no reply.
/// </summary>
public sealed class OwnerTransport(HttpClient http, IWorkloadTokens workload, IHttpContextAccessor context)
{
    private const int ReadBufferBytes = 8192;

    // The fields of a problem response an owner names its refusal in.
    private const string ReasonField = "reason";
    private const string CodeField = "code";

    /// <summary>What a stable machine code looks like; anything else an owner wrote is not passed on.</summary>
    private static readonly Regex OwnerCode = new("^[A-Z][A-Z_]{2,63}$");

    /// <param name="userBearer">The token of the user the call is made for; without it the server calls as itself.</param>
    /// <param name="concealForbidden">
    /// Answer a call the owner forbids as if the resource did not exist, so that its existence is not revealed.
    /// </param>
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
                SecurityConstants.BearerScheme,
                userBearer ?? await workload.GetAsync(ct)
            );
            request.Headers.Add(ApiConstants.CorrelationIdHeader, OutgoingCorrelationId());
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: Wire.Json);
            }

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw await ToRefusalAsync(response, concealForbidden, ct);
            }

            var bytes = await ReadLimitedAsync(response, ct);
            using var document = JsonDocument.Parse(
                bytes,
                new JsonDocumentOptions { MaxDepth = IntegrationConstants.MaxJsonDepth }
            );
            RequireUniqueNames(document.RootElement);
            return document.RootElement.Clone();
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerTimeout);
        }
        catch (HttpRequestException)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerUnavailable);
        }
        catch (JsonException)
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
        }
    }

    /// <summary>The identifier of the request being served, so that one identifier follows the call through every service.</summary>
    private string OutgoingCorrelationId()
    {
        return context.HttpContext?.Items[ApiConstants.CorrelationIdItem]?.ToString() ?? Guid.NewGuid().ToString("D");
    }

    private static async Task<VairasBaseException> ToRefusalAsync(
        HttpResponseMessage response,
        bool concealForbidden,
        CancellationToken ct
    )
    {
        switch ((int)response.StatusCode)
        {
            case StatusCodes.Status401Unauthorized:
                return new UnauthorizedException(FailureReasons.SessionInvalid);
            case StatusCodes.Status403Forbidden when !concealForbidden:
                return new ForbiddenException(FailureReasons.ProfileInactive);
            case StatusCodes.Status403Forbidden or StatusCodes.Status404NotFound:
                return new NotFoundException(FailureReasons.ResourceNotAvailable);
            case StatusCodes.Status409Conflict:
                return new ConflictException(FailureReasons.OwnerConflict)
                {
                    OwnerCode = await ReadOwnerCodeAsync(response, ct),
                };
            case StatusCodes.Status400BadRequest or StatusCodes.Status422UnprocessableEntity:
                return new UnprocessableEntityException(FailureReasons.OwnerInputRejected)
                {
                    OwnerCode = await ReadOwnerCodeAsync(response, ct),
                };
            default:
                return new ServiceUnavailableException(FailureReasons.DependencyUnavailable);
        }
    }

    /// <summary>
    /// A business refusal (400, 409, 422) keeps the owner's stable machine code, so the assistant can tell the person
    /// why. An owner that answers the kind of the refusal in <c>code</c> names what exactly was refused in
    /// <c>reason</c>; that is the code kept. Owner codes never identify another school's data; the response text
    /// itself is not forwarded.
    /// </summary>
    private static async Task<string?> ReadOwnerCodeAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (text.Length > IntegrationConstants.MaxProblemLength)
            {
                return null;
            }

            var problem = JsonDocument.Parse(text).RootElement;
            return StableCode(problem, ReasonField) ?? StableCode(problem, CodeField);
        }
        catch (Exception exception)
            when (exception is JsonException or HttpRequestException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? StableCode(JsonElement problem, string name)
    {
        return
            problem.ValueKind == JsonValueKind.Object
            && problem.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String
            && OwnerCode.IsMatch(value.GetString()!)
            ? value.GetString()
            : null;
    }

    /// <summary>Reads the reply, but no more of it than the server is ready to keep in memory.</summary>
    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var bytes = new MemoryStream();
        var buffer = new byte[ReadBufferBytes];
        for (var length = await stream.ReadAsync(buffer, ct); length != 0; length = await stream.ReadAsync(buffer, ct))
        {
            if (bytes.Length + length > IntegrationConstants.MaxResponseBytes)
            {
                throw new ServiceUnavailableException(FailureReasons.OwnerResponseTooLarge);
            }

            await bytes.WriteAsync(buffer.AsMemory(0, length), ct);
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// A JSON object that names a property twice can be read differently by two readers. Such a reply is refused
    /// at every level of nesting.
    /// </summary>
    private static void RequireUniqueNames(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            if (properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
            {
                throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
            }

            foreach (var property in properties)
            {
                RequireUniqueNames(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                RequireUniqueNames(item);
            }
        }
    }
}
