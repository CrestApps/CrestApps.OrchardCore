namespace CrestApps.OrchardCore.AccountingSync.Core.Providers;

/// <summary>
/// What an accounting package's API is reached with: read from the accounting settings and the Data Connection they
/// name. The connection holds the API address, the token address and the OAuth client id, and keeps the client secret
/// encrypted; the refresh token is a text secret, because the package replaces it as it is used.
/// </summary>
/// <param name="ConnectionId">The id of the Data Connection.</param>
/// <param name="BaseUrl">The address of the API, without a trailing slash.</param>
/// <param name="TokenUrl">The address of the OAuth token endpoint.</param>
/// <param name="ClientId">The OAuth client id.</param>
/// <param name="ClientSecret">The OAuth client secret.</param>
/// <param name="CompanyId">The company (QuickBooks Online realm, Xero tenant) the site's books are in.</param>
/// <param name="RefreshTokenSecretName">The name of the text secret that holds the refresh token.</param>
public sealed record AccountingApiConnection(
    string ConnectionId,
    string BaseUrl,
    string TokenUrl,
    string ClientId,
    string ClientSecret,
    string CompanyId,
    string RefreshTokenSecretName);
