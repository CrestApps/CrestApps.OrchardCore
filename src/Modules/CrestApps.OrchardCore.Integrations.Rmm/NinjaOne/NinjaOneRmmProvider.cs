using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Webhooks.Core.Signatures;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm.NinjaOne;

/// <summary>
/// NinjaOne, through its public API (v2): an OAuth client-credentials token from <c>/ws/oauth/token</c>, organizations
/// from <c>/v2/organizations</c> and devices from <c>/v2/devices-detailed</c> (paged with <c>after</c>). Its condition
/// webhooks (activity type <c>CONDITION</c>) raise an alert when <c>TRIGGERED</c> and clear it when <c>RESET</c>; the
/// condition's series id is the alert key. The webhook's custom header carries the connection's webhook secret.
/// Every call goes through the egress-guarded <see cref="RmmConstants.HttpClientName"/> client.
/// </summary>
public sealed class NinjaOneRmmProvider : IRmmProvider
{
    /// <summary>The provider's technical name.</summary>
    public const string ProviderName = "NinjaOne";

    /// <summary>The header the webhook's key comes in.</summary>
    public const string KeyHeader = "X-Webhook-Key";

    /// <summary>The devices asked for per page.</summary>
    internal const int PageSize = 500;

    /// <summary>The most pages read in one sync.</summary>
    internal const int MaxPages = 200;

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<NinjaOneRmmProvider>("NinjaOne");

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IClock _clock;
    private readonly Dictionary<string, (string Token, DateTime ExpiresUtc)> _tokens = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="NinjaOneRmmProvider"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="clock">The clock.</param>
    public NinjaOneRmmProvider(IHttpClientFactory httpClientFactory, IClock clock)
    {
        _httpClientFactory = httpClientFactory;
        _clock = clock;
    }

    /// <inheritdoc/>
    public string Name => ProviderName;

    /// <inheritdoc/>
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public string SignatureHeader => KeyHeader;

