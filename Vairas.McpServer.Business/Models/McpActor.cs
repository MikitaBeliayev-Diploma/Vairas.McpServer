namespace Vairas.McpServer.Business.Models;

/// <summary>
/// The user a tool is called for. Every value comes from the delegated token or from the owning services, never
/// from the arguments the model wrote.
/// </summary>
/// <param name="UserBearer">The token the owning services are called with for this user.</param>
/// <param name="ValidUntil">Until when the last check of the session may be trusted.</param>
public sealed record McpActor(
    Guid IdentityId,
    Guid SessionId,
    Guid UserId,
    string UserBearer,
    DateTimeOffset ValidUntil,
    Guid SchoolId,
    string[] Scopes
);
