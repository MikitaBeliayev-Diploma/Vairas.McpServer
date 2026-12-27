namespace Vairas.McpServer.Business.Tests.Infrastructure;

/// <summary>
/// The owning services as a test sets them up. Unless the test says otherwise, the session is valid, the school
/// grants access and every tool has an answer that fits its contract.
/// </summary>
internal static class OwnerMocks
{
    private const int TrustSeconds = 30;

    public static Mock<IMcpOwners> Admitting()
    {
        var owners = new Mock<IMcpOwners>();
        var user = Guid.NewGuid();
        owners
            .Setup(o => o.ReadmitAsync(It.IsAny<McpActor>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (McpActor actor, CancellationToken _) =>
                    actor with
                    {
                        UserId = user,
                        ValidUntil = DateTimeOffset.UtcNow.AddSeconds(TrustSeconds),
                    }
            );
        owners
            .Setup(o =>
                o.PreviewAsync(
                    It.IsAny<string>(),
                    It.IsAny<JsonElement>(),
                    It.IsAny<Guid>(),
                    It.IsAny<McpActor>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (string name, JsonElement arguments, Guid school, McpActor _, CancellationToken _) =>
                    Preview(name, arguments, school)
            );
        owners.AnswerAccess();
        owners.AnswerReads();
        return owners;
    }

    /// <summary>The session of the caller has ended.</summary>
    public static void RevokeSession(this Mock<IMcpOwners> owners)
    {
        owners
            .Setup(o => o.ReadmitAsync(It.IsAny<McpActor>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new UnauthorizedException(FailureReasons.SessionInvalid));
    }

    /// <summary>What the school answers about the caller from now on.</summary>
    /// <param name="stamp">The character the access stamp is made of; another one means the access has changed.</param>
    public static void AnswerAccess(this Mock<IMcpOwners> owners, bool allowed = true, char stamp = 'a')
    {
        owners
            .Setup(o => o.AccessAsync(It.IsAny<Guid>(), It.IsAny<McpActor>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                (Guid school, McpActor actor, CancellationToken _) =>
                    new SchoolAccess(
                        school,
                        actor.UserId,
                        allowed,
                        true,
                        new string(stamp, 64),
                        DateTimeOffset.UtcNow.AddSeconds(TrustSeconds)
                    )
            );
    }

    /// <summary>Every reading tool answers as its contract says.</summary>
    /// <param name="before">What happens while the owner is reading, before it answers.</param>
    public static void AnswerReads(this Mock<IMcpOwners> owners, Func<CancellationToken, Task>? before = null)
    {
        owners
            .SetupRead()
            .Returns(
                async (string name, JsonElement arguments, Guid school, McpActor _, CancellationToken ct) =>
                {
                    if (before is not null)
                    {
                        await before(ct);
                    }

                    return Read(name, arguments, school);
                }
            );
    }

    /// <summary>The owner answers something its contract does not allow.</summary>
    public static void AnswerMalformedReads(this Mock<IMcpOwners> owners)
    {
        owners.SetupRead().ReturnsAsync(Wire.Element(new { malformed = true }));
    }

    /// <summary>How many times an owner was asked to read or to preview.</summary>
    public static int Reads(this Mock<IMcpOwners> owners)
    {
        return owners.Invocations.Count(invocation =>
            invocation.Method.Name is nameof(IMcpOwners.ReadToolAsync) or nameof(IMcpOwners.PreviewAsync)
        );
    }

    /// <summary>How many times the session of the caller was checked.</summary>
    public static int Admissions(this Mock<IMcpOwners> owners)
    {
        return owners.Invocations.Count(invocation => invocation.Method.Name == nameof(IMcpOwners.ReadmitAsync));
    }

    private static Moq.Language.Flow.ISetup<IMcpOwners, Task<JsonElement>> SetupRead(this Mock<IMcpOwners> owners)
    {
        return owners.Setup(o =>
            o.ReadToolAsync(
                It.IsAny<string>(),
                It.IsAny<JsonElement>(),
                It.IsAny<Guid>(),
                It.IsAny<McpActor>(),
                It.IsAny<CancellationToken>()
            )
        );
    }

    private static JsonElement Read(string name, JsonElement arguments, Guid school)
    {
        return name switch
        {
            "get_my_enrollments" => Wire.Element(new { enrollments = Array.Empty<object>() }),
            "get_my_lessons" => Wire.Element(new { lessons = Array.Empty<object>() }),
            "find_available_lessons" => Wire.Element(new { schoolId = school, slots = Array.Empty<object>() }),
            "get_school_resources" => Wire.Element(
                new
                {
                    branches = Array.Empty<object>(),
                    groups = Array.Empty<object>(),
                    people = (object[]?)null,
                    vehicles = (object[]?)null,
                    unavailable = new[] { "people", "vehicles" },
                }
            ),
            _ => Wire.Element(
                new
                {
                    enrollmentId = arguments.GetProperty("enrollmentId").GetGuid(),
                    theoryMinutes = 0,
                    practicalMinutes = 0,
                    percent = (double?)null,
                    outstandingRequirements = new[] { "Unknown programme" },
                    pendingRecordCount = 0,
                    disputedRecordCount = 0,
                    theoryDeficitMinutes = (int?)null,
                    practicalDeficitMinutes = (int?)null,
                    dependencyRevision = 0,
                    sourcesVerified = false,
                    state = "AwaitingProgramme",
                }
            ),
        };
    }

    private static OwnerPreview Preview(string name, JsonElement arguments, Guid school)
    {
        var args = JsonNode.Parse(arguments.GetRawText())!.AsObject();
        args["schoolId"] = school;
        return new OwnerPreview(
            "scheduling-preview/1",
            name.EndsWith("booking", StringComparison.Ordinal) ? "Booking" : "Rescheduling",
            Wire.Element(args),
            Wire.Element(new { revision = 1 }),
            Wire.Element(new { schoolId = school, notice = "Advisory; no reservation" })
        );
    }
}
