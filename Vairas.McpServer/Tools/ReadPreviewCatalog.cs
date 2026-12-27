namespace Vairas.McpServer.Tools;

/// <summary>The reading and preview tools as the protocol lists them. None of them changes anything.</summary>
public static class ReadPreviewCatalog
{
    public static readonly IList<Tool> Tools = ToolCatalog
        .All.Select(tool => new Tool
        {
            Name = tool.Name,
            Description = tool.Description,
            InputSchema = tool.Schema,
            OutputSchema = OutputContracts.Schema(tool.Name),
            Annotations = new ToolAnnotations
            {
                ReadOnlyHint = true,
                DestructiveHint = false,
                IdempotentHint = true,
                OpenWorldHint = false,
            },
            Meta = new JsonObject
            {
                [ToolContracts.VersionMeta] = ToolContracts.ReadPreviewVersion,
                [ToolContracts.ExecutionProfileMeta] = ToolContracts.ReadPreviewProfile,
            },
        })
        .ToList();
}
