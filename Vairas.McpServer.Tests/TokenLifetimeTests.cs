using Vairas.McpServer.Configuration;
using Xunit;

namespace Vairas.McpServer.Tests;

/// <summary>R.32: delegated tokens keep a strict expiry but tolerate a start slightly ahead of this clock.</summary>
[Trait("Category", "Unit")]
public sealed class TokenLifetimeTests
{
    private static readonly DateTime Now = new(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_token_issued_a_few_seconds_ahead_is_valid() =>
        Assert.True(TokenLifetime.Valid(Now.AddSeconds(10), Now.AddSeconds(60), Now));

    [Fact]
    public void A_token_starting_far_ahead_is_refused() =>
        Assert.False(TokenLifetime.Valid(Now.AddSeconds(31), Now.AddSeconds(90), Now));

    [Fact]
    public void Expiry_is_never_extended() =>
        Assert.False(TokenLifetime.Valid(Now.AddSeconds(-60), Now.AddSeconds(-1), Now));

    [Fact]
    public void A_token_without_expiry_is_refused() => Assert.False(TokenLifetime.Valid(null, null, Now));
}
