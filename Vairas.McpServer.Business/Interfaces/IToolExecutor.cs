namespace Vairas.McpServer.Business.Interfaces;

public interface IToolExecutor
{
    /// <summary>Runs one reading or preview tool for the actor and returns its result, checked against the contract.</summary>
    Task<JsonElement> ExecuteAsync(string name, JsonElement arguments, McpActor actor, CancellationToken ct);
}
