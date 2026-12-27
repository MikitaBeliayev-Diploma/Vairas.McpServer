namespace Vairas.McpServer.Tests.Security.Tokens;

/// <summary>R.32: delegated tokens keep a strict expiry but tolerate a start slightly ahead of this clock.</summary>
[Category("Unit")]
public sealed class TokenLifetimeTests
{
    private static readonly DateTime Now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public void A_token_issued_a_few_seconds_ahead_is_valid()
    {
        Assert.That(TokenLifetime.Valid(Now.AddSeconds(10), Now.AddSeconds(60), Now), Is.True);
    }

    [Test]
    public void A_token_starting_far_ahead_is_refused()
    {
        Assert.That(TokenLifetime.Valid(Now.AddSeconds(31), Now.AddSeconds(90), Now), Is.False);
    }

    [Test]
    public void Expiry_is_never_extended()
    {
        Assert.That(TokenLifetime.Valid(Now.AddSeconds(-60), Now.AddSeconds(-1), Now), Is.False);
    }

    [Test]
    public void A_token_without_expiry_is_refused()
    {
        Assert.That(TokenLifetime.Valid(null, null, Now), Is.False);
    }
}
