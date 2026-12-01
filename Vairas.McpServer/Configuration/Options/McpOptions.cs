namespace Vairas.McpServer.Configuration.Options;

/// <summary>Bound from "Mcp": token authority, exact resource (audience) and tool limits.</summary>
public sealed class McpOptions
{
    /// <summary>Execution of actions a person confirmed in the assistant (AC-049). On by default; set false to switch the capability off.</summary>
    public bool ConfirmedLessonActionsEnabled { get; set; } = true;
    public int ToolSeconds { get; set; } = 20;
    public string Authority { get; set; } = "https://localhost:7100";
    public string Resource { get; set; } = "https://localhost:7900/mcp";
}
