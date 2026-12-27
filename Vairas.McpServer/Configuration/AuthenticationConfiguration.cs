namespace Vairas.McpServer.Configuration;

/// <summary>
/// Exact-recipient bearer authentication: tokens for this MCP resource, plus the separate single-scope recovery
/// audience used by Chat to reconcile confirmed lesson actions.
/// </summary>
public static class AuthenticationConfiguration
{
    public static IServiceCollection AddBearerAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(SecurityConstants.EntryScheme)
            .AddPolicyScheme(SecurityConstants.EntryScheme, "Exact recipient authentication", scheme =>
                scheme.ForwardDefaultSelector = SchemeOf
            )
            .AddJwtBearer()
            .AddJwtBearer(SecurityConstants.RecoveryScheme, _ => { });
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<McpOptions>(
                (bearer, settings) =>
                {
                    bearer.Authority = settings.Authority;
                    bearer.RequireHttpsMetadata = true;
                    bearer.MapInboundClaims = false;
                    bearer.IncludeErrorDetails = false;
                    bearer.TokenValidationParameters = Validation(settings.Authority, settings.Resource);
                    bearer.Events = new() { OnTokenValidated = RequireDelegation };
                }
            );
        services
            .AddOptions<JwtBearerOptions>(SecurityConstants.RecoveryScheme)
            .Configure<McpOptions>(
                (bearer, settings) =>
                {
                    bearer.Authority = settings.Authority;
                    bearer.MapInboundClaims = false;
                    bearer.IncludeErrorDetails = false;
                    bearer.TokenValidationParameters = Validation(
                        settings.Authority,
                        SecurityConstants.RecoveryAudience
                    );
                    bearer.Events = new() { OnTokenValidated = RequireRecoveryCaller };
                }
            );
        return services;
    }

    /// <summary>
    /// A token issued for the recovery audience alone is checked by the recovery scheme, every other request by
    /// the scheme of a user. The token is only read here; the scheme that is picked validates it.
    /// </summary>
    private static string SchemeOf(HttpContext http)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (
            header.StartsWith(SecurityConstants.BearerPrefix, StringComparison.OrdinalIgnoreCase)
            && header.Length < SecurityConstants.MaxAuthorizationLength
        )
        {
            try
            {
                var token = new JwtSecurityTokenHandler().ReadJwtToken(header[SecurityConstants.BearerPrefix.Length..]);
                if (token.Audiences.SequenceEqual([SecurityConstants.RecoveryAudience]))
                {
                    return SecurityConstants.RecoveryScheme;
                }
            }
            catch (ArgumentException)
            {
                // Not a token that can be read: the scheme of a user refuses it.
            }
        }

        return JwtBearerDefaults.AuthenticationScheme;
    }

    private static TokenValidationParameters Validation(string issuer, string audience)
    {
        return new()
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            LifetimeValidator = (start, end, _, _) => TokenLifetime.Valid(start, end, DateTime.UtcNow),
        };
    }

    /// <summary>
    /// A token of a user must carry a delegation the policy can read, either to carry out one confirmed lesson
    /// action or to read and preview, and must be issued for this server alone.
    /// </summary>
    private static Task RequireDelegation(TokenValidatedContext context)
    {
        try
        {
            if (LessonActions.IsExecution(context.Principal!))
            {
                _ = LessonActions.Parse(context.Principal!, SecurityConstants.DelegationDepth);
            }
            else
            {
                _ = ReadPreviewDelegation.Parse(context.Principal!, SecurityConstants.DelegationDepth);
            }

            if (context.Principal!.FindAll(SecurityConstants.AudienceClaim).Count() != 1)
            {
                context.Fail("Invalid audience binding.");
            }
        }
        catch (Exception exception)
            when (exception is InvalidOperationException or JsonException or KeyNotFoundException or FormatException)
        {
            context.Fail("Invalid delegation.");
        }

        return Task.CompletedTask;
    }

    /// <summary>The recovery audience is for the chat service itself, with the recovery scope and no user behind it.</summary>
    private static Task RequireRecoveryCaller(TokenValidatedContext context)
    {
        if (
            context.Principal?.HasSubject(SecurityConstants.ChatBackendClient) != true
            || !context.Principal.HasClaim(SecurityConstants.ScopeClaim, LessonActions.RecoveryScope)
            || context.Principal.FindAll(SecurityConstants.AudienceClaim).Count() != 1
            || ReadPreviewDelegation.Marked(context.Principal)
        )
        {
            context.Fail("Invalid recovery caller.");
        }

        return Task.CompletedTask;
    }
}
