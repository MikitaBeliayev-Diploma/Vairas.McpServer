namespace Vairas.McpServer.Tests.Infrastructure;

/// <summary>
/// Authentication, School Management and Scheduling as one confirmed lesson action meets them, at the HTTP level.
/// The variant names what goes wrong.
/// </summary>
internal sealed class TransportFixture : HttpMessageHandler
{
    public LessonAction Action { get; }
    public string Variant = "";
    public int Admissions,
        Commands;
    public Dictionary<string, string>? TokenFields;
    public string? OwnerBearer;

    public TransportFixture(string kind = "Booking")
    {
        var arguments = JsonSerializer.SerializeToElement(new { schoolId = Guid.NewGuid() });
        var source = JsonSerializer.SerializeToElement(new { revision = 1 });
        Action = new(
            new(
                arguments.GetProperty("schoolId").GetGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                kind,
                new('a', 64),
                LessonActions.Digest(kind, arguments, source)
            ),
            arguments,
            source
        );
    }

    public ClaimsPrincipal Principal(bool recovery = false)
    {
        var b = Action.Binding;
        return new(
            new ClaimsIdentity(
                recovery
                    ? [new Claim("sub", "chat-backend"), new("scope", LessonActions.RecoveryScope)]
                    : new[]
                    {
                        new Claim("sub", b.IdentityId.ToString()),
                        new("sid", b.SessionId.ToString()),
                        new("school_id", b.SchoolId.ToString()),
                        new("scope", LessonActions.Scope(b.Kind)),
                        new("vairas_delegation", LessonActions.Profile),
                        new(LessonActions.Claim, JsonSerializer.Serialize(b, LessonActions.Json)),
                        new("act", "{\"sub\":\"chat-backend\"}"),
                        new("exp", DateTimeOffset.UtcNow.AddSeconds(30).ToUnixTimeSeconds().ToString()),
                    },
                "fixture"
            )
        );
    }

    public ConfirmedLessonTransport Service(bool enabled = true)
    {
        var options = new DependencyOptions { ClientSecret = "synthetic-secret" };
        var http = new HttpClient(this, false);
        return new(
            http,
            options,
            new() { ConfirmedLessonActionsEnabled = enabled },
            new(http, WorkloadTokenMocks.Fixed("workload-admission-only"), new HttpContextAccessor()),
            TimeProvider.System
        );
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var b = Action.Binding;
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/connect/token")
        {
            TokenFields = (await request.Content!.ReadAsStringAsync(ct))
                .Split('&')
                .Select(p => p.Split('=', 2))
                .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new
                    {
                        access_token = "owner-specific-token",
                        token_type = Variant == "token" ? "invalid" : "Bearer",
                        scope = TokenFields["scope"],
                        expires_in = 30,
                        issued_token_type = "urn:ietf:params:oauth:token-type:access_token",
                    }
                ),
            };
        }
        if (path == "/internal/v1/sessions/validate")
        {
            Admissions++;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new
                    {
                        identityId = b.IdentityId,
                        sessionId = b.SessionId,
                        active = Variant != "session",
                        validUntil = DateTimeOffset.UtcNow.AddSeconds(30),
                    }
                ),
            };
        }
        if (path == "/internal/v1/assistant/access")
        {
            Admissions++;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(
                    new
                    {
                        schoolId = b.SchoolId,
                        actorUserId = b.UserId,
                        allowed = Variant != "school",
                        validUntil = DateTimeOffset.UtcNow.AddSeconds(30),
                    }
                ),
            };
        }
        Commands++;
        OwnerBearer = request.Headers.Authorization?.Parameter;
        Assert.That(request.Headers.GetValues("Idempotency-Key").Single(), Is.EqualTo(b.OperationId.ToString()));
        var actual = await request.Content!.ReadFromJsonAsync<LessonAction>(LessonActions.Json, ct);
        Assert.That(LessonActions.Hash(actual!.Arguments), Is.EqualTo(LessonActions.Hash(Action.Arguments)));
        Assert.That(actual.Binding, Is.EqualTo(b));
        if (Variant == "unavailable")
        {
            return new(HttpStatusCode.ServiceUnavailable);
        }

        if (Variant == "large")
        {
            return new(HttpStatusCode.OK) { Content = new StringContent(new string('x', 32769)) };
        }

        return new(Variant == "rejected" ? HttpStatusCode.Conflict : HttpStatusCode.OK)
        {
            Content = JsonContent.Create(
                new LessonActionReceipt(
                    Variant == "operation" ? Guid.NewGuid() : b.OperationId,
                    Variant == "rejected" ? "Rejected" : "Committed",
                    Variant == "rejected" ? null : Guid.NewGuid(),
                    Variant == "rejected" ? null : 1,
                    "OWNER_OUTCOME",
                    Variant == "rejected" ? 409
                        : b.Kind == "Booking" ? 201
                        : 200
                )
            ),
        };
    }
}
