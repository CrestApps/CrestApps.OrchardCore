namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// The error codes the site adds to those of the providers.
/// </summary>
public static class OAuthTokenErrors
{
    /// <summary>
    /// The provider could not be reached, or did not answer in time.
    /// </summary>
    public const string Unreachable = "unreachable";

    /// <summary>
    /// The provider answered without an access token.
    /// </summary>
    public const string InvalidResponse = "invalid_response";

    /// <summary>
    /// The address of the token endpoint is not an absolute HTTPS address, so nothing was sent to it.
    /// </summary>
    public const string InsecureEndpoint = "insecure_token_endpoint";
}
