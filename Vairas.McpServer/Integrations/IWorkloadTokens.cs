namespace Vairas.McpServer.Integrations;

/// <summary>The token this server calls the owning services with as itself, when no user takes part in the call.</summary>
public interface IWorkloadTokens
{
    Task<string> GetAsync(CancellationToken ct);
}
