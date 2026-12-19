using System.Globalization;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Gmail as an inbound source of a Google mailbox signed in with OAuth. The mailbox's watch publishes to a Google Cloud
/// Pub/Sub topic whose push subscription posts to the site with the site's webhook key; a push only asks for a read. The
/// read lists the Inbox's added messages since the stored history id, fetches each in raw form and hands it to the
/// inbound receiver; the history id moves only once every message is committed.
/// </summary>
public sealed class GmailInboundSource : EmailPushSourceBase, IEmailInboundSource
{
    /// <summary>
    /// The name of the HTTP client the Gmail API is called with.
    /// </summary>
    public const string GmailHttpClientName = "CrestApps.Email.Gmail";

    /// <summary>
    /// The root of the Gmail API for the signed-in mailbox.
    /// </summary>
    internal const string GmailRoot = "https://gmail.googleapis.com/gmail/v1/users/me";

    /// <summary>
    /// The route the Pub/Sub push subscription posts to.
    /// </summary>
    public const string PushRoute = EmailChannelConstants.GmailPushRoute;

    // Google asks for a watch to be renewed at least every 7 days and recommends daily.
    private static readonly TimeSpan _renewBefore = TimeSpan.FromDays(6);

    private const int MaxPagesPerRead = 5;

    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="GmailInboundSource"/> class.
    /// </summary>
    public GmailInboundSource(
        IEmailInboundReceiver receiver,
        IEmailOAuthTokenService tokens,
        IHttpClientFactory httpClientFactory,
        IClock clock,
        ILogger<GmailInboundSource> logger)
        : base(receiver, tokens, httpClientFactory, logger)
    {
        _clock = clock;
    }

    /// <inheritdoc/>
    public EmailInboundMode Mode => EmailInboundMode.Gmail;

    /// <inheritdoc/>
    public string Name => "gmail";

    /// <inheritdoc/>
    protected override string HttpClientName => GmailHttpClientName;

    /// <inheritdoc/>
    protected override string SourceName => Name;

    /// <inheritdoc/>
    public async Task<EmailMailboxReadResult> ReadAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, EmailMailboxSyncState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(state);

        var result = new EmailMailboxReadResult();

        if (!string.Equals(state.CursorSource, Name, StringComparison.Ordinal))
        {
            state.Cursor = null;
            state.CursorSource = Name;
        }

