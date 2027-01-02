using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// The calls of the TaxBandits API 1.7.3 that file an employment return. The keys are signed into a token and never sent
/// or logged themselves.
/// </summary>
public sealed class TaxBanditsClient
{
    private static readonly JsonNodeOptions _nodeOptions = new() { PropertyNameCaseInsensitive = true };

    // The token is good for an hour.
    private static readonly TimeSpan _tokenLife = TimeSpan.FromMinutes(50);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP clients.</param>
    /// <param name="cache">Keeps the token between calls.</param>
    /// <param name="clock">The clock.</param>
    public TaxBanditsClient(IHttpClientFactory httpClientFactory, IMemoryCache cache, IClock clock)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _clock = clock;
    }

    /// <summary>
    /// Signs in and returns the token of the calls.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="fresh">Whether to sign in again even with a token at hand, to check the keys.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The token.</returns>
    /// <exception cref="TaxBanditsSignInException">TaxBandits refused the keys.</exception>
    public async Task<string> SignInAsync(TaxBanditsKeys keys, bool fresh = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var cacheKey = CacheKey(keys);

        if (!fresh && _cache.TryGetValue(cacheKey, out string cached))
        {
            return cached;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, keys.SignInAddress);

        // The header is named Authentication, not Authorization.
        request.Headers.TryAddWithoutValidation("Authentication", Sign(keys, new DateTimeOffset(_clock.UtcNow, TimeSpan.Zero).ToUnixTimeSeconds()));

        using var response = await _httpClientFactory.CreateClient(TaxBanditsConstants.HttpClientName).SendAsync(request, cancellationToken);

        if ((int)response.StatusCode >= 500)
        {
            response.EnsureSuccessStatusCode();
        }

        var body = await ReadAsync(response, cancellationToken);
        var token = response.IsSuccessStatusCode ? TaxBanditsAnswer.Text(body, "AccessToken") : null;

        if (token is null)
        {
            _cache.Remove(cacheKey);

            throw new TaxBanditsSignInException(new TaxBanditsAnswer(response.StatusCode, body, null).ListErrors() is [var error, ..] ? error : TaxBanditsAnswer.Text(body, "StatusMessage"));
        }

        return _cache.Set(cacheKey, token, _tokenLife);
    }

    /// <summary>
    /// Saves a return with TaxBandits: a new one, or the correction of one it holds already.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="formName">The form, such as <c>Form941</c>.</param>
    /// <param name="content">The return.</param>
    /// <param name="isUpdate">Whether TaxBandits holds it already.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    public Task<TaxBanditsAnswer> SaveAsync(TaxBanditsKeys keys, string formName, JsonObject content, bool isUpdate, CancellationToken cancellationToken = default)
        => SendAsync(keys, isUpdate ? HttpMethod.Put : HttpMethod.Post, formName, isUpdate ? "Update" : "Create", content, cancellationToken);

    /// <summary>
    /// Sends a saved return to the Internal Revenue Service.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="formName">The form.</param>
    /// <param name="id">The return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    public Task<TaxBanditsAnswer> TransmitAsync(TaxBanditsKeys keys, string formName, TaxBanditsReturnId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        return TransmitAsync(keys, formName, id, [id.RecordId], cancellationToken);
    }

    /// <summary>
    /// Sends a saved return to the Internal Revenue Service.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="formName">The form.</param>
    /// <param name="id">The return.</param>
    /// <param name="recordIds">The records to send.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    public Task<TaxBanditsAnswer> TransmitAsync(TaxBanditsKeys keys, string formName, TaxBanditsReturnId id, IReadOnlyList<string> recordIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(recordIds);

        return SendAsync(keys, HttpMethod.Post, formName, "Transmit", new JsonObject { ["SubmissionId"] = id.SubmissionId, ["RecordIds"] = new JsonArray([.. recordIds.Select(recordId => (JsonNode)recordId)]) }, cancellationToken);
    }

    /// <summary>
    /// Asks a state to let TaxBandits file for an employer, or says that the employer approved it there.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="formName">The state's return.</param>
    /// <param name="businessId">The employer's id at TaxBandits.</param>
    /// <param name="account">The employer's account with the state.</param>
    /// <param name="isApproved">Whether the employer approved it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    public Task<TaxBanditsAnswer> AuthorizeAsync(TaxBanditsKeys keys, string formName, string businessId, string account, bool isApproved, CancellationToken cancellationToken = default)
        => SendAsync(keys, HttpMethod.Post, formName, isApproved ? TaxBanditsStateReturns.ApproveAction : TaxBanditsStateReturns.RequestAction, new JsonObject { ["Businesses"] = new JsonArray(new JsonObject { ["BusinessId"] = businessId, ["UIIdNum"] = account }) }, cancellationToken);

    /// <summary>
    /// Asks where a return is.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="formName">The form.</param>
    /// <param name="id">The return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answer.</returns>
    public Task<TaxBanditsAnswer> GetStatusAsync(TaxBanditsKeys keys, string formName, TaxBanditsReturnId id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        return SendAsync(keys, HttpMethod.Get, formName, $"Status?SubmissionId={Uri.EscapeDataString(id.SubmissionId)}{(id.RecordId is null ? string.Empty : $"&RecordIds={Uri.EscapeDataString(id.RecordId)}")}", null, cancellationToken);
    }

    /// <summary>
    /// Signs the keys into the token that signs in: a JSON Web Signature with HMAC SHA-256.
    /// </summary>
    /// <param name="keys">The keys.</param>
    /// <param name="issuedAt">The time, in seconds since 1970.</param>
    /// <returns>The token.</returns>
    internal static string Sign(TaxBanditsKeys keys, long issuedAt)
    {
        var head = WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
        var payload = WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new { iss = keys.ClientId, sub = keys.ClientId, aud = keys.UserToken, iat = issuedAt }));
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(keys.ClientSecret), Encoding.ASCII.GetBytes($"{head}.{payload}"));

        return $"{head}.{payload}.{WebEncoders.Base64UrlEncode(signature)}";
    }

    // The secrets are part of it, hashed, so a token isn't used with keys that didn't get it.
    private static string CacheKey(TaxBanditsKeys keys)
        => $"TaxBandits:{keys.IsTest}:{keys.ClientId}:{Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[] { keys.ClientSecret, keys.UserToken })))}";

    private async Task<TaxBanditsAnswer> SendAsync(TaxBanditsKeys keys, HttpMethod method, string formName, string action, JsonObject content, CancellationToken cancellationToken)
    {
        var token = await SignInAsync(keys, cancellationToken: cancellationToken);

        using var request = new HttpRequestMessage(method, new Uri(keys.BaseAddress, TaxBanditsStateReturns.IsReturn(formName) ? TaxBanditsStateReturns.AddressOf(formName, action) : $"{formName}/{action}"));

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (content is not null)
        {
            request.Content = JsonContent.Create(content);
        }

        using var response = await _httpClientFactory.CreateClient(TaxBanditsConstants.HttpClientName).SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            _cache.Remove(CacheKey(keys));

            throw new TaxBanditsSignInException(TaxBanditsAnswer.Text(await ReadAsync(response, cancellationToken), "StatusMessage"));
        }

        if ((int)response.StatusCode >= 500)
        {
            response.EnsureSuccessStatusCode();
        }

        return new TaxBanditsAnswer(response.StatusCode, await ReadAsync(response, cancellationToken), formName);
    }

    private static async Task<JsonObject> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken), _nodeOptions) as JsonObject;
        }
        catch (JsonException)
        {
            // Not an answer of TaxBandits, such as a proxy's page; the status says enough.
            return null;
        }
    }
}
