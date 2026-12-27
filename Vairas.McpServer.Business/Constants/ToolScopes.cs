namespace Vairas.McpServer.Business.Constants;

/// <summary>The scopes of a delegated token. A token may call a tool only when it carries the scope of that tool.</summary>
public static class ToolScopes
{
    /// <summary>The scope that lets the server read the profile of the user the call is made for.</summary>
    public const string ContextRead = "mcp.context.read";

    private const string Prefix = "mcp.";

    public static string Of(string tool)
    {
        return Prefix + tool;
    }
}
