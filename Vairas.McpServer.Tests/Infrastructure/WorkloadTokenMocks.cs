namespace Vairas.McpServer.Tests.Infrastructure;

/// <summary>The workload token of the MCP server in tests that are not about obtaining it.</summary>
internal static class WorkloadTokenMocks
{
    public const string Value = "workload-token";

    public static IWorkloadTokens Fixed(string value = Value)
    {
        return Mock.Of<IWorkloadTokens>(tokens =>
            tokens.GetAsync(It.IsAny<CancellationToken>()) == Task.FromResult(value)
        );
    }
}
