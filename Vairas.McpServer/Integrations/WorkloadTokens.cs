namespace Vairas.McpServer.Integrations;

/// <summary>
/// The token this server calls the owning services with as itself. One token is kept and used by every request
/// until it is about to expire. It is the one class that takes its HTTP client from the factory: it lives as long as
/// the server does and must not hold a client for that long.
/// </summary>
public sealed class WorkloadTokens(IHttpClientFactory clients, DependencyOptions options, TimeProvider clock)
    : IWorkloadTokens,
        IDisposable
{
    /// <summary>A token is not used in its last seconds, and one that lives no longer than that is refused.</summary>
    private const int ExpiryMarginSeconds = 30;

    private const int LongestLifetimeSeconds = 3600;

    private readonly SemaphoreSlim gate = new(1);
    private string token = "";
    private DateTimeOffset until;

    public async Task<string> GetAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (until > clock.GetUtcNow().AddSeconds(ExpiryMarginSeconds))
            {
                return token;
            }

            var result = await RequestAsync(ct);
            token = result.AccessToken;
            until = clock.GetUtcNow().AddSeconds(result.ExpiresIn);
            return token;
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        gate.Dispose();
    }

    private async Task<WorkloadTokenResponse> RequestAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(new Uri(options.AuthBaseUrl), IntegrationConstants.TokenPath)
        )
        {
            Content = new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["grant_type"] = IntegrationConstants.ClientCredentialsGrant,
                    ["client_id"] = options.ClientId,
                    ["client_secret"] = options.ClientSecret,
                    ["scope"] = options.Scope,
                }
            ),
        };
        using var response = await clients.CreateClient(IntegrationConstants.OwnersClientName).SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new ServiceUnavailableException(FailureReasons.WorkloadTokenRejected);
        }

        var result = await response.Content.ReadFromJsonAsync<WorkloadTokenResponse>(cancellationToken: ct)
            ?? throw new ServiceUnavailableException(FailureReasons.WorkloadTokenRejected);
        if (
            !result.TokenType.Equals(SecurityConstants.BearerScheme, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(result.AccessToken)
            || result.ExpiresIn <= ExpiryMarginSeconds
            || result.ExpiresIn > LongestLifetimeSeconds
            // Every scope the server asked for has to be granted.
            || options.Scope.Split(' ').Except(result.Scope.Split(' '), StringComparer.Ordinal).Any()
        )
        {
            throw new ServiceUnavailableException(FailureReasons.WorkloadTokenRejected);
        }

        return result;
    }
}
