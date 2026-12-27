namespace Vairas.McpServer.Constants;

/// <summary>Authentication scheme names, audiences, client identifiers and the token claims the server reads.</summary>
public static class SecurityConstants
{
    /// <summary>The scheme every request enters by; it picks one of the two below by the audience of the token.</summary>
    public const string EntryScheme = "McpEntry";

    /// <summary>The scheme of the chat service asking what became of a lesson action.</summary>
    public const string RecoveryScheme = "Recovery";

    public const string RecoveryAudience = "vairas-mcp-internal";

    public const string BearerScheme = "Bearer";
    public const string BearerPrefix = "Bearer ";
    public const string HttpsScheme = "https";

    /// <summary>A longer Authorization header is not read as a token.</summary>
    public const int MaxAuthorizationLength = 20000;

    public const string SubjectClaim = "sub";
    public const string ScopeClaim = "scope";
    public const string AudienceClaim = "aud";

    /// <summary>The chat service: the only caller of the tools and of the recovery of lesson actions.</summary>
    public const string ChatBackendClient = "chat-backend";

    /// <summary>The client this server signs in to Authentication as.</summary>
    public const string McpServerClient = "mcp-server";

    /// <summary>The depth of delegation the server accepts: a user, with the chat service acting for them.</summary>
    public const int DelegationDepth = 1;
}
