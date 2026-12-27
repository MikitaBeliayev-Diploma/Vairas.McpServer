namespace Vairas.McpServer.Tests.Tools;

[Category("Unit")]
public sealed class LessonActionCatalogTests
{
    [Test]
    public async Task Execution_and_recovery_contracts_are_closed_and_absent_from_model_catalogue()
    {
        var tools = new[] { "create_lesson_booking", "reschedule_lesson_booking", "resolve_lesson_action" }
            .SelectMany(LessonActionCatalog.For)
            .ToArray();
        Assert.That(ToolCatalog.All.Count, Is.EqualTo(7));
        Expect.All(tools, t =>
        {
            Assert.That(ToolCatalog.All.Any(x => x.Name == t.Name), Is.False);
            Assert.That(t.OutputSchema, Is.Not.Null);
            Assert.That(t.Annotations!.ReadOnlyHint, Is.False);
            Assert.That(t.Annotations.IdempotentHint, Is.True);
            Assert.That(t.InputSchema.GetProperty("additionalProperties").GetBoolean(), Is.False);
        });
        if (Environment.GetEnvironmentVariable("VAIRAS_MCP_EXPORT_CONTRACTS") == "on")
        {
            var file = Path.GetFullPath(
                Path.Combine(AppContext.BaseDirectory, "../../../../api/confirmed-lesson-tools.json")
            );
            await File.WriteAllTextAsync(
                file,
                JsonSerializer.Serialize(
                    new
                    {
                        toolContractVersion = "confirmed-lesson-actions/1",
                        executionProfile = "ConfirmedLessonActionsV1",
                        modelVisible = false,
                        tools,
                    },
                    new JsonSerializerOptions { WriteIndented = true }
                )
            );
        }
    }
}
