namespace Vairas.McpServer.Configuration.Options;

public sealed class McpOptionsValidator : IValidateOptions<McpOptions>
{
    /// <summary>The longest one tool call may be allowed to take, in seconds.</summary>
    private const int MaxToolSeconds = 20;

    public ValidateOptionsResult Validate(string? name, McpOptions options)
    {
        return
            options.ToolSeconds is >= 1 and <= MaxToolSeconds
            && HttpsOrigin.IsValid(options.Authority)
            && HttpsOrigin.IsValid(options.Resource)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Configure private HTTPS MCP and owner resources.");
    }
}