    /// <inheritdoc/>
    public string SignatureScheme => SharedKeyWebhookSignatureValidator.SchemeName;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RmmOrganizationInfo>> ListOrganizationsAsync(DataConnectorContext connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var items = await GetArrayAsync(connection, "v2/organizations", cancellationToken);

        return
        [
            .. items.OfType<JsonObject>()
                .Select(item => new RmmOrganizationInfo(Text(item, "id"), Text(item, "name")))
                .Where(organization => !string.IsNullOrEmpty(organization.ExternalId)),
        ];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RmmDeviceInfo>> ListDevicesAsync(DataConnectorContext connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var devices = new List<RmmDeviceInfo>();
        string after = null;

        for (var page = 0; page < MaxPages; page++)
        {
            var path = $"v2/devices-detailed?pageSize={PageSize}" + (after is null ? string.Empty : "&after=" + Uri.EscapeDataString(after));
            var items = (await GetArrayAsync(connection, path, cancellationToken)).OfType<JsonObject>().ToList();

            devices.AddRange(items.Select(ReadDevice).Where(device => !string.IsNullOrEmpty(device.ExternalId)));

            if (items.Count < PageSize)
            {
                break;
            }

            after = Text(items[^1], "id");
        }

        return devices;
    }

    /// <inheritdoc/>
    public RmmAlertEvent ReadWebhook(string payload)
    {
        if (Parse(payload) is not { } activity)
        {
            return null;
        }

        var type = Text(activity, "activityType");

        if (!string.IsNullOrEmpty(type) && !string.Equals(type, "CONDITION", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var status = Text(activity, "statusCode") ?? Text(activity, "status");
        bool cleared;

        if (string.Equals(status, "TRIGGERED", StringComparison.OrdinalIgnoreCase))
        {
            cleared = false;
        }
        else if (status is not null && (status.Equals("RESET", StringComparison.OrdinalIgnoreCase) || status.Equals("CLEARED", StringComparison.OrdinalIgnoreCase)))
        {
            cleared = true;
        }
        else
        {
            return null;
        }

        var deviceId = Text(activity, "deviceId");
        var key = Text(activity, "seriesUid")
            ?? (deviceId is null ? null : deviceId + ":" + (Text(activity, "sourceConfigUid") ?? Text(activity, "sourceName") ?? Text(activity, "subject")));

        if (string.IsNullOrEmpty(key))
        {
            return null;
        }

        return new RmmAlertEvent
        {
            AlertKey = key,
            Cleared = cleared,
            ExternalDeviceId = deviceId,
            DeviceName = (activity["device"] as JsonObject) is { } device ? Text(device, "systemName") ?? Text(device, "displayName") : null,
            ExternalOrganizationId = Text(activity, "organizationId"),
            Severity = Text(activity, "severity"),
            Title = Text(activity, "subject") ?? Text(activity, "sourceName"),
            Message = Text(activity, "message"),
            OccurredUtc = Time(activity["activityTime"]),
        };
    }

    /// <inheritdoc/>
    public string DeliveryId(string payload)
        => Parse(payload) is { } activity && Text(activity, "id") is { } id ? "activity-" + id : null;

    internal static RmmDeviceInfo ReadDevice(JsonObject item)
    {
        var system = item["system"] as JsonObject;
        var os = item["os"] as JsonObject;

        return new RmmDeviceInfo
        {
            ExternalId = Text(item, "id"),
            ExternalOrganizationId = Text(item, "organizationId"),
            Name = Text(item, "displayName") ?? Text(item, "systemName") ?? Text(item, "dnsName"),
            DeviceClass = Text(item, "nodeClass"),
            SerialNumber = system is null ? null : Text(system, "serialNumber") ?? Text(system, "biosSerialNumber"),
            Manufacturer = system is null ? null : Text(system, "manufacturer"),
            Model = system is null ? null : Text(system, "model"),
            OperatingSystem = os is null ? null : Text(os, "name"),
            LastContactUtc = Time(item["lastContact"]),
        };
    }

    private async Task<JsonArray> GetArrayAsync(DataConnectorContext connection, string path, CancellationToken cancellationToken)
    {
        var settings = connection.Connection.GetOrCreate<HttpConnectionSettings>();

        if (!Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var baseUri) || baseUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("The data connection needs the tool's https address.");
        }

        var client = _httpClientFactory.CreateClient(RmmConstants.HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(EnsureSlash(baseUri), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(client, connection, settings, baseUri, cancellationToken));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var response = await client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"The tool answered {(int)response.StatusCode} to {path.Split('?')[0]}.", null, response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);

        return await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken) as JsonArray ?? [];
    }

    private async Task<string> TokenAsync(HttpClient client, DataConnectorContext connection, HttpConnectionSettings settings, Uri baseUri, CancellationToken cancellationToken)
    {
        var cacheKey = connection.Connection.ItemId ?? baseUri.AbsoluteUri;

        if (_tokens.TryGetValue(cacheKey, out var cached) && cached.ExpiresUtc > _clock.UtcNow)
        {
            return cached.Token;
        }

        var authentication = settings.Authentication ?? new HttpAuthenticationSettings();
        var secret = connection.Secrets.Get(HttpAuthenticationSecrets.ClientSecret);

        if (string.IsNullOrEmpty(authentication.ClientId) || string.IsNullOrEmpty(secret))
        {
            throw new InvalidOperationException("The data connection needs the API client's id and its client secret.");
        }

        var tokenUri = Uri.TryCreate(authentication.TokenUrl, UriKind.Absolute, out var configured) ? configured : new Uri(EnsureSlash(baseUri), "ws/oauth/token");
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenUri)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = authentication.ClientId,
                ["client_secret"] = secret,
                ["scope"] = string.IsNullOrWhiteSpace(authentication.Scope) ? "monitoring" : authentication.Scope,
            }),
        };

        using var response = await client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"The tool refused the API client ({(int)response.StatusCode}).", null, response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var answer = await JsonNode.ParseAsync(stream, cancellationToken: cancellationToken) as JsonObject;
        var token = answer is null ? null : Text(answer, "access_token");

        if (string.IsNullOrEmpty(token))
        {
            throw new InvalidOperationException("The tool sent no access token.");
        }

        var lifetime = answer["expires_in"] is JsonValue value && value.TryGetValue<int>(out var seconds) ? seconds : 3600;
        _tokens[cacheKey] = (token, _clock.UtcNow.AddSeconds(Math.Max(60, lifetime - 60)));

        return token;
    }

    private static Uri EnsureSlash(Uri uri)
        => uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");

    private static JsonObject Parse(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(payload) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Ids come as numbers or strings; both are kept as text.
    private static string Text(JsonObject item, string name)
        => item[name] is JsonValue value
            ? value.GetValueKind() switch
            {
                JsonValueKind.String => value.GetValue<string>() is { Length: > 0 } text ? text : null,
                JsonValueKind.Number => value.TryGetValue<long>(out var number) ? number.ToString(CultureInfo.InvariantCulture) : value.GetValue<double>().ToString(CultureInfo.InvariantCulture),
                _ => null,
            }
            : null;

    // Times come as epoch seconds, with a fraction.
    private static DateTime? Time(JsonNode node)
        => node is JsonValue value && value.GetValueKind() == JsonValueKind.Number && value.TryGetValue<double>(out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)(seconds * 1000)).UtcDateTime
            : null;
}
