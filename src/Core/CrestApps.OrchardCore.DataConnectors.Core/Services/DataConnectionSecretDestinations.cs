using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;

namespace CrestApps.OrchardCore.DataConnectors.Services;

/// <summary>
/// Keeps the stored secrets of a data connection with the places they were entered for. An editor never shows a stored
/// secret and a recipe never carries one, so whoever changes a connection's server may not know its secrets, and they must
/// not be sent to the new server.
/// </summary>
public static class DataConnectionSecretDestinations
{
    private const string ProtectionMarker = "\u001fprotection ";

    /// <summary>
    /// Gets where each secret of a connection is sent, as its connector names the places.
    /// </summary>
    /// <param name="connectorManager">The registered connectors.</param>
    /// <param name="connection">The connection.</param>
    /// <returns>The places, as text that is only compared, keyed by the name of the secret.</returns>
    public static IReadOnlyDictionary<string, string> Get(IDataConnectorManager connectorManager, DataConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connectorManager);
        ArgumentNullException.ThrowIfNull(connection);

        if (connectorManager.GetConnector(connection.Connector)?.GetSecretDestinations(connection) is { } destinations)
        {
            return destinations;
        }

        // A connector that doesn't tell where its secrets go: any other setting may name the place.
        var settings = JsonSerializer.Serialize(connection.Properties ?? new Dictionary<string, object>());

        var places = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var name in GetStoredNames(connection))
        {
            // Two recipes may have stored a secret under names that differ only in case.
            places[name] = settings;
        }

        return places;
    }

    /// <summary>
    /// Adds to a place how well the connection protects the secrets on their way there, for a connector with settings that
    /// weaken it, such as one that turns encryption off. A stored secret is then kept while the place stays the same and the
    /// protection doesn't get weaker; a stronger one never asks for the secret again.
    /// </summary>
    /// <param name="place">The place a secret is sent to.</param>
    /// <param name="level">The protection of the connection; a higher level protects more.</param>
    /// <returns>The place to return from <see cref="IDataConnector.GetSecretDestinations"/>.</returns>
    public static string WithProtection(string place, int level)
        => string.Create(CultureInfo.InvariantCulture, $"{place}{ProtectionMarker}{level}");

    /// <summary>
    /// Removes the stored secrets a change of the connection would send to another place than before, or there less protected.
    /// </summary>
    /// <param name="secretManager">The manager of the connection's secrets.</param>
    /// <param name="connection">The changed connection.</param>
    /// <param name="before">Where the secrets were sent before the change.</param>
    /// <param name="after">Where they are sent after the change.</param>
    /// <returns>The names of the removed secrets, empty when every secret stays where it was.</returns>
    public static IReadOnlyList<string> RemoveMoved(
        IDataConnectionSecretManager secretManager,
        DataConnection connection,
        IReadOnlyDictionary<string, string> before,
        IReadOnlyDictionary<string, string> after)
    {
        ArgumentNullException.ThrowIfNull(secretManager);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        // A secret that was stored but not sent anywhere has no place either: nobody knows what it was entered for.
        var names = GetStoredNames(connection)
            .Where(name => secretManager.Has(connection, name) &&
                after.TryGetValue(name, out var next) &&
                !(before.TryGetValue(name, out var current) && IsKept(current, next)))
            .ToArray();

        foreach (var name in names)
        {
            secretManager.Remove(connection, name);
        }

        return names;
    }

    /// <summary>
    /// Gets where the secrets of an HTTP-based connection are sent: to its server, or to the token endpoint or issuer it
    /// signs in at.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns>The places, keyed by the name of the secret.</returns>
    public static IReadOnlyDictionary<string, string> GetHttp(DataConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var settings = connection.GetOrCreate<HttpConnectionSettings>();
        var authentication = settings.Authentication ?? new HttpAuthenticationSettings();
        var destinations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var api = $"api {GetServer(settings.BaseUrl)}";

        switch (authentication.Type)
        {
            case HttpAuthenticationType.ApiKey:
                destinations[HttpAuthenticationSecrets.ApiKey] = api;
                break;

            case HttpAuthenticationType.Basic:
                destinations[HttpAuthenticationSecrets.Password] = api;
                break;

            case HttpAuthenticationType.Bearer:
                destinations[HttpAuthenticationSecrets.BearerToken] = api;
                break;

            // The token these secrets buy is sent to the API, so its server counts too.
            case HttpAuthenticationType.OAuth2:
                AddSignIn($"token {GetServer(authentication.TokenUrl)}, {api}");
                break;

            case HttpAuthenticationType.OpenIdConnect:
                AddSignIn($"issuer {GetServer(authentication.Authority)}, {api}");
                break;
        }

        return destinations;

        void AddSignIn(string place)
        {
            destinations[HttpAuthenticationSecrets.ClientSecret] = place;

            if (authentication.GrantType == OAuthGrantType.Password)
            {
                destinations[HttpAuthenticationSecrets.Password] = place;
            }
        }
    }

    private static bool IsKept(string current, string next)
    {
        if (string.Equals(current, next, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return TrySplitProtection(current, out var currentPlace, out var currentLevel) &&
            TrySplitProtection(next, out var nextPlace, out var nextLevel) &&
            string.Equals(currentPlace, nextPlace, StringComparison.OrdinalIgnoreCase) &&
            nextLevel >= currentLevel;
    }

    // The last marker is the one the connector added: the place may hold text a person entered.
    private static bool TrySplitProtection(string destination, out string place, out int level)
    {
        var index = destination?.LastIndexOf(ProtectionMarker, StringComparison.Ordinal) ?? -1;

        place = index < 0 ? null : destination[..index];
        level = 0;

        return index >= 0 && int.TryParse(destination.AsSpan(index + ProtectionMarker.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out level);
    }

    // Every name as it is stored: a connection may hold a secret under two names that differ only in case.
    private static IEnumerable<string> GetStoredNames(DataConnection connection)
        => (connection.Secrets?.Keys ?? Enumerable.Empty<string>())
            .Union(connection.SecretNames?.Keys ?? Enumerable.Empty<string>(), StringComparer.Ordinal);

    private static string GetServer(string address)
        => Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.IdnHost)
            ? $"{uri.Scheme}://{uri.IdnHost}:{uri.Port}"
            : address?.Trim();
}
