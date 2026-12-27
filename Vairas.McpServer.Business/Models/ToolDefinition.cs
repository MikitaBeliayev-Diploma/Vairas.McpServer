namespace Vairas.McpServer.Business.Models;

/// <summary>One tool of the closed catalogue.</summary>
/// <param name="Schema">The JSON schema of its arguments; no other argument is accepted.</param>
/// <param name="Preview">The tool prepares an action for a person to confirm instead of reading data.</param>
public sealed record ToolDefinition(string Name, string Description, JsonElement Schema, bool Preview);
