using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Plaid.Models;

namespace CrestApps.OrchardCore.Plaid.Services;

/// <summary>
/// The Plaid calls the module makes, as plain JSON over the named <see cref="PlaidConstants.HttpClientName"/> client.
/// The client id and secret go in Plaid's headers, never in a body or a log.
/// </summary>
public sealed class PlaidClient
{
    /// <summary>
    /// Marks a request that is safe to send again when it fails on the way: the resilience pipeline retries only those.
    /// </summary>
    public static readonly HttpRequestOptionsKey<bool> RetryableKey = new("CrestApps.Plaid.Retryable");

    private const string ApiVersion = "2020-09-14";

    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlaidClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    public PlaidClient(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    /// <summary>
    /// Makes a link token. By default it is for Auth, United States checking and savings accounts only; the request's
    /// products, account filters and countries change that. With an access token, Link opens in update mode for that
    /// item, and products and filters are not sent.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="request">Who and where.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The token.</returns>
    public Task<PlaidLinkTokenResponse> CreateLinkTokenAsync(PlaidCredentials credentials, PlaidLinkTokenRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.ClientUserId);

        var countryCodes = request.CountryCodes is { Count: > 0 } ? request.CountryCodes : ["US"];

        var body = new JsonObject
        {
            ["client_name"] = Truncate(string.IsNullOrWhiteSpace(request.ClientName) ? "Payments" : request.ClientName.Trim(), 30),
            ["language"] = string.IsNullOrWhiteSpace(request.Language) ? "en" : request.Language,
            ["country_codes"] = ToJsonArray(countryCodes),
            ["user"] = new JsonObject { ["client_user_id"] = request.ClientUserId },
        };

        if (!string.IsNullOrEmpty(request.AccessToken))
        {
            body["access_token"] = request.AccessToken;
        }
        else
        {
            var products = request.Products is { Count: > 0 } ? request.Products : ["auth"];

            body["products"] = ToJsonArray(products);

            if (request.AccountFilters is { Count: > 0 })
            {
                var filters = new JsonObject();

                foreach (var (type, subtypes) in request.AccountFilters)
                {
                    if (!string.IsNullOrEmpty(type) && subtypes is { Count: > 0 })
                    {
                        filters[type] = new JsonObject { ["account_subtypes"] = ToJsonArray(subtypes) };
                    }
                }

                if (filters.Count > 0)
                {
                    body["account_filters"] = filters;
                }
            }

            if (request.TransactionsDaysRequested is { } days && products.Contains("transactions", StringComparer.Ordinal))
            {
                body["transactions"] = new JsonObject { ["days_requested"] = Math.Clamp(days, 1, 730) };
            }
        }

        if (!string.IsNullOrEmpty(request.WebhookUrl))
        {
            body["webhook"] = request.WebhookUrl;
        }

        return SendAsync<PlaidLinkTokenResponse>(credentials, "link/token/create", body, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Exchanges the public token Plaid Link returned for an access token. Never retried: a public token works once.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="publicToken">The public token.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The access token and the item's id.</returns>
    public Task<PlaidPublicTokenExchangeResponse> ExchangePublicTokenAsync(PlaidCredentials credentials, string publicToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(publicToken);

        return SendAsync<PlaidPublicTokenExchangeResponse>(credentials, "item/public_token/exchange", new JsonObject { ["public_token"] = publicToken }, retryable: false, cancellationToken);
    }

    /// <summary>
    /// Reads the ACH numbers of one account of an item.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="accessToken">The item's access token.</param>
    /// <param name="accountId">Plaid's id of the account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The account and its numbers.</returns>
    public Task<PlaidAuthResponse> GetAuthAsync(PlaidCredentials credentials, string accessToken, string accountId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessToken);
        ArgumentException.ThrowIfNullOrEmpty(accountId);

        var body = new JsonObject
        {
            ["access_token"] = accessToken,
            ["options"] = new JsonObject { ["account_ids"] = new JsonArray(accountId) },
        };

        return SendAsync<PlaidAuthResponse>(credentials, "auth/get", body, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Lists every account of an item, with its balances.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="accessToken">The item's access token.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The accounts and the item.</returns>
    public Task<PlaidAccountsResponse> GetAccountsAsync(PlaidCredentials credentials, string accessToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessToken);

        return SendAsync<PlaidAccountsResponse>(credentials, "accounts/get", new JsonObject { ["access_token"] = accessToken }, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Reads one page of <c>/transactions/sync</c>. Safe to send again: the same cursor gives the same page.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="request">The access token, cursor and page size.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The page.</returns>
    public Task<PlaidTransactionsSyncResponse> SyncTransactionsAsync(PlaidCredentials credentials, PlaidTransactionsSyncRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.AccessToken);

        var body = new JsonObject
        {
            ["access_token"] = request.AccessToken,
            ["count"] = Math.Clamp(request.Count, 1, 500),
        };

        if (!string.IsNullOrEmpty(request.Cursor))
        {
            body["cursor"] = request.Cursor;
        }

        var options = new JsonObject();

        if (request.IncludeOriginalDescription)
        {
            options["include_original_description"] = true;
        }

        if (!string.IsNullOrEmpty(request.AccountId))
        {
            options["account_id"] = request.AccountId;
        }

        if (options.Count > 0)
        {
            body["options"] = options;
        }

        return SendAsync<PlaidTransactionsSyncResponse>(credentials, "transactions/sync", body, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Reads a bank's name and id.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="institutionId">Plaid's id of the bank.</param>
    /// <param name="countryCodes">The two-letter country codes to search, or <see langword="null"/> for the United States.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The bank.</returns>
    public async Task<PlaidInstitution> GetInstitutionAsync(PlaidCredentials credentials, string institutionId, IEnumerable<string> countryCodes = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(institutionId);

        var codes = countryCodes?.Where(code => !string.IsNullOrWhiteSpace(code)).ToList() is { Count: > 0 } list ? list : ["US"];

        var body = new JsonObject
        {
            ["institution_id"] = institutionId,
            ["country_codes"] = ToJsonArray(codes),
        };

        var response = await SendAsync<PlaidInstitutionResponse>(credentials, "institutions/get_by_id", body, retryable: true, cancellationToken);

        return response.Institution;
    }

    /// <summary>
    /// Changes the webhook URL Plaid sends an item's webhooks to. Safe to send again: the same URL gives the same item.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="accessToken">The item's access token.</param>
    /// <param name="webhookUrl">The new webhook URL, an absolute address.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The item, with the webhook URL Plaid now holds.</returns>
    public async Task<PlaidItemInfo> UpdateItemWebhookAsync(PlaidCredentials credentials, string accessToken, string webhookUrl, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessToken);
        ArgumentException.ThrowIfNullOrEmpty(webhookUrl);

        if (!Uri.TryCreate(webhookUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("The webhook URL must be an absolute HTTP or HTTPS address.", nameof(webhookUrl));
        }

        var body = new JsonObject
        {
            ["access_token"] = accessToken,
            ["webhook"] = uri.AbsoluteUri,
        };

        var response = await SendAsync<PlaidItemResponse>(credentials, "item/webhook/update", body, retryable: true, cancellationToken);

        return response.Item;
    }

    /// <summary>
    /// Removes an item, so its access token stops working and Plaid stops billing for it.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="accessToken">The item's access token.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task RemoveItemAsync(PlaidCredentials credentials, string accessToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(accessToken);

        await SendAsync<JsonObject>(credentials, "item/remove", new JsonObject { ["access_token"] = accessToken }, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Asks Plaid to approve a transfer (<c>/transfer/authorization/create</c>). Safe to send again with the same
    /// idempotency key, which Plaid keeps for 48 hours.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="request">The transfer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The decision.</returns>
    public Task<PlaidTransferAuthorizationResponse> AuthorizeTransferAsync(PlaidCredentials credentials, PlaidTransferAuthorizationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.AccessToken);
        ArgumentException.ThrowIfNullOrEmpty(request.AccountId);
        ArgumentException.ThrowIfNullOrEmpty(request.LegalName);

        var body = new JsonObject
        {
            ["access_token"] = request.AccessToken,
            ["account_id"] = request.AccountId,
            ["type"] = request.Type,
            ["network"] = request.Network,
            ["amount"] = Amount(request.Amount),
            ["ach_class"] = request.AchClass,
            ["user"] = new JsonObject { ["legal_name"] = Truncate(request.LegalName.Trim(), 100) },
            ["iso_currency_code"] = string.IsNullOrEmpty(request.IsoCurrencyCode) ? "USD" : request.IsoCurrencyCode,
        };

        if (!string.IsNullOrEmpty(request.IdempotencyKey))
        {
            body["idempotency_key"] = Truncate(request.IdempotencyKey, 50);
        }

        if (!string.IsNullOrWhiteSpace(request.LedgerId))
        {
            body["ledger_id"] = request.LedgerId.Trim();
        }

        return SendAsync<PlaidTransferAuthorizationResponse>(credentials, "transfer/authorization/create", body, retryable: !string.IsNullOrEmpty(request.IdempotencyKey), cancellationToken);
    }

    /// <summary>
    /// Creates the transfer an authorization approved (<c>/transfer/create</c>). Safe to send again: the authorization
    /// is its idempotency key.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="request">The transfer.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The transfer.</returns>
    public Task<PlaidTransferResponse> CreateTransferAsync(PlaidCredentials credentials, PlaidTransferCreateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(request.AccessToken);
        ArgumentException.ThrowIfNullOrEmpty(request.AccountId);
        ArgumentException.ThrowIfNullOrEmpty(request.AuthorizationId);

        var body = new JsonObject
        {
            ["access_token"] = request.AccessToken,
            ["account_id"] = request.AccountId,
            ["authorization_id"] = request.AuthorizationId,
            ["description"] = Truncate(string.IsNullOrWhiteSpace(request.Description) ? "PAYMENT" : request.Description.Trim(), 15),
        };

        if (request.Metadata is { Count: > 0 })
        {
            var metadata = new JsonObject();

            foreach (var (key, value) in request.Metadata.Where(entry => !string.IsNullOrEmpty(entry.Key) && entry.Value is not null).Take(50))
            {
                metadata[Truncate(key, 40)] = Truncate(value, 500);
            }

            body["metadata"] = metadata;
        }

        return SendAsync<PlaidTransferResponse>(credentials, "transfer/create", body, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Reads the transfer events after an event id (<c>/transfer/event/sync</c>). Safe to send again.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="afterId">The largest event id already read, or 0.</param>
    /// <param name="count">How many to read, 1 to 500.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The events.</returns>
    public Task<PlaidTransferEventSyncResponse> SyncTransferEventsAsync(PlaidCredentials credentials, long afterId, int count = 500, CancellationToken cancellationToken = default)
    {
        var body = new JsonObject
        {
            ["after_id"] = Math.Max(0, afterId),
            ["count"] = Math.Clamp(count, 1, 500),
        };

        return SendAsync<PlaidTransferEventSyncResponse>(credentials, "transfer/event/sync", body, retryable: true, cancellationToken);
    }

    /// <summary>
    /// Makes an item from an account and routing number (<c>/transfer/migrate_account</c>), so money can be sent to an
    /// account that was not linked through Plaid Link. Plaid enables it on request. Never retried: each call makes an
    /// item.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="accountNumber">The account number. Never log it.</param>
    /// <param name="routingNumber">The ACH routing number.</param>
    /// <param name="isSavings">Whether it is a savings account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The item's access token and account id.</returns>
    public Task<PlaidMigrateAccountResponse> MigrateAccountAsync(PlaidCredentials credentials, string accountNumber, string routingNumber, bool isSavings, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(accountNumber);
        ArgumentException.ThrowIfNullOrEmpty(routingNumber);

        var body = new JsonObject
        {
            ["account_number"] = accountNumber.Replace(" ", string.Empty, StringComparison.Ordinal),
            ["routing_number"] = routingNumber.Trim(),
            ["account_type"] = isSavings ? "savings" : "checking",
        };

        return SendAsync<PlaidMigrateAccountResponse>(credentials, "transfer/migrate_account", body, retryable: false, cancellationToken);
    }

    /// <summary>
    /// Reads the public key a webhook was signed with.
    /// </summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="keyId">The key's id, from the webhook's signature header.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The key.</returns>
    public async Task<PlaidWebhookVerificationKey> GetWebhookVerificationKeyAsync(PlaidCredentials credentials, string keyId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(keyId);

        var response = await SendAsync<PlaidWebhookVerificationKeyResponse>(credentials, "webhook_verification_key/get", new JsonObject { ["key_id"] = keyId }, retryable: true, cancellationToken);

        return response.Key;
    }

    private async Task<T> SendAsync<T>(PlaidCredentials credentials, string path, JsonObject body, bool retryable, CancellationToken cancellationToken)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(credentials);

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(credentials.BaseAddress, path))
        {
            Content = JsonContent.Create(body),
        };

        request.Headers.Add("PLAID-CLIENT-ID", credentials.ClientId);
        request.Headers.Add("PLAID-SECRET", credentials.Secret);
        request.Headers.Add("Plaid-Version", ApiVersion);
        request.Options.Set(RetryableKey, retryable);

        var client = _httpClientFactory.CreateClient(PlaidConstants.HttpClientName);

        using var response = await client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            PlaidError error = null;

            try
            {
                error = await response.Content.ReadFromJsonAsync<PlaidError>(PlaidJsonSerializerOptions.Default, cancellationToken);
            }
            catch (JsonException)
            {
                // Not Plaid's error shape, such as a proxy's page; the status says enough.
            }

            throw new PlaidApiException(response.StatusCode, error);
        }

        return await response.Content.ReadFromJsonAsync<T>(PlaidJsonSerializerOptions.Default, cancellationToken)
            ?? throw new PlaidApiException(response.StatusCode, new PlaidError { ErrorType = "API_ERROR", ErrorCode = "EMPTY_RESPONSE" });
    }

    private static JsonArray ToJsonArray(IEnumerable<string> values)
        => new([.. values.Select(value => (JsonNode)JsonValue.Create(value))]);

    private static string Amount(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static string Truncate(string value, int length)
        => value.Length <= length ? value : value[..length];
}
