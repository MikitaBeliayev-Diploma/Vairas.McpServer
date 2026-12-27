namespace Vairas.McpServer.Tests.Infrastructure;

/// <summary>
/// The owning services behind the host of a protocol test. Unless the test says otherwise, the session is valid,
/// the school grants access and the learner has no enrollments.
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

    /// <summary>The owner answers a read with an empty list of enrollments.</summary>
    /// <param name="before">What happens while the owner is reading, before it answers.</param>
    public static void AnswerReads(this Mock<IMcpOwners> owners, Func<CancellationToken, Task>? before = null)
    {
        owners
            .Setup(o =>
                o.ReadToolAsync(
                    It.IsAny<string>(),
                    It.IsAny<JsonElement>(),
                    It.IsAny<Guid>(),
                    It.IsAny<McpActor>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Returns(
                async (string _, JsonElement _, Guid _, McpActor _, CancellationToken ct) =>
                {
                    if (before is not null)
                    {
                        await before(ct);
                    }

                    return Wire.Element(new { enrollments = Array.Empty<object>() });
                }
            );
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
}
