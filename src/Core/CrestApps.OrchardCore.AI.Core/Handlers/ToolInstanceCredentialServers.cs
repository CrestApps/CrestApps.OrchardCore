using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Parameters;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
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
    /// Whether the stored password of an HTTP API request tool would go to another server. It goes to the token endpoint
    /// with OAuth 2.0 and to the API itself with Basic authentication, so one kept for a token endpoint moves as soon as the
    /// tool stops using OAuth 2.0.
    /// </summary>
    /// <param name="current">The stored settings.</param>
    /// <param name="baseUrl">The new base URL.</param>
    /// <param name="authenticationType">The new authentication type.</param>
    /// <param name="tokenEndpoint">The new token endpoint.</param>
    /// <returns><see langword="true"/> when the password moves.</returns>
    public static bool HasPasswordMoved(HttpApiRequestToolSettings current, string baseUrl, HttpApiRequestAuthenticationType authenticationType, string tokenEndpoint)
        => HasMoved(current, baseUrl, authenticationType, tokenEndpoint) ||
            (current.AuthenticationType == HttpApiRequestAuthenticationType.OAuth2 && authenticationType != HttpApiRequestAuthenticationType.OAuth2);

    /// <summary>
    /// Whether the secret parameters of an HTTP API request tool would go to another server. They are only sent to the API,
    /// so another way of signing in doesn't move them.
    /// </summary>
    /// <param name="current">The stored settings.</param>
    /// <param name="baseUrl">The new base URL.</param>
    /// <returns><see langword="true"/> when the parameters move.</returns>
    public static bool HaveParametersMoved(HttpApiRequestToolSettings current, string baseUrl)
    {
        ArgumentNullException.ThrowIfNull(current);

        return !CredentialDestination.IsSameServer(current.BaseUrl, baseUrl);
    }

    /// <summary>
    /// Gets the values of a tool instance's secret parameters, which are sent to its server as a header, a query string value
    /// or a part of the path or body.
    /// </summary>
    /// <param name="instance">The tool instance.</param>
    /// <returns>The protected values, keyed by the name of the parameter.</returns>
    public static IReadOnlyDictionary<string, string> GetSecretParameters(AIToolInstance instance)
    {
        ArgumentNullException.ThrowIfNull(instance);

        var secrets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var parameter in AIToolParameterBinder.GetParameters(instance))
        {
            if (parameter is { IsSecret: true, Name: not null } && ProtectedSettingExtensions.HasSecret(parameter.DefaultValue?.ToString()))
            {
                secrets[parameter.Name] = parameter.DefaultValue.ToString();
            }
        }

        return secrets;
    }

    /// <summary>
    /// Removes the values of a tool instance's secret parameters, because the instance moves to another server. The instance
    /// can't be saved until they are entered again.
    /// </summary>
    /// <param name="instance">The tool instance.</param>
    public static void RemoveSecretParameters(AIToolInstance instance)
    {
        if (GetSecretParameters(instance).Count == 0)
        {
            return;
        }

        instance.Alter<AIToolInstanceParametersMetadata>(metadata =>
        {
            foreach (var parameter in metadata.Parameters.Where(parameter => parameter?.IsSecret == true))
            {
                parameter.DefaultValue = null;
            }
        });
    }

    /// <summary>
    /// Copies a tool instance to validate a change that can't enter its credentials, such as a recipe or a chat. A secret
    /// parameter without a value counts as entered, as the other credentials do: it is entered on the instance's page.
    /// </summary>
    /// <param name="instance">The tool instance.</param>
    /// <returns>The copy to validate, as the store reads it.</returns>
    public static AIToolInstance CopyToValidate(AIToolInstance instance)
    {
        var copy = AISourceCatalogApi.AsStored(instance);

        copy?.Alter<AIToolInstanceParametersMetadata>(metadata =>
        {
            foreach (var parameter in metadata.Parameters?.Where(parameter => parameter is { IsSecret: true, DefaultValue: null }) ?? [])
            {
                parameter.DefaultValue = "-";
            }
        });

        return copy;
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
