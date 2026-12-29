using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.DataConnectors.Http;

namespace CrestApps.OrchardCore.DataConnectors.OAuth;

/// <summary>
/// Posts a grant to an OAuth 2.0 token endpoint and reads the answer. Nothing it returns holds a secret but the tokens.
/// </summary>
public static class OAuthTokenClient
{
    private const int DefaultLifetimeSeconds = 3600;
    private const int MaxErrorLength = 100;

    /// <summary>
    /// Asks for a token.
    /// </summary>
    /// <param name="client">The HTTP client to call the endpoint with.</param>
    /// <param name="endpoint">The endpoint and the app.</param>
    /// <param name="grant">The parameters of the grant, without the app's credentials.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The tokens, or what went wrong.</returns>
    public static async Task<OAuthTokenResponse> RequestAsync(HttpClient client, OAuthTokenEndpoint endpoint, IEnumerable<KeyValuePair<string, string>> grant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(grant);

        if (!Uri.TryCreate(endpoint.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
        {
            return new OAuthTokenResponse { Error = OAuthTokenErrors.InsecureEndpoint };
        }

        var form = grant.ToList();

        using var request = new HttpRequestMessage(HttpMethod.Post, url);

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        if (endpoint.ClientAuthentication == OAuthClientAuthentication.RequestBody)
        {
            form.Add(new("client_id", endpoint.ClientId));

            if (!string.IsNullOrEmpty(endpoint.ClientSecret))
            {
                form.Add(new("client_secret", endpoint.ClientSecret));
            }
        }
        else
        {
            // RFC 6749 section 2.3.1: the id and the secret are form-encoded before they are joined.
            var credentials = $"{Uri.EscapeDataString(endpoint.ClientId ?? string.Empty)}:{Uri.EscapeDataString(endpoint.ClientSecret ?? string.Empty)}";

            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
        }

        request.Content = new FormUrlEncodedContent(form);

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);

            return Read(await response.Content.ReadAsStringAsync(cancellationToken), response.StatusCode, response.IsSuccessStatusCode);
        }
        catch (Exception exception) when (exception is HttpRequestException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The exception never carries the form, but its text adds nothing a person can act on.
            return new OAuthTokenResponse { Error = OAuthTokenErrors.Unreachable, IsTransient = true };
        }
    }

    private static OAuthTokenResponse Read(string body, HttpStatusCode statusCode, bool succeeded)
    {
        var status = (int)statusCode;
        JsonElement root = default;

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);

            root = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            // Not JSON, such as the page of a proxy: the status alone says what happened.
        }

        var error = Text(root, "error");

        if (!succeeded || error is not null)
        {
            return new OAuthTokenResponse
            {
                Error = error is null ? status.ToString(CultureInfo.InvariantCulture) : error[..Math.Min(error.Length, MaxErrorLength)],
                IsTransient = status is 408 or 429 || status >= 500,
            };
        }

        var accessToken = Text(root, "access_token");

        if (accessToken is null)
        {
            return new OAuthTokenResponse { Error = OAuthTokenErrors.InvalidResponse, IsTransient = true };
        }

        return new OAuthTokenResponse
        {
            AccessToken = accessToken,
            RefreshToken = Text(root, "refresh_token"),
            IdToken = Text(root, "id_token"),
            ExpiresIn = root.TryGetProperty("expires_in", out var expires) && expires.ValueKind == JsonValueKind.Number && expires.TryGetInt32(out var seconds) && seconds > 0
                ? seconds
                : DefaultLifetimeSeconds,
        };
    }

    private static string Text(JsonElement root, string name)
        => root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty(name, out var value) &&
            value.ValueKind == JsonValueKind.String &&
            value.GetString() is { Length: > 0 } text
                ? text
                : null;
}
