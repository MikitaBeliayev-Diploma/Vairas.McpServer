namespace Vairas.McpServer.Tools;

/// <summary>
/// Answers one tool call. A failure never reaches the caller as an exception: it becomes an error result with a
/// stable code, and what happened is written to the log under the correlation identifier of the request.
/// </summary>
public sealed class ToolCallHandler(
    IHttpContextAccessor context,
    McpOptions options,
    IToolExecutor executor,
    ConfirmedLessonTransport lessonActions,
    ILogger<ToolCallHandler> logger
)
{
    /// <summary>The name written to the log for a tool the server does not have: the caller chose that text.</summary>
    private const string UnknownTool = "unknown";

    public async Task<CallToolResult> CallAsync(CallToolRequestParams? call, CancellationToken ct)
    {
        var http = context.HttpContext!;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct, http.RequestAborted);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.ToolSeconds));
        try
        {
            var isLessonAction =
                LessonActions.IsExecution(http.User) || http.User.HasSubject(SecurityConstants.ChatBackendClient);
            var output = isLessonAction
                ? await CallLessonActionAsync(http, call, deadline.Token)
                : await CallReadPreviewAsync(http, call, deadline.Token);
            return new()
            {
                StructuredContent = output,
                Content = [new TextContentBlock { Text = output.GetRawText() }],
            };
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested || http.RequestAborted.IsCancellationRequested)
        {
            // The caller went away; there is nobody to answer.
            throw;
        }
        catch (Exception exception)
        {
            return Failure(http, call?.Name, exception);
        }
    }

    private async Task<JsonElement> CallLessonActionAsync(
        HttpContext http,
        CallToolRequestParams? call,
        CancellationToken ct
    )
    {
        var action = Arguments(call).Deserialize<LessonAction>(LessonActions.Json)
            ?? throw new BadRequestException(FailureReasons.ValidationFailed);
        var receipt = await lessonActions.CallAsync(call!.Name, action, http.User, http.BearerToken(), ct);
        return Wire.Element(receipt);
    }

    private async Task<JsonElement> CallReadPreviewAsync(
        HttpContext http,
        CallToolRequestParams? call,
        CancellationToken ct
    )
    {
        var actor = ReadPreviewDelegation
            .Parse(http.User, SecurityConstants.DelegationDepth)
            .ToActor(http.BearerToken());
        return await executor.ExecuteAsync(call!.Name, Arguments(call), actor, ct);
    }

    private static JsonElement Arguments(CallToolRequestParams? call)
    {
        return Wire.Element(call?.Arguments ?? new Dictionary<string, JsonElement>());
    }

    private CallToolResult Failure(HttpContext http, string? tool, Exception exception)
    {
        var code = exception switch
        {
            VairasBaseException refusal => refusal.Reason.Code,
            OperationCanceledException => ApiErrorCodes.ToolTimeout,
            _ => ApiErrorCodes.ToolUnavailable,
        };
        logger.LogWarning(
            "Tool {Tool} failed: {Code}; correlation {CorrelationId}",
            ReadPreviewDelegation.Tools.Contains(tool, StringComparer.Ordinal) ? tool : UnknownTool,
            code,
            http.TraceIdentifier
        );
        var error = new ToolError(code, http.TraceIdentifier, (exception as VairasBaseException)?.OwnerCode);
        return new() { IsError = true, Content = [new TextContentBlock { Text = JsonSerializer.Serialize(error) }] };
    }
}
