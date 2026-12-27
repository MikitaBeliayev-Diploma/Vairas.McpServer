namespace Vairas.McpServer.Business.Tests.Services;

[Category("Unit")]
public sealed class ToolExecutorTests
{
    [TestCase("get_my_enrollments")]
    [TestCase("get_my_lessons")]
    [TestCase("get_student_training_progress")]
    [TestCase("find_available_lessons")]
    [TestCase("preview_lesson_booking")]
    [TestCase("preview_lesson_rescheduling")]
    public async Task Every_tool_enforces_two_fresh_admissions_and_returns_its_owner_schema(string name)
    {
        var owners = OwnerMocks.Admitting();
        var executor = new ToolExecutor(owners.Object, TimeProvider.System);
        var actor = Actor(Guid.NewGuid());
        var result = await executor.ExecuteAsync(name, ToolSamples.Arguments(name), actor, default);
        Assert.That(OutputContracts.Valid(name, result), Is.True);
        Assert.That(owners.Admissions(), Is.EqualTo(2));
        Assert.That(owners.Reads(), Is.EqualTo(1));
        if (name == "get_student_training_progress")
        {
            Assert.That(result.GetProperty("percent").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(result.GetProperty("sourcesVerified").GetBoolean(), Is.False);
        }
    }

    [TestCase("scope")]
    [TestCase("school")]
    [TestCase("membership")]
    [TestCase("session")]
    [TestCase("schema")]
    [TestCase("changed")]
    public async Task Missing_authority_and_malformed_owner_facts_are_rejected(string variant)
    {
        var owners = OwnerMocks.Admitting();
        var actor = Actor(Guid.NewGuid());
        switch (variant)
        {
            case "scope":
                actor = actor with { Scopes = [] };
                break;
            case "school":
                actor = actor with { SchoolId = Guid.Empty };
                break;
            case "membership":
                owners.AnswerAccess(allowed: false);
                break;
            case "session":
                owners.RevokeSession();
                break;
            case "schema":
                owners.AnswerMalformedReads();
                break;
            case "changed":
                owners.AnswerReads(before: _ =>
                {
                    owners.AnswerAccess(stamp: 'b');
                    return Task.CompletedTask;
                });
                break;
        }
        await Expect.ThrowsBusinessAsync(() =>
            new ToolExecutor(owners.Object, TimeProvider.System).ExecuteAsync(
                "get_my_enrollments",
                Wire.Element(new { }),
                actor,
                default
            )
        );
    }

    private static McpActor Actor(Guid school)
    {
        return new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.Empty,
            "synthetic-not-persisted",
            DateTimeOffset.MinValue,
            school,
            ToolCatalog.All.Select(t => "mcp." + t.Name).ToArray()
        );
    }
}
