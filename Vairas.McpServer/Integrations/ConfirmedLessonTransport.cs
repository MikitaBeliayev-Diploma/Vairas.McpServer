namespace Vairas.McpServer.Integrations;

/// <summary>
/// Sends a lesson action a person confirmed to Scheduling, or asks Scheduling what became of one. The action is
/// carried out only for the exact binding the token of the call was issued for, after the session and the access to
/// the school have been checked again. The answer is the receipt of the owner, never a guess: when the outcome is
/// not known, the call fails.
/// </summary>
public sealed class ConfirmedLessonTransport(
    HttpClient http,
    DependencyOptions options,
    McpOptions settings,
    OwnerTransport transport,
    TimeProvider clock
)
{
    private const int ReadBufferBytes = 4096;

    /// <summary>A token exchanged for one action of a user lives for a minute at most.</summary>
    private const int LongestDelegatedLifetimeSeconds = 60;

    private const int LongestLifetimeSeconds = 3600;

    // What Scheduling answers about an action.
    private const string Committed = "Committed";
    private const string Rejected = "Rejected";
    private const string Unknown = "Unknown";

    public async Task<LessonActionReceipt> CallAsync(
        string tool,
        LessonAction action,
        ClaimsPrincipal principal,
        string bearer,
        CancellationToken ct
    )
    {
        LessonActions.Validate(action);
        var destination =
            tool == IntegrationConstants.ResolveLessonActionTool
                ? await RecoveryDestinationAsync(principal, ct)
                : await ExecutionDestinationAsync(tool, action.Binding, principal, bearer, ct);
        return await SendAsync(action, destination, ct);
    }

    /// <summary>The chat service asks Scheduling directly, as a service; no user takes part.</summary>
    private async Task<LessonActionDestination> RecoveryDestinationAsync(
        ClaimsPrincipal principal,
        CancellationToken ct
    )
    {
        if (
            !principal.HasSubject(SecurityConstants.ChatBackendClient)
            || !principal.HasClaim(SecurityConstants.ScopeClaim, LessonActions.RecoveryScope)
        )
        {
            throw new ForbiddenException(FailureReasons.RecoveryDenied);
        }

        var token = await RequestTokenAsync(
            new()
            {
                ["grant_type"] = IntegrationConstants.ClientCredentialsGrant,
                ["scope"] = LessonActions.OwnerRecoveryScope,
            },
            ct
        );
        return new(
            options.Resources[IntegrationConstants.Scheduling],
            IntegrationConstants.LessonActionResolutionPath,
            token
        );
    }

    /// <summary>
    /// The action goes through the gateway with a token of the user, issued for this one action. Before that the
    /// session and the access to the school are checked once more, in this order.
    /// </summary>
    private async Task<LessonActionDestination> ExecutionDestinationAsync(
        string tool,
        LessonActionBinding binding,
        ClaimsPrincipal principal,
        string bearer,
        CancellationToken ct
    )
    {
        if (!settings.ConfirmedLessonActionsEnabled)
        {
            throw new ServiceUnavailableException(FailureReasons.LessonActionsDisabled);
        }

        if (
            LessonActions.Parse(principal, SecurityConstants.DelegationDepth) != binding
            || tool != LessonActions.Tool(binding.Kind)
        )
        {
            throw new ForbiddenException(FailureReasons.ActionBindingMismatch);
        }

        await RequireValidSessionAsync(binding, ct);
        await RequireSchoolAccessAsync(binding, ct);

        var token = await RequestTokenAsync(
            new()
            {
                ["grant_type"] = ReadPreviewDelegation.Grant,
                ["subject_token"] = bearer,
                ["subject_token_type"] = ReadPreviewDelegation.AccessTokenType,
                ["resource"] = options.Resources[IntegrationConstants.Scheduling],
                ["scope"] = LessonActions.Scope(binding.Kind),
                ["school_id"] = binding.SchoolId.ToString("D"),
            },
            ct
        );
        var path =
            binding.Kind == IntegrationConstants.BookingKind
                ? IntegrationConstants.ConfirmedBookingsPath
                : IntegrationConstants.ConfirmedReschedulingsPath;
        return new(options.BusinessApiBaseUrl, path, token);
    }

    private async Task RequireValidSessionAsync(LessonActionBinding binding, CancellationToken ct)
    {
        var session = await transport.SendAsync(
            options.AuthBaseUrl,
            IntegrationConstants.SessionValidationPath,
            HttpMethod.Post,
            new { identityId = binding.IdentityId, sessionId = binding.SessionId },
            null,
            ct
        );
        if (
            !session.GetProperty("active").GetBoolean()
            || session.GetProperty("identityId").GetGuid() != binding.IdentityId
            || session.GetProperty("sessionId").GetGuid() != binding.SessionId
            || session.GetProperty("validUntil").GetDateTimeOffset() <= clock.GetUtcNow()
        )
        {
            throw new UnauthorizedException(FailureReasons.SessionInvalid);
        }
    }

    private async Task RequireSchoolAccessAsync(LessonActionBinding binding, CancellationToken ct)
    {
        var access = await transport.SendAsync(
            options.SchoolBaseUrl,
            IntegrationConstants.AssistantAccessPath,
            HttpMethod.Post,
            new { schoolId = binding.SchoolId, actorUserId = binding.UserId },
            null,
            ct
        );
        if (
            !access.GetProperty("allowed").GetBoolean()
            || access.GetProperty("schoolId").GetGuid() != binding.SchoolId
            || access.GetProperty("actorUserId").GetGuid() != binding.UserId
            || access.GetProperty("validUntil").GetDateTimeOffset() <= clock.GetUtcNow()
        )
        {
            throw new NotFoundException(FailureReasons.ResourceNotAvailable);
        }
    }

    private async Task<LessonActionReceipt> SendAsync(
        LessonAction action,
        LessonActionDestination destination,
        CancellationToken ct
    )
    {
        var operationId = action.Binding.OperationId;
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(new Uri(destination.Origin), destination.Path)
        )
        {
            Content = JsonContent.Create(action, options: LessonActions.Json),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            SecurityConstants.BearerScheme,
            destination.Token
        );
        // The owner carries the operation out once, however many times it is sent.
        request.Headers.Add(IntegrationConstants.IdempotencyKeyHeader, operationId.ToString("D"));

        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        // Rejected commands are typed owner receipts, not a transport failure.
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Conflict)
        {
            throw new ServiceUnavailableException(FailureReasons.ExecutionOutcomeUnknown);
        }

        var receipt = JsonSerializer.Deserialize<LessonActionReceipt>(
            await ReadLimitedAsync(response, ct),
            LessonActions.Json
        ) ?? throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
        if (
            receipt.OperationId != operationId
            || receipt.Status is not (Committed or Rejected or Unknown)
            || receipt.Status == Committed && (receipt.LessonId is null || receipt.Version is null or < 1)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.OwnerResponseInvalid);
        }

        return receipt;
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var bytes = new MemoryStream();
        var buffer = new byte[ReadBufferBytes];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (bytes.Length + read > IntegrationConstants.MaxReceiptBytes)
            {
                throw new ServiceUnavailableException(FailureReasons.OwnerResponseTooLarge);
            }

            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// Asks Authentication for the token the action is sent with and checks that it is the one asked for: a bearer
    /// token with exactly the requested scope and, when exchanged for a user, a short life.
    /// </summary>
    private async Task<string> RequestTokenAsync(Dictionary<string, string> fields, CancellationToken ct)
    {
        fields["client_id"] = options.ClientId;
        fields["client_secret"] = options.ClientSecret;
        using var response = await http.PostAsync(
            new Uri(new Uri(options.AuthBaseUrl), IntegrationConstants.TokenPath),
            new FormUrlEncodedContent(fields),
            ct
        );
        if (!response.IsSuccessStatusCode)
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var reply = json.RootElement;
        if (
            reply.GetProperty("token_type").GetString() != SecurityConstants.BearerScheme
            || reply.GetProperty("scope").GetString() != fields["scope"]
            || reply.GetProperty("expires_in").GetInt32() is < 1 or > LongestLifetimeSeconds
        )
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        var exchanged = fields["grant_type"] != IntegrationConstants.ClientCredentialsGrant;
        if (
            exchanged
            && (
                reply.GetProperty("expires_in").GetInt32() > LongestDelegatedLifetimeSeconds
                || reply.GetProperty("issued_token_type").GetString() != ReadPreviewDelegation.AccessTokenType
            )
        )
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        return reply.GetProperty("access_token").GetString()
            ?? throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
    }
}
