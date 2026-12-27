namespace Vairas.McpServer.Mappings;

internal static class DelegatedContextMappings
{
    /// <summary>
    /// The actor a tool runs for, as the delegated token describes them. The user identifier and the moment the
    /// session is trusted until are not in the token; the owning services fill them in.
    /// </summary>
    public static McpActor ToActor(this DelegatedContext context, string bearer)
    {
        return new(
            context.Identity,
            context.Session,
            Guid.Empty,
            bearer,
            DateTimeOffset.MinValue,
            context.School,
            context.Scopes
        );
    }
}
