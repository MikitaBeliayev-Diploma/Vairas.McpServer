namespace Vairas.McpServer.Tools;

/// <summary>
/// The one tool a caller that carries out or recovers a confirmed lesson action is shown. The model never sees it:
/// only the chat service calls it, after a person has confirmed the action.
/// </summary>
public static class LessonActionCatalog
{
    public static IList<Tool> For(string name)
    {
        return
        [
            new Tool
            {
                Name = name,
                Description = ToolContracts.LessonActionDescription,
                InputSchema = LessonActions.InputSchema,
                OutputSchema = LessonActions.OutputSchema,
                Annotations = new ToolAnnotations
                {
                    ReadOnlyHint = false,
                    // A booking adds a lesson; a rescheduling or a recovery can change one that exists.
                    DestructiveHint = name != LessonActions.Tool(IntegrationConstants.BookingKind),
                    IdempotentHint = true,
                    OpenWorldHint = false,
                },
                Meta = new JsonObject
                {
                    [ToolContracts.VersionMeta] = ToolContracts.LessonActionVersion,
                    [ToolContracts.ExecutionProfileMeta] = LessonActions.Profile,
                },
            },
        ];
    }
}
