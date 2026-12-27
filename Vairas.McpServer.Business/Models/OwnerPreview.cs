namespace Vairas.McpServer.Business.Models;

/// <summary>
/// What Scheduling answers to a preview: the exact arguments of the action and the revisions of the data it was
/// prepared from. It reserves nothing; the chat service asks the person to confirm it separately.
/// </summary>
public sealed record OwnerPreview(
    string PreviewVersion,
    string Kind,
    JsonElement Arguments,
    JsonElement SourceRevisions,
    JsonElement Display
);
