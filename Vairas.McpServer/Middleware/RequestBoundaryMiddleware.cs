namespace Vairas.McpServer.Middleware;

/// <summary>
/// The first step of every request. It refuses a request that did not come the private way, gives the request its
/// correlation identifier, refuses a tool call whose JSON names a property twice, turns an unexpected failure into
/// an answer without details and writes one line about the request to the log.
/// </summary>
public sealed class RequestBoundaryMiddleware(RequestDelegate next, ILogger<RequestBoundaryMiddleware> logger)
{
    private static readonly Regex CorrelationId = new(ApiConstants.CorrelationIdPattern);

    public async Task InvokeAsync(HttpContext http)
    {
        if (!IsPrivateCall(http))
        {
            http.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var correlation = Correlate(http);
        var started = Stopwatch.GetTimestamp();
        try
        {
            if (IsToolCall(http) && !await HasUniquePropertyNamesAsync(http))
            {
                http.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            await next(http);
        }
        catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
        {
            http.Abort();
        }
        catch (Exception exception)
        {
            // Only the type is logged: the message of an exception can repeat a token or a part of the request.
            logger.LogError("MCP request failed with {ExceptionType}", exception.GetType().Name);
            if (http.Response.HasStarted)
            {
                http.Abort();
            }
            else
            {
                http.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            }
        }
        finally
        {
            logger.LogInformation(
                "MCP {Method} returned {StatusCode} in {ElapsedMs} ms; correlation {CorrelationId}",
                http.Request.Method,
                http.Response.StatusCode,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                correlation
            );
        }
    }

    /// <summary>
    /// The server is called by the chat service inside the private network. A request over clear text from another
    /// machine, or one a browser sent from a page, did not come that way. Health checks are answered to anyone.
    /// </summary>
    private static bool IsPrivateCall(HttpContext http)
    {
        if (http.Request.Path.StartsWithSegments(ApiConstants.HealthPathPrefix))
        {
            return true;
        }

        var remote = http.Connection.RemoteIpAddress;
        var remoteCleartext = !http.Request.IsHttps && (remote is null || !IPAddress.IsLoopback(remote));
        return !remoteCleartext && !http.Request.Headers.ContainsKey(ApiConstants.OriginHeader);
    }

    /// <summary>
    /// Keeps the identifier the caller sent when it looks like one, and makes a new one otherwise. The answer names
    /// it, and so do the calls to the owning services made while the request is served.
    /// </summary>
    private static string Correlate(HttpContext http)
    {
        var incoming = http.Request.Headers[ApiConstants.CorrelationIdHeader];
        var correlation =
            incoming.Count == 1 && CorrelationId.IsMatch(incoming[0]!) ? incoming[0]! : Guid.NewGuid().ToString("D");
        http.TraceIdentifier = correlation;
        http.Items[ApiConstants.CorrelationIdItem] = correlation;
        http.Response.Headers[ApiConstants.CorrelationIdHeader] = correlation;
        return correlation;
    }

    private static bool IsToolCall(HttpContext http)
    {
        return http.Request.Path == ApiConstants.McpPath
            && HttpMethods.IsPost(http.Request.Method)
            && http.Request.ContentType?.StartsWith(ApiConstants.JsonContentType, StringComparison.OrdinalIgnoreCase)
                == true;
    }

    /// <summary>
    /// Reads the body once to check it and leaves it ready to be read again. Two readers can understand a JSON
    /// object that names a property twice differently, so such a body is refused before anything acts on it.
    /// </summary>
    private static async Task<bool> HasUniquePropertyNamesAsync(HttpContext http)
    {
        http.Request.EnableBuffering(ApiConstants.MaxRequestBodyBytes, ApiConstants.MaxRequestBodyBytes);
        try
        {
            using var json = await JsonDocument.ParseAsync(
                http.Request.Body,
                new JsonDocumentOptions { MaxDepth = ApiConstants.MaxJsonDepth },
                http.RequestAborted
            );
            RequireUniqueNames(json.RootElement);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or IOException or InvalidOperationException)
        {
            return false;
        }
        finally
        {
            http.Request.Body.Position = 0;
        }
    }

    private static void RequireUniqueNames(JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in json.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new JsonException();
                }

                RequireUniqueNames(property.Value);
            }
        }
        else if (json.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in json.EnumerateArray())
            {
                RequireUniqueNames(value);
            }
        }
    }
}
