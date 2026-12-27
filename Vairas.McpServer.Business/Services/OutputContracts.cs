namespace Vairas.McpServer.Business.Services;

/// <summary>
/// The JSON schema of the result of every tool. The schemas are frozen from the published contracts of the owning
/// services by scripts/import-contracts.py and built into the assembly.
/// </summary>
public static class OutputContracts
{
    private const string Resource = "Vairas.McpServer.Business.Contracts.tool-outputs.json";

    private static readonly Dictionary<string, JsonElement> Schemas = Load();
    private static readonly Dictionary<string, JsonSchema> Validators = Schemas.ToDictionary(
        p => p.Key,
        p => JsonSchema.Build(p.Value)
    );

    public static JsonElement Schema(string name)
    {
        return Schemas[name];
    }

    public static bool Valid(string name, JsonElement value)
    {
        return Validators[name].Evaluate(value).IsValid;
    }

    private static Dictionary<string, JsonElement> Load()
    {
        using var stream = typeof(OutputContracts).Assembly.GetManifestResourceStream(Resource)!;
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)!;
    }
}
