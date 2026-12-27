namespace Vairas.McpServer.Tools;

/// <summary>
/// Answers which tools the caller may use. A token that carries out one confirmed lesson action sees only the tool
/// of that action, the chat service itself only the recovery tool, and a delegated token of a user the reading and
/// preview tools.
/// </summary>
public sealed class ToolListHandler(IHttpContextAccessor context)
{
    public ListToolsResult ListTools()
    {
        var principal = context.HttpContext!.User;
        if (LessonActions.IsExecution(principal))
        {
            var kind = LessonActions.Parse(principal, SecurityConstants.DelegationDepth).Kind;
            return new() { Tools = LessonActionCatalog.For(LessonActions.Tool(kind)) };
        }

        if (principal.HasSubject(SecurityConstants.ChatBackendClient))
        {
            return new() { Tools = LessonActionCatalog.For(IntegrationConstants.ResolveLessonActionTool) };
        }

        return new() { Tools = ReadPreviewCatalog.Tools };
    }
}
