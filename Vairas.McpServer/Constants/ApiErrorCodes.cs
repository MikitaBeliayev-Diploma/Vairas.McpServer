namespace Vairas.McpServer.Constants;

/// <summary>
/// The codes of a failed tool call that have no reason of the business layer behind them. Every other code is the
/// code of a <see cref="FailureReasons"/> entry.
/// </summary>
public static class ApiErrorCodes
{
    /// <summary>The call took longer than the server allows one tool call to take.</summary>
    public const string ToolTimeout = "TOOL_TIMEOUT";

    /// <summary>The call failed for a reason the caller is not told.</summary>
    public const string ToolUnavailable = "TOOL_UNAVAILABLE";
}
