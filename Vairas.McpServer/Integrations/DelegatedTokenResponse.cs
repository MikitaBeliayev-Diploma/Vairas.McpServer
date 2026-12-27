namespace Vairas.McpServer.Integrations;

/// <summary>The token endpoint reply to a token exchange.</summary>
internal sealed record DelegatedTokenResponse(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("issued_token_type")] string IssuedTokenType,
    [property: JsonPropertyName("token_type")] string TokenType,
    [property: JsonPropertyName("expires_in")] int ExpiresIn,
    string Scope
);
