using Vairas.McpServer.Integrations;

namespace Vairas.McpServer.Tests;

/// <summary>The workload token of the MCP server in tests that are not about obtaining it.</summary>
internal sealed class FixedWorkloadToken : IWorkloadTokens
{
    public const string Value = "workload-token";

    public Task<string> GetAsync(CancellationToken ct)
    {
        return Task.FromResult(Value);
    }
}
