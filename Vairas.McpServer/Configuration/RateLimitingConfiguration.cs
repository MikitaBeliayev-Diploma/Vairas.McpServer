namespace Vairas.McpServer.Configuration;

public static class RateLimitingConfiguration
{
    /// <summary>Each caller, named by the subject of its token, has its own allowance of tool calls per minute.</summary>
    public static IServiceCollection AddToolRateLimiting(this IServiceCollection services)
    {
        services.AddAuthorization();
        services.AddRateLimiter(limiter =>
            limiter.AddPolicy(ApiConstants.RateLimitPolicy, http =>
                RateLimitPartition.GetFixedWindowLimiter(
                    http.User.FindFirstValue(SecurityConstants.SubjectClaim) ?? ApiConstants.UnknownCaller,
                    _ =>
                        new()
                        {
                            PermitLimit = ApiConstants.CallsPerMinute,
                            Window = TimeSpan.FromMinutes(1),
                            QueueLimit = 0,
                        }
                )
            )
        );
        return services;
    }
}
