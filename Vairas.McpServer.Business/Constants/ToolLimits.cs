namespace Vairas.McpServer.Business.Constants;

public static class ToolLimits
{
    /// <summary>The largest result of one tool call, in bytes of UTF-8.</summary>
    public const int ResultBytes = 32 * 1024;

    /// <summary>The largest text of one message, in bytes of UTF-8.</summary>
    public const int MessageBytes = 16 * 1024;

    /// <summary>The longest period a reading tool is asked about.</summary>
    public static readonly TimeSpan QueryWindow = TimeSpan.FromDays(31);

    public const int ReasonLength = 500;
    public const int CategoryLength = 8;
    public const int MinutesInDay = 1440;
}
