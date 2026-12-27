namespace Vairas.McpServer.Constants;

/// <summary>What a tool says about itself in the catalogue, beside its schemas. The chat service compares these values.</summary>
public static class ToolContracts
{
    public const string VersionMeta = "toolContractVersion";
    public const string ExecutionProfileMeta = "executionProfile";

    public const string ReadPreviewVersion = "chat-tools/1";
    public const string ReadPreviewProfile = "PreviewOnlyV1";

    public const string LessonActionVersion = "confirmed-lesson-actions/1";
    public const string LessonActionDescription =
        "Execute or recover one exact server-persisted human-confirmed lesson action. Never available to the language model.";
}