        try
        {
            // The first read only learns where the mailbox is now, so connecting a busy mailbox does not flood the
            // workspace; mail from then on is received.
            if (string.IsNullOrEmpty(state.Cursor))
            {
                state.Cursor = HistoryId(await SendJsonAsync(address, HttpMethod.Get, $"{GmailRoot}/profile", null, cancellationToken));
                RecordSuccess(state, _clock.UtcNow);
                result.Succeeded = true;

                return result;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var messageIds = new List<string>();
            string latest = null;
            string lastRecord = null;
            string pageToken = null;

            for (var page = 0; page < MaxPagesPerRead; page++)
            {
                var url = $"{GmailRoot}/history?startHistoryId={Uri.EscapeDataString(state.Cursor)}&historyTypes=messageAdded&labelId=INBOX"
                    + (pageToken is null ? string.Empty : $"&pageToken={Uri.EscapeDataString(pageToken)}");
                var answer = await SendJsonAsync(address, HttpMethod.Get, url, null, cancellationToken);

                latest = HistoryId(answer) ?? latest;
                lastRecord = LastHistoryRecordId(answer) ?? lastRecord;

                foreach (var id in AddedMessageIds(answer))
                {
                    if (seen.Add(id))
                    {
                        messageIds.Add(id);
                    }
                }

                pageToken = Text(answer, "nextPageToken");

                if (pageToken is null)
                {
                    break;
                }

                result.HasMore = page == MaxPagesPerRead - 1;
            }

            foreach (var id in messageIds)
            {
                JsonElement message;

                try
                {
                    message = await SendJsonAsync(address, HttpMethod.Get, $"{GmailRoot}/messages/{Uri.EscapeDataString(id)}?format=raw", null, cancellationToken);
                }
                catch (EmailPushSourceException ex) when (ex.Status == 404)
                {
                    // A message deleted since it was added is gone; there is nothing to receive, and the rest of the
                    // history is still read.
                    continue;
                }

                if (Text(message, "raw") is not { Length: > 0 } raw)
                {
                    continue;
                }

                if ((await ReceiveRawAsync(address, settings, WebEncoders.Base64UrlDecode(raw), result, cancellationToken)).Status == EmailInboundStatus.Busy)
                {
                    // The same email is being received elsewhere; the history is read again next time.
                    RecordSuccess(state, _clock.UtcNow);
                    result.Succeeded = true;
                    result.HasMore = true;

                    return result;
                }
            }

            // Every message is committed, so the history id moves past them: to the mailbox's history id when every page
            // was read, and to the last history record read when the read stopped at its page limit, so the next read
            // goes on after it instead of listing the same pages again.
            var next = result.HasMore ? lastRecord : latest;

            if (next is not null)
            {
                state.Cursor = next;
            }

            RecordSuccess(state, _clock.UtcNow);
            result.Succeeded = true;
        }
        catch (EmailPushSourceException ex) when (ex.Status == 404)
        {
            // Gmail keeps history for about a week; an older id starts again from where the mailbox is now.
            state.Cursor = null;
            RecordFailure(state, "Gmail no longer had the mailbox's history; the next read starts from now.", _clock.UtcNow);
            result.Error = state.LastError;
        }
        catch (Exception ex) when (ex is EmailPushSourceException or EmailOAuthSignInException or HttpRequestException or JsonException or FormatException)
        {
            RecordFailure(state, ex.Message, _clock.UtcNow);
            result.Error = state.LastError;

            if (ex is EmailOAuthSignInException { IsDisabled: true })
            {
                state.OAuthDisabledUtc ??= _clock.UtcNow;
                state.OAuthDisabledReason ??= ex.Message;
            }

            Logger.LogWarning("Reading the Gmail mailbox of email address '{AddressId}' failed: {Reason}", address.ItemId.SanitizeLogValue(), ex.Message.SanitizeLogValue());
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<string> EnsureSubscriptionAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, EmailMailboxSyncState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(state);

        var topic = settings?.Gmail?.TopicName;
        var now = _clock.UtcNow;

        if (string.IsNullOrWhiteSpace(topic) || state.SubscriptionExpiresUtc > now.Add(_renewBefore) && string.Equals(state.SubscriptionId, topic, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var watch = await SendJsonAsync(address, HttpMethod.Post, $"{GmailRoot}/watch", new Dictionary<string, object>
            {
                ["topicName"] = topic.Trim(),
                ["labelIds"] = new[] { "INBOX" },
                ["labelFilterBehavior"] = "INCLUDE",
            }, cancellationToken);

            // The watch names no subscription; the topic stands for it, so changing the topic watches again.
            state.SubscriptionId = topic.Trim();
            state.SubscriptionExpiresUtc = Text(watch, "expiration") is { } milliseconds && long.TryParse(milliseconds, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
                : now.AddDays(7);

            // A mailbox watched for the first time starts reading from the history the watch began at.
            if (string.IsNullOrEmpty(state.Cursor) && HistoryId(watch) is { } historyId)
            {
                state.Cursor = historyId;
                state.CursorSource = Name;
            }

            return null;
        }
        catch (Exception ex) when (ex is EmailPushSourceException or EmailOAuthSignInException or HttpRequestException or JsonException)
        {
            Logger.LogWarning("The Gmail watch of email address '{AddressId}' could not be made or renewed: {Reason}", address.ItemId.SanitizeLogValue(), ex.Message.SanitizeLogValue());

            return ex.Message;
        }
    }

    /// <summary>
    /// Reads the messages a history page adds to the Inbox.
    /// </summary>
    /// <param name="page">The history page.</param>
    /// <returns>The message ids, oldest first.</returns>
    public static IEnumerable<string> AddedMessageIds(JsonElement page)
    {
        if (!page.TryGetProperty("history", out var history) || history.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var record in history.EnumerateArray())
        {
            if (!record.TryGetProperty("messagesAdded", out var added) || added.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var entry in added.EnumerateArray())
            {
                if (entry.TryGetProperty("message", out var message) && Text(message, "id") is { Length: > 0 } id)
                {
                    yield return id;
                }
            }
        }
    }

    /// <summary>
    /// Reads the id of the last history record of a history page.
    /// </summary>
    /// <param name="page">The history page.</param>
    /// <returns>The id, or <see langword="null"/> when the page has no records.</returns>
    internal static string LastHistoryRecordId(JsonElement page)
    {
        if (!page.TryGetProperty("history", out var history) || history.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string last = null;

        foreach (var record in history.EnumerateArray())
        {
            last = Text(record, "id") ?? last;
        }

        return last;
    }

    // Gmail writes history ids as strings in some answers and as numbers in others.
    private static string HistoryId(JsonElement element)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty("historyId", out var value)
            ? value.ValueKind == JsonValueKind.Number ? value.GetRawText() : value.GetString()
            : null;

    private static string Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ValueKind == JsonValueKind.Number ? value.GetRawText() : null
            : null;
}

/// <summary>
/// Reads Gmail push notifications (Pub/Sub push messages): each names a mailbox, which must be one of the addresses that
/// receive their mail from Gmail and are signed in with it. The call itself was checked against the site's webhook key.
/// The ones that match only ask for a read of their address.
/// </summary>
public sealed class GmailPushNotifications
{
    private readonly IOmnichannelChannelEndpointManager _endpointManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GmailPushNotifications"/> class.
    /// </summary>
    /// <param name="endpointManager">The business's addresses.</param>
    /// <param name="logger">The logger.</param>
    public GmailPushNotifications(IOmnichannelChannelEndpointManager endpointManager, ILogger<GmailPushNotifications> logger)
    {
        _endpointManager = endpointManager;
        _logger = logger;
    }

    /// <summary>
    /// Finds the address a push names.
    /// </summary>
    /// <param name="body">The Pub/Sub push body.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The identifiers of the addresses to read.</returns>
    public async Task<IReadOnlyList<string>> ValidateAsync(string body, CancellationToken cancellationToken = default)
    {
        string mailbox;

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);

            if (!document.RootElement.TryGetProperty("message", out var message)
                || !message.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.String)
            {
                return [];
            }

            using var payload = JsonDocument.Parse(Convert.FromBase64String(Pad(data.GetString())));

            mailbox = payload.RootElement.TryGetProperty("emailAddress", out var address) && address.ValueKind == JsonValueKind.String
                ? EmailAddresses.Normalize(address.GetString())
                : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            _logger.LogWarning("A Gmail push notification that could not be read was ignored.");

            return [];
        }

        if (string.IsNullOrEmpty(mailbox))
        {
            return [];
        }

        var addresses = new List<string>();

        foreach (var endpoint in await _endpointManager.GetAllAsync(cancellationToken))
        {
            if (endpoint.HasCapability(OmnichannelConstants.Channels.Email)
                && endpoint.TryGet<EmailAddressSettings>(out var settings)
                && settings.InboundMode == EmailInboundMode.Gmail
                && settings.OAuth is { IsConnected: true } connection
                && string.Equals(EmailAddresses.Normalize(connection.Account), mailbox, StringComparison.Ordinal))
            {
                addresses.Add(endpoint.ItemId);
            }
        }

        if (addresses.Count == 0)
        {
            _logger.LogWarning("A Gmail push notification named a mailbox none of the addresses receives from and was ignored.");
        }

        return addresses;
    }

    // Pub/Sub encodes the data in standard base64; a sender that drops the padding is read too.
    private static string Pad(string value)
    {
        var text = (value ?? string.Empty).Replace('-', '+').Replace('_', '/');

        return (text.Length % 4) switch
        {
            2 => text + "==",
            3 => text + "=",
            _ => text,
        };
    }
}
