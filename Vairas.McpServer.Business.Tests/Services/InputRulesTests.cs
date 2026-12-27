namespace Vairas.McpServer.Business.Tests.Services;

[Category("Unit")]
public sealed class InputRulesTests
{
    [Test]
    public void Message_limits_unicode_and_empty_keys_are_enforced()
    {
        InputRules.RequireMessageText(new string('x', 16384));
        foreach (
            var text in new[] { "", "  ", new string('x', 16385), new string('Ж', 9000), "\uD800", "\uDC00", "\uD800x" }
        )
        {
            Expect.ThrowsBusiness(() => InputRules.RequireMessageText(text));
        }

        Expect.ThrowsBusiness(() => InputRules.RequireId(Guid.Empty));
        var now = DateTimeOffset.UtcNow;
        Expect.ThrowsBusiness(() => InputRules.RequireFresh(now, now));
        Assert.That(InputRules.ToStoredInstant(now).Ticks % 10, Is.EqualTo(0));
    }
}
