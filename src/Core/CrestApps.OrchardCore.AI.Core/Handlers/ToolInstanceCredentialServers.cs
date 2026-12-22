using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

/// <summary>
/// Tells whether a change of a tool instance would send its stored credentials to another server than the one they were
/// entered for. The admin editors and the changes made as JSON, such as a recipe, use the same rule.
/// </summary>
public static class ToolInstanceCredentialServers
{
    /// <summary>
    /// Whether the stored credentials of an HTTP API request tool would go to another server.
    /// </summary>
    /// <param name="current">The stored settings.</param>
    /// <param name="baseUrl">The new base URL.</param>
    /// <param name="authenticationType">The new way of signing in.</param>
    /// <param name="tokenEndpoint">The new token endpoint.</param>
    /// <returns>
    /// <see langword="true"/> when the base URL moves, or when the tool gets its tokens from a token endpoint the
    /// credentials were not sent to before.
    /// </returns>
    public static bool HasMoved(HttpApiRequestToolSettings current, string baseUrl, HttpApiRequestAuthenticationType authenticationType, string tokenEndpoint)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (!CredentialDestination.IsSameServer(current.BaseUrl, baseUrl))
        {
            return true;
        }

        if (authenticationType != HttpApiRequestAuthenticationType.OAuth2 || string.IsNullOrWhiteSpace(tokenEndpoint))
        {
            return false;
        }

        // A password kept for Basic authentication was never meant for a token endpoint.
        return current.AuthenticationType != HttpApiRequestAuthenticationType.OAuth2 ||
            string.IsNullOrWhiteSpace(current.TokenEndpoint) ||
            !CredentialDestination.IsSameServer(current.TokenEndpoint, tokenEndpoint);
    }

    /// <summary>
    /// Whether the stored key of an Algolia search tool would go to another server: the application ID names it.
    /// </summary>
    /// <param name="currentApplicationId">The stored application ID.</param>
    /// <param name="applicationId">The new application ID.</param>
    /// <returns><see langword="true"/> when the server changes.</returns>
    public static bool HasAlgoliaMoved(string currentApplicationId, string applicationId)
        => !CredentialDestination.IsSameServer(GetAlgoliaAddress(currentApplicationId), GetAlgoliaAddress(applicationId));

    // The address CrestApps.Core searches an Algolia application at.
    private static string GetAlgoliaAddress(string applicationId)
        => string.IsNullOrWhiteSpace(applicationId) ? null : $"https://{applicationId.Trim()}-dsn.algolia.net";
}
