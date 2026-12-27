namespace Vairas.McpServer.Business.Interfaces;

/// <summary>The services that own the data, as the tools need them.</summary>
public interface IMcpOwners
{
    /// <summary>
    /// Checks again that the session of the actor is valid and that the user is active, and returns the actor with
    /// the user identifier and the moment until which this check may be trusted.
    /// </summary>
    Task<McpActor> ReadmitAsync(McpActor actor, CancellationToken ct);

    /// <summary>Asks School Management whether the actor may use the assistant in the school right now.</summary>
    Task<SchoolAccess> AccessAsync(Guid school, McpActor actor, CancellationToken ct);

    Task<JsonElement> ReadToolAsync(
        string name,
        JsonElement arguments,
        Guid school,
        McpActor actor,
        CancellationToken ct
    );

    Task<OwnerPreview> PreviewAsync(
        string name,
        JsonElement arguments,
        Guid school,
        McpActor actor,
        CancellationToken ct
    );
}
