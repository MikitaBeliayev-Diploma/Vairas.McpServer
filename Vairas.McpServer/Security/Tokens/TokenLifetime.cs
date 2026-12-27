namespace Vairas.McpServer.Security.Tokens;

/// <summary>
/// Lifetime rule for the short-lived delegated tokens (R.32): the expiry is strict, but a token whose start lies up to
/// 30 seconds ahead of this clock is accepted. Containers started together can briefly disagree about the time; a token
/// issued a moment ago must not be refused as "not yet valid", while an expired one is never extended.
/// </summary>
public static class TokenLifetime
{
    public static readonly TimeSpan StartTolerance = TimeSpan.FromSeconds(30);

    public static bool Valid(DateTime? notBefore, DateTime? expires, DateTime now)
    {
        return expires is DateTime end
            && end.ToUniversalTime() > now
            && (notBefore is not DateTime start || start.ToUniversalTime() <= now + StartTolerance);
    }
}
