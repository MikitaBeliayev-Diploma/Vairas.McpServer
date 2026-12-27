namespace Vairas.McpServer.Business.Models;

/// <summary>
/// The answer of School Management about one user in one school at one moment. The stamp changes whenever the
/// access of the user changes, so two answers with the same stamp describe the same access.
/// </summary>
public sealed record SchoolAccess(
    Guid SchoolId,
    Guid ActorUserId,
    bool Allowed,
    bool CanAudit,
    string AccessStamp,
    DateTimeOffset ValidUntil
);
