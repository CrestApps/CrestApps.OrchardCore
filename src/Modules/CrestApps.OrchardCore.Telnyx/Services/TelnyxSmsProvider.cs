using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Services;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Infrastructure;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.Telnyx.Services;

/// <summary>
/// The Telnyx implementation of <see cref="ISmsProvider"/>. It sends outbound messages through the Telnyx
/// Messaging API (<c>POST /v2/messages</c>), reading its resolved credentials from
/// <see cref="IOptionsMonitor{TOptions}"/> of <see cref="TelnyxSmsOptions"/> (merged appsettings + UI settings),
/// mirroring OrchardCore's Twilio provider structure. Registered under the technical name "Telnyx".
/// </summary>
public sealed class TelnyxSmsProvider : ISmsProvider, ISmsDispatchProvider, ISmsMediaDispatchProvider
{
    /// <summary>
    /// Telnyx's "Blocked due to STOP message": the recipient opted out of the sending number.
    /// </summary>
    private const string StopBlockedErrorCode = "40300";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<TelnyxSmsOptions> _options;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TelnyxSmsProvider"/> class.
    /// </summary>
    public TelnyxSmsProvider(
        IHttpClientFactory httpClientFactory,
        IOptionsMonitor<TelnyxSmsOptions> options,
        ILogger<TelnyxSmsProvider> logger,
        IStringLocalizer<TelnyxSmsProvider> stringLocalizer)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public LocalizedString Name => S["Telnyx"];

    /// <inheritdoc/>
    public async Task<Result> SendAsync(SmsMessage message, CancellationToken cancellationToken = default)
    {
        var dispatch = await SendMessageAsync(message, [], cancellationToken);

        return dispatch.Succeeded
            ? Result.Success()
            : Result.Failed((dispatch.Errors ?? []).Select(error => new ResultError { Message = error }).ToArray());
    }

    /// <inheritdoc/>
    public Task<MessageDispatchResult> DispatchAsync(SmsMessage message, OutboundPermit permit, CancellationToken cancellationToken = default)
        => DispatchAsync(message, permit, [], cancellationToken);

    /// <inheritdoc/>
    public Task<MessageDispatchResult> DispatchAsync(SmsMessage message, OutboundPermit permit, IReadOnlyList<string> mediaUrls, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permit);

        return SendMessageAsync(message, mediaUrls, cancellationToken);
    }

    // Every text ends here. Only the outbound rules' guard holds the provider, so the permit was used by now.
    private async Task<MessageDispatchResult> SendMessageAsync(SmsMessage message, IReadOnlyList<string> mediaUrls, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrEmpty(message.To))
        {
            return Failed(S["The recipient (To) is required."]);
        }

        var options = _options.CurrentValue;

        if (!options.IsValid)
        {
            _logger.LogError("Unable to send a Telnyx SMS because the Telnyx SMS provider is not configured or enabled.");

            return Failed(S["The Telnyx SMS provider is not configured."]);
        }

        // A from-number is optional when a messaging profile is configured: Telnyx selects the sender from the
        // profile's number pool. This lets automated flows send without a per-message channel endpoint. Without a
        // messaging profile, an explicit From is required because Telnyx has no pool to choose from.
        if (string.IsNullOrEmpty(message.From) && string.IsNullOrEmpty(options.MessagingProfileId))
        {
            return Failed(S["A sending number (From) is required unless a Telnyx messaging profile is configured."]);
        }

        var payload = new Dictionary<string, object>
        {
            ["to"] = message.To,
            ["text"] = message.Body ?? string.Empty,
        };

        if (!string.IsNullOrEmpty(message.From))
        {
            payload["from"] = message.From;
        }

        if (!string.IsNullOrEmpty(options.MessagingProfileId))
        {
            payload["messaging_profile_id"] = options.MessagingProfileId;
        }

        // Telnyx sends a picture message (MMS) when the request carries media links, and downloads each picture from
        // its link itself, so the links must be reachable from the internet.
        var media = mediaUrls?.Where(url => !string.IsNullOrWhiteSpace(url)).ToArray() ?? [];

        if (media.Length > 0)
        {
            payload["media_urls"] = media;

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Sending a Telnyx MMS with {Count} picture(s).", media.Length);
            }
        }

        using var client = _httpClientFactory.CreateClient(TelnyxConstants.ProviderTechnicalName);
        client.BaseAddress = new Uri(string.IsNullOrWhiteSpace(options.ApiBaseUrl) ? TelnyxConstants.DefaultApiBaseUrl : options.ApiBaseUrl);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        try
        {
            using var response = await client.PostAsJsonAsync(TelnyxConstants.MessagesPath, payload, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);

                // A recipient who texted STOP is blocked by Telnyx, which confirms the opt-out to them itself. That is
                // expected, and the sender records the opt-out rather than retrying.
                if (HasErrorCode(errorBody, StopBlockedErrorCode))
                {
                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation("Telnyx refused the SMS with error {TelnyxErrorCode} because the recipient has opted out; Telnyx already confirmed the opt-out to them.", StopBlockedErrorCode);
                    }

                    var optedOut = Failed(S["The recipient has opted out of messages from this number."]);
                    optedOut.ErrorCode = OmnichannelConstants.SmsErrorCodes.RecipientOptedOut;

                    return optedOut;
                }

                _logger.LogWarning("Telnyx SMS send failed with status {StatusCode}. Response: {Response}", (int)response.StatusCode, Truncate(errorBody));

                return Failed(S["The Telnyx messaging API returned {0}: {1}", (int)response.StatusCode, Truncate(errorBody)]);
            }

            var providerMessageId = await TryReadMessageIdAsync(response, cancellationToken);

            if (_logger.IsEnabled(LogLevel.Information) && !string.IsNullOrEmpty(providerMessageId))
            {
                _logger.LogInformation("Telnyx accepted an outbound SMS. Provider message id: {ProviderMessageId}", providerMessageId);
            }

            return MessageDispatchResult.Success(providerMessageId);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogError(ex, "The Telnyx messaging API request failed.");

            return Failed(S["The Telnyx messaging API request failed."]);
        }
    }

    private static async Task<string> TryReadMessageIdAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            return document.RootElement.TryGetProperty("data", out var data) &&
                data.TryGetProperty("id", out var id)
                ? id.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Telnyx's errors are a list of { code, title, detail } objects.
    private static bool HasErrorCode(string body, string code)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);

            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("errors", out var errors) &&
                errors.ValueKind == JsonValueKind.Array &&
                errors.EnumerateArray().Any(error =>
                    error.ValueKind == JsonValueKind.Object &&
                    error.TryGetProperty("code", out var value) &&
                    value.ValueKind is JsonValueKind.String or JsonValueKind.Number &&
                    string.Equals(value.ToString(), code, StringComparison.Ordinal));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Truncate(string value)
        => string.IsNullOrEmpty(value) || value.Length <= 500 ? value : value[..500];

    private static MessageDispatchResult Failed(LocalizedString message) => MessageDispatchResult.Failed(message);
}
