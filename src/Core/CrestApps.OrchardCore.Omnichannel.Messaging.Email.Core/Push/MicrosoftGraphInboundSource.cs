using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Microsoft Graph as an inbound source of a Microsoft 365 mailbox signed in with OAuth. A change notification (its
/// client state checked) only asks for a read; the read runs a delta query on the Inbox from the stored delta link,
/// fetches each new message as MIME (<c>/messages/{id}/$value</c>) and hands it to the inbound receiver. The delta link
/// moves only once every message of its page is committed, or remembered to be tried again, so a failure part-way reads the
/// page again, and the inbox's <c>Message-ID</c> check absorbs what was already received.
/// </summary>
public sealed class MicrosoftGraphInboundSource : EmailPushSourceBase, IEmailInboundSource
{
    /// <summary>
    /// The name of the HTTP client Microsoft Graph is called with.
    /// </summary>
    public const string GraphHttpClientName = "CrestApps.Email.MicrosoftGraph";

    /// <summary>
    /// The root of Microsoft Graph.
    /// </summary>
    public const string GraphRoot = "https://graph.microsoft.com/v1.0";

    /// <summary>
    /// The route of the change notifications endpoint, relative to the tenant.
    /// </summary>
    public const string NotificationsRoute = "api/omnichannel/email/graph/notifications";

    /// <summary>
    /// The resource the subscription watches: new messages in the signed-in mailbox's Inbox.
    /// </summary>
    public const string SubscriptionResource = "me/mailFolders('inbox')/messages";

    /// <summary>
    /// How long a subscription is asked for: just under the three days Graph allows for messages.
    /// </summary>
    public static readonly TimeSpan SubscriptionLifetime = TimeSpan.FromMinutes(4200);

    private const int MaxPagesPerRead = 5;

    private static readonly TimeSpan _renewBefore = TimeSpan.FromHours(12);

    private readonly IEmailSecretProtector _secretProtector;
    private readonly IEmailPushNotificationUrls _notificationUrls;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MicrosoftGraphInboundSource"/> class.
    /// </summary>
    public MicrosoftGraphInboundSource(
        IEmailInboundReceiver receiver,
        IEmailOAuthTokenService tokens,
        IHttpClientFactory httpClientFactory,
        IEmailSecretProtector secretProtector,
        IEmailPushNotificationUrls notificationUrls,
        IClock clock,
        ILogger<MicrosoftGraphInboundSource> logger)
        : base(receiver, tokens, httpClientFactory, logger)
    {
        _secretProtector = secretProtector;
        _notificationUrls = notificationUrls;
        _clock = clock;
    }

    /// <inheritdoc/>
    public EmailInboundMode Mode => EmailInboundMode.MicrosoftGraph;

    /// <inheritdoc/>
    public string Name => "graph";

    /// <inheritdoc/>
    protected override string HttpClientName => GraphHttpClientName;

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
            state.RetryMessageIds = [];
        }

        state.RetryMessageIds ??= [];

        var url = state.Cursor ?? InitialDeltaUrl(settings.Mailbox?.InitialLookbackDays ?? 0, _clock.UtcNow);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        try
        {
            // The emails that failed before come first; one a page lists again is still tried once a read.
            foreach (var id in state.RetryMessageIds.Keys.ToArray())
            {
                seen.Add(id);

                if (!await ReceiveMessageAsync(address, settings, state, id, () => FetchRawAsync(address, id, cancellationToken), result, cancellationToken))
                {
                    return Busy(state, result);
                }
            }

            for (var page = 0; page < MaxPagesPerRead && url is not null; page++)
            {
                var answer = await SendJsonAsync(address, HttpMethod.Get, url, null, cancellationToken);

                foreach (var id in NewMessageIds(answer))
                {
                    if (seen.Add(id) && !await ReceiveMessageAsync(address, settings, state, id, () => FetchRawAsync(address, id, cancellationToken), result, cancellationToken))
                    {
                        return Busy(state, result);
                    }
                }

                // Every message of the page is committed or remembered, so the cursor moves past it.
                if (Text(answer, "@odata.nextLink") is { } next)
                {
                    state.Cursor = next;
                    url = next;
                    result.HasMore = page == MaxPagesPerRead - 1;
                }
                else
                {
                    state.Cursor = Text(answer, "@odata.deltaLink") ?? state.Cursor;
                    url = null;
                }
            }

            RecordSuccess(state, _clock.UtcNow);
            result.Succeeded = true;
        }
        catch (EmailPushSourceException ex) when (ex.Status == 410)
        {
            // The delta link expired (Graph keeps them for a limited time): the next read starts afresh from now.
            state.Cursor = null;
            RecordFailure(state, "Microsoft Graph asked for a new sync; the next read starts from now.", _clock.UtcNow);
            result.Error = state.LastError;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            RecordFailure(address, state, ex, "Microsoft 365", _clock.UtcNow);
            result.Error = state.LastError;
        }

        return result;
    }

    // The same email is being received elsewhere: the page is read again next time.
    private EmailMailboxReadResult Busy(EmailMailboxSyncState state, EmailMailboxReadResult result)
    {
        RecordSuccess(state, _clock.UtcNow);
        result.Succeeded = true;
        result.HasMore = true;

        return result;
    }

    // The raw email, or null for one deleted since the delta was taken.
    private async Task<byte[]> FetchRawAsync(OmnichannelChannelEndpoint address, string messageId, CancellationToken cancellationToken)
    {
        var (status, raw) = await SendAsync(address, HttpMethod.Get, $"{GraphRoot}/me/messages/{Uri.EscapeDataString(messageId)}/$value", null, cancellationToken);

        return status switch
        {
            404 => null,
            >= 200 and <= 299 => raw,
            _ => throw new EmailPushSourceException(status, null),
        };
    }

    /// <inheritdoc/>
    public async Task<string> EnsureSubscriptionAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, EmailMailboxSyncState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(state);

        var now = _clock.UtcNow;

        if (!string.IsNullOrEmpty(state.SubscriptionId) && state.SubscriptionExpiresUtc > now.Add(_renewBefore))
        {
            return null;
        }

        // Graph only notifies a public HTTPS address; without one the mailbox is read on a schedule only.
        var notificationUrl = await _notificationUrls.GetUrlAsync(NotificationsRoute, withKey: false, cancellationToken);

        if (string.IsNullOrEmpty(notificationUrl) || !notificationUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var expiration = now.Add(SubscriptionLifetime).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        try
        {
            if (!string.IsNullOrEmpty(state.SubscriptionId))
            {
                var (status, _) = await SendAsync(address, HttpMethod.Patch, $"{GraphRoot}/subscriptions/{Uri.EscapeDataString(state.SubscriptionId)}", new Dictionary<string, string> { ["expirationDateTime"] = expiration }, cancellationToken);

                if (status is >= 200 and <= 299)
                {
                    state.SubscriptionExpiresUtc = now.Add(SubscriptionLifetime);

                    return null;
                }

                // A subscription Graph no longer knows is made again.
                state.SubscriptionId = null;
            }

            var secret = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var created = await SendJsonAsync(address, HttpMethod.Post, $"{GraphRoot}/subscriptions", new Dictionary<string, string>
            {
                ["changeType"] = "created",
                ["notificationUrl"] = notificationUrl,
                ["resource"] = SubscriptionResource,
                ["expirationDateTime"] = expiration,
                ["clientState"] = secret,
            }, cancellationToken);

            state.SubscriptionId = Text(created, "id");
            state.SubscriptionSecret = _secretProtector.Protect(secret);
            state.SubscriptionExpiresUtc = now.Add(SubscriptionLifetime);

            return null;
        }
        catch (Exception ex) when (ex is EmailPushSourceException or EmailOAuthSignInException or HttpRequestException or JsonException)
        {
            Logger.LogWarning("The Microsoft Graph subscription of email address '{AddressId}' could not be made or renewed: {Reason}", address.ItemId.SanitizeLogValue(), ex.Message.SanitizeLogValue());

            return ex.Message;
        }
    }

    /// <summary>
    /// Makes the first delta query of a mailbox: new messages in the Inbox, from the start of the look-back.
    /// </summary>
    /// <param name="lookbackDays">How many days of mail the first read receives; zero for mail from now on.</param>
    /// <param name="utcNow">The current time.</param>
    /// <returns>The URL.</returns>
    public static string InitialDeltaUrl(int lookbackDays, DateTime utcNow)
    {
        var since = utcNow.AddDays(-Math.Clamp(lookbackDays, 0, 30)).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        return $"{GraphRoot}/me/mailFolders/inbox/messages/delta?changeType=created&$select=id&$filter=receivedDateTime+ge+{since}";
    }

    /// <summary>
    /// Reads the messages a delta page adds, leaving out the ones it reports removed.
    /// </summary>
    /// <param name="page">The delta page.</param>
    /// <returns>The message ids.</returns>
    public static IEnumerable<string> NewMessageIds(JsonElement page)
    {
        if (!page.TryGetProperty("value", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            yield break;
        }

        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && !item.TryGetProperty("@removed", out _) && Text(item, "id") is { Length: > 0 } id)
            {
                yield return id;
            }
        }
    }

    private static string Text(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>
/// Checks Microsoft Graph change notifications: each must name a subscription of one of the addresses and carry the
/// client state the site gave that subscription. The ones that do only ask for a read of their address.
/// </summary>
public sealed class MicrosoftGraphNotifications
{
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;
    private readonly IEmailSecretProtector _secretProtector;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MicrosoftGraphNotifications"/> class.
    /// </summary>
    /// <param name="syncStates">The mailbox states, with the subscriptions.</param>
    /// <param name="secretProtector">The protector the client states are read with.</param>
    /// <param name="logger">The logger.</param>
    public MicrosoftGraphNotifications(ICatalog<EmailMailboxSyncState> syncStates, IEmailSecretProtector secretProtector, ILogger<MicrosoftGraphNotifications> logger)
    {
        _syncStates = syncStates;
        _secretProtector = secretProtector;
        _logger = logger;
    }

    /// <summary>
    /// Finds the addresses a notification asks to read.
    /// </summary>
    /// <param name="body">The notification's JSON body.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The identifiers of the addresses whose notifications are genuine, each once.</returns>
    public async Task<IReadOnlyList<string>> ValidateAsync(string body, CancellationToken cancellationToken = default)
    {
        var notifications = new List<(string SubscriptionId, string ClientState)>();

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);

            if (document.RootElement.TryGetProperty("value", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("subscriptionId", out var subscription) && subscription.ValueKind == JsonValueKind.String
                        && item.TryGetProperty("clientState", out var clientState) && clientState.ValueKind == JsonValueKind.String)
                    {
                        notifications.Add((subscription.GetString(), clientState.GetString()));
                    }
                }
            }
        }
        catch (JsonException)
        {
            _logger.LogWarning("A Microsoft Graph notification that is not JSON was ignored.");

            return [];
        }

        if (notifications.Count == 0)
        {
            return [];
        }

        var states = await _syncStates.GetAllAsync(cancellationToken);
        var addresses = new List<string>();
        var forged = 0;

        foreach (var (subscriptionId, clientState) in notifications)
        {
            var state = states.FirstOrDefault(candidate => !string.IsNullOrEmpty(candidate.SubscriptionId) && string.Equals(candidate.SubscriptionId, subscriptionId, StringComparison.Ordinal));
            var secret = state is null ? null : _secretProtector.Unprotect(state.SubscriptionSecret);

            if (string.IsNullOrEmpty(secret) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(clientState ?? string.Empty)))
            {
                forged++;

                continue;
            }

            if (!addresses.Contains(state.ItemId, StringComparer.Ordinal))
            {
                addresses.Add(state.ItemId);
            }
        }

        if (forged > 0)
        {
            // Nothing a forged notification says is read: it names no subscription of ours, or the wrong client state.
            _logger.LogWarning("{Count} Microsoft Graph notification(s) with an unknown subscription or a wrong client state were ignored.", forged);
        }

        return addresses;
    }
}
