namespace Vairas.McpServer.Integrations;

/// <summary>
/// Exchanges the token the server was called with for a token of the same user that one owning service accepts.
/// Such a token names one scope and one school and lives for a minute at most.
/// </summary>
public sealed class DelegatedTokens(HttpClient http, DependencyOptions options)
{
    private const int LongestLifetimeSeconds = 60;

    public async Task<string> ForOwnerAsync(McpActor actor, string owner, string scope, CancellationToken ct)
    {
        if (
            !ReadPreviewDelegation.ResourceScopes(owner).Contains(scope, StringComparer.Ordinal)
            || !options.Resources.TryGetValue(owner, out var resource)
        )
        {
            throw new BadRequestException(FailureReasons.ToolNotAllowed);
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(new Uri(options.AuthBaseUrl), IntegrationConstants.TokenPath)
        )
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = ReadPreviewDelegation.Grant,
                    ["client_id"] = options.ClientId,
                    ["client_secret"] = options.ClientSecret,
                    ["subject_token"] = actor.UserBearer,
                    ["subject_token_type"] = ReadPreviewDelegation.AccessTokenType,
                    ["resource"] = resource,
                    ["scope"] = scope,
                    ["school_id"] = actor.SchoolId.ToString("D"),
                }
            ),
        };
        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        var reply = await response.Content.ReadFromJsonAsync<DelegatedTokenResponse>(cancellationToken: ct);
        if (
            reply is null
            || reply.TokenType != SecurityConstants.BearerScheme
            || reply.Scope != scope
            || reply.ExpiresIn is < 1 or > LongestLifetimeSeconds
            || reply.IssuedTokenType != ReadPreviewDelegation.AccessTokenType
            || string.IsNullOrWhiteSpace(reply.AccessToken)
        )
        {
            throw new ServiceUnavailableException(FailureReasons.DelegationRejected);
        }

        return reply.AccessToken;
    }
}
