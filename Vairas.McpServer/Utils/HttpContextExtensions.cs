namespace Vairas.McpServer.Utils;

public static class HttpContextExtensions
{
    /// <summary>The token of the request. Authentication has accepted it, so the header is a bearer token.</summary>
    public static string BearerToken(this HttpContext http)
    {
        return http.Request.Headers.Authorization.ToString()[SecurityConstants.BearerPrefix.Length..];
    }

    public static bool HasSubject(this ClaimsPrincipal principal, string subject)
    {
        return principal.FindFirstValue(SecurityConstants.SubjectClaim) == subject;
    }
}
