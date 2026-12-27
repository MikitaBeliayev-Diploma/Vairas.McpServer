namespace Vairas.McpServer.Tests.Integrations;

[Category("Unit")]
public sealed class ConfirmedTransportTests
{
    [TestCase("Booking")]
    [TestCase("Rescheduling")]
    public async Task Exact_command_uses_two_fresh_admission_checks_and_a_distinct_owner_token(string kind)
    {
        using var fixture = new TransportFixture(kind);
        var receipt = await fixture
            .Service()
            .CallAsync(LessonActions.Tool(kind), fixture.Action, fixture.Principal(), "mcp-specific-token", default);
        Assert.That(receipt.Status, Is.EqualTo("Committed"));
        Assert.That(fixture.Admissions, Is.EqualTo(2));
        Assert.That(fixture.Commands, Is.EqualTo(1));
        Assert.That(fixture.OwnerBearer, Is.EqualTo("owner-specific-token"));
        Assert.That(fixture.TokenFields!["subject_token"], Is.EqualTo("mcp-specific-token"));
        Assert.That(fixture.TokenFields["resource"], Is.EqualTo("https://localhost:7300/"));
    }

    [Test]
    public async Task Recovery_uses_only_its_workload_scope_and_remains_available_with_execution_disabled()
    {
        using var fixture = new TransportFixture();
        await fixture
            .Service(false)
            .CallAsync("resolve_lesson_action", fixture.Action, fixture.Principal(true), "recovery-token", default);
        Assert.That(fixture.Admissions, Is.EqualTo(0));
        Assert.That(fixture.TokenFields!["grant_type"], Is.EqualTo("client_credentials"));
        Assert.That(fixture.TokenFields["scope"], Is.EqualTo(LessonActions.OwnerRecoveryScope));
        Assert.That(fixture.TokenFields.ContainsKey("subject_token"), Is.False);
    }

    [TestCase("session")]
    [TestCase("school")]
    [TestCase("token")]
    [TestCase("unavailable")]
    [TestCase("operation")]
    [TestCase("large")]
    public async Task Admission_transport_and_receipt_failures_never_fabricate_success(string failure)
    {
        using var fixture = new TransportFixture { Variant = failure };
        await Expect.CatchAsync<Exception>(() =>
            fixture
                .Service()
                .CallAsync("create_lesson_booking", fixture.Action, fixture.Principal(), "mcp-token", default)
        );
        if (failure is "session" or "school" or "token")
        {
            Assert.That(fixture.Commands, Is.EqualTo(0));
        }
    }

    [Test]
    public async Task Rejection_is_a_typed_owner_receipt_and_execution_switch_and_tool_binding_fail_closed()
    {
        using var fixture = new TransportFixture { Variant = "rejected" };
        Assert.That(
            (
                await fixture
                    .Service()
                    .CallAsync("create_lesson_booking", fixture.Action, fixture.Principal(), "mcp-token", default)
            ).Status,
            Is.EqualTo("Rejected")
        );
        await Expect.ThrowsBusinessAsync(() =>
            fixture
                .Service(false)
                .CallAsync("create_lesson_booking", fixture.Action, fixture.Principal(), "mcp-token", default)
        );
        await Expect.ThrowsBusinessAsync(() =>
            fixture
                .Service()
                .CallAsync("reschedule_lesson_booking", fixture.Action, fixture.Principal(), "mcp-token", default)
        );
        await Expect.ThrowsBusinessAsync(() =>
            fixture
                .Service()
                .CallAsync("resolve_lesson_action", fixture.Action, fixture.Principal(), "mcp-token", default)
        );
    }
}
