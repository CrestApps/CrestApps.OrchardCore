using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// What the Microsoft Graph and Gmail sources share: calling the provider's API with the address's OAuth access token,
/// and receiving each raw (RFC 822) email the way the IMAP reader does.
/// </summary>
public abstract class EmailPushSourceBase
{
    /// <summary>
    /// The most emails one read receives, so a backlog is worked through over several passes.
    /// </summary>
    public const int MaxMessagesPerRead = 50;

    /// <summary>
    /// How many reads try an email that can't be fetched, parsed or received before it is passed over, as the IMAP reader
    /// does. The read moves past it meanwhile, so one bad email never holds up the mail after it.
    /// </summary>
    public const int MaxReceiveAttempts = ImapEmailMailboxReader.MaxReceiveAttempts;

    // The most failing emails remembered for another try. More than this failing at once is a fault of the site, so it ends
    // the read, and the emails beyond it are read again later instead of being passed over.
    private const int MaxRetryMessages = 200;

    private readonly IEmailInboundReceiver _receiver;
    private readonly IEmailOAuthTokenService _tokens;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceBase"/> class.
    /// </summary>
    /// <param name="receiver">The inbound receiver.</param>
    /// <param name="tokens">The OAuth token service.</param>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="logger">The logger.</param>
    protected EmailPushSourceBase(IEmailInboundReceiver receiver, IEmailOAuthTokenService tokens, IHttpClientFactory httpClientFactory, ILogger logger)
    {
        _receiver = receiver;
        _tokens = tokens;
        _httpClientFactory = httpClientFactory;
        Logger = logger;
    }

    /// <summary>
    /// Gets the logger.
    /// </summary>
    protected ILogger Logger { get; }

    /// <summary>
    /// Gets the name of the HTTP client the provider's API is called with.
    /// </summary>
    protected abstract string HttpClientName { get; }

    /// <summary>
    /// Calls the provider's API with the address's access token.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="url">The absolute URL.</param>
    /// <param name="body">The JSON body, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The status and the body.</returns>
    protected async Task<(int Status, byte[] Body)> SendAsync(OmnichannelChannelEndpoint address, HttpMethod method, string url, object body, CancellationToken cancellationToken)
    {
        var accessToken = await _tokens.GetAccessTokenAsync(address, EmailOAuthResource.MailApi, cancellationToken);
        var client = _httpClientFactory.CreateClient(HttpClientName);

        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        if (body is not null)
        {
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, cancellationToken);

        return ((int)response.StatusCode, await response.Content.ReadAsByteArrayAsync(cancellationToken));
    }

    /// <summary>
    /// Calls the provider's API and reads a JSON answer, failing on any status but success.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="url">The absolute URL.</param>
    /// <param name="body">The JSON body, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The answer.</returns>
    /// <exception cref="EmailPushSourceException">The provider answered with an error.</exception>
    protected async Task<JsonElement> SendJsonAsync(OmnichannelChannelEndpoint address, HttpMethod method, string url, object body, CancellationToken cancellationToken)
    {
        var (status, bytes) = await SendAsync(address, method, url, body, cancellationToken);

        if (status is < 200 or > 299)
        {
            throw new EmailPushSourceException(status, ErrorCode(bytes));
        }

        using var document = JsonDocument.Parse(bytes.Length == 0 ? "{}"u8.ToArray() : bytes);

        return document.RootElement.Clone();
    }

    /// <summary>
    /// Fetches and receives one email of the mailbox. An email that can't be fetched, parsed or received is remembered on the
    /// state for the next reads to try again, up to <see cref="MaxReceiveAttempts"/> times, and then passed over. A failure
    /// that isn't the email's own (the provider refused the sign-in, throttled the site or was out of reach) is thrown, so it
    /// ends the read, and so is a failure when too many emails wait for another try already.
    /// </summary>
    /// <param name="address">The address whose mailbox holds the email.</param>
    /// <param name="settings">The address's email settings.</param>
    /// <param name="state">The read position, which remembers the emails that failed.</param>
    /// <param name="messageId">The provider's identifier of the email.</param>
    /// <param name="fetchAsync">Fetches the raw email, or <see langword="null"/> when it is no longer in the mailbox.</param>
    /// <param name="result">The read's result, which gets the inbox record to dispatch.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="false"/> when the email is being received elsewhere, so the read stops there.</returns>
    protected async Task<bool> ReceiveMessageAsync(
        OmnichannelChannelEndpoint address,
        EmailAddressSettings settings,
        EmailMailboxSyncState state,
        string messageId,
        Func<Task<byte[]>> fetchAsync,
        EmailMailboxReadResult result,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(fetchAsync);

        try
        {
            if (await fetchAsync() is { } raw && (await ReceiveRawAsync(address, settings, raw, result, cancellationToken)).Status == EmailInboundStatus.Busy)
            {
                return false;
            }

            state.RetryMessageIds.Remove(messageId);
        }
        catch (Exception ex) when (IsEmailFailure(ex) && CanRemember(state, messageId))
        {
            RememberFailure(address, state, messageId, ex);
        }

        return true;
    }

    private static bool CanRemember(EmailMailboxSyncState state, string messageId)
        => state.RetryMessageIds.Count < MaxRetryMessages || state.RetryMessageIds.ContainsKey(messageId);

    // Keeps an email that failed for the next reads to try again, until it has failed on every try it gets.
    private void RememberFailure(OmnichannelChannelEndpoint address, EmailMailboxSyncState state, string messageId, Exception exception)
    {
        var attempts = state.RetryMessageIds.GetValueOrDefault(messageId) + 1;

        if (attempts < MaxReceiveAttempts)
        {
            state.RetryMessageIds[messageId] = attempts;

            Logger.LogWarning(
                exception,
                "Message '{MessageId}' in the mailbox of email address '{AddressId}' could not be received ({Attempts} of {MaxAttempts} tries); the next read tries it again.",
                messageId.SanitizeLogValue(),
                address.ItemId.SanitizeLogValue(),
                attempts,
                MaxReceiveAttempts);

            return;
        }

        state.RetryMessageIds.Remove(messageId);

        Logger.LogError(
            exception,
            "Message '{MessageId}' in the mailbox of email address '{AddressId}' could not be received after {Attempts} tries and was passed over. It is still in the mailbox.",
            messageId.SanitizeLogValue(),
            address.ItemId.SanitizeLogValue(),
            attempts);
    }

    // A provider that refuses the sign-in, throttles the site or doesn't answer says nothing about the email being received
    // and would fail every email after it too, so it ends the read. Anything else (an email that can't be parsed, one the
    // provider won't hand over, one the receiver can't store) is that email's own problem.
    private static bool IsEmailFailure(Exception exception)
        => exception is not (OperationCanceledException
            or HttpRequestException
            or EmailOAuthSignInException
            or EmailPushSourceException { Status: 401 or 403 or 429 or >= 500 });

    /// <summary>
    /// Receives one raw (RFC 822) email: parses it, trusts the mailbox host's own authentication results, names the
    /// address as its recipient and hands it to the inbound receiver.
    /// </summary>
    /// <param name="address">The address whose mailbox holds the email.</param>
    /// <param name="settings">The address's email settings.</param>
    /// <param name="raw">The email.</param>
    /// <param name="result">The read's result, which gets the inbox record to dispatch.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What the receiver did with it.</returns>
    protected async Task<EmailInboundResult> ReceiveRawAsync(OmnichannelChannelEndpoint address, EmailAddressSettings settings, byte[] raw, EmailMailboxReadResult result, CancellationToken cancellationToken)
    {
        if (raw.LongLength > EmailChannelConstants.MaxInboundEmailBytes)
        {
            Logger.LogWarning("An email in the mailbox of email address '{AddressId}' is larger than the inbound limit and was passed over.", address.ItemId.SanitizeLogValue());

            return EmailInboundResult.Of(EmailInboundStatus.Ignored, "The email is too large.");
        }

        using var stream = new MemoryStream(raw, writable: false);
        var message = await MimeMessage.LoadAsync(stream, cancellationToken);
        var email = MimeInboundEmailParser.Parse(message);

        var authenticationResults = InboundEmailAuthentication.SelectAuthenticationResults(
            message.Headers
                .Where(header => string.Equals(header.Field, InboundEmailAuthentication.AuthenticationResultsHeader, StringComparison.OrdinalIgnoreCase))
                .Select(header => Encoding.UTF8.GetString(header.RawValue)),
            settings.Mailbox?.TrustedAuthenticationServerId);

        email.IsFromDomainAuthenticated = InboundEmailAuthentication.HasDmarcPass(authenticationResults, email.From?.Address);

        // The mailbox belongs to the address, so mail in it was sent to the address even through an alias or a Bcc.
        var own = EmailAddresses.Normalize(address.Value);

        if (own is not null && !email.DeliveredTo.Contains(own, StringComparer.Ordinal))
        {
            email.DeliveredTo.Add(own);
        }

        var received = await _receiver.ReceiveAsync(email, SourceName, dispatch: false, cancellationToken);

        if (!string.IsNullOrEmpty(received.InboxMessageId))
        {
            result.InboxMessageIds.Add(received.InboxMessageId);
        }

        if (received.Status != EmailInboundStatus.Busy)
        {
            result.Received++;
        }

        return received;
    }

    /// <summary>
    /// Gets the name the source's emails are received under.
    /// </summary>
    protected abstract string SourceName { get; }

    /// <summary>
    /// Records a failed read on the mailbox state, so the poller waits longer before the next one.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="error">What to show on the address.</param>
    /// <param name="utcNow">The current time.</param>
    protected static void RecordFailure(EmailMailboxSyncState state, string error, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(state);

        state.LastFailedUtc = utcNow;
        state.ConsecutiveFailures++;
        state.LastError = error;
    }

    /// <summary>
    /// Records a read that ended on a failure, with words safe to show on the address: the provider's own, or for any other
    /// fault that the site's log has the details. The next read starts again from the same place.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="state">The state.</param>
    /// <param name="exception">The failure.</param>
    /// <param name="mailbox">What the mailbox is called in the log.</param>
    /// <param name="utcNow">The current time.</param>
    protected void RecordFailure(OmnichannelChannelEndpoint address, EmailMailboxSyncState state, Exception exception, string mailbox, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(state);

        if (exception is EmailPushSourceException or EmailOAuthSignInException or HttpRequestException or JsonException)
        {
            RecordFailure(state, exception.Message, utcNow);
            Logger.LogWarning("Reading the {Mailbox} mailbox of email address '{AddressId}' failed: {Reason}", mailbox, address.ItemId.SanitizeLogValue(), exception.Message.SanitizeLogValue());
        }
        else
        {
            RecordFailure(state, "The mailbox could not be read; the details are in the site's log.", utcNow);
            Logger.LogError(exception, "Reading the {Mailbox} mailbox of email address '{AddressId}' failed unexpectedly.", mailbox, address.ItemId.SanitizeLogValue());
        }

        if (exception is EmailOAuthSignInException { IsDisabled: true })
        {
            state.OAuthDisabledUtc ??= utcNow;
            state.OAuthDisabledReason ??= exception.Message;
        }
    }

    /// <summary>
    /// Records a read that worked.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <param name="utcNow">The current time.</param>
    protected static void RecordSuccess(EmailMailboxSyncState state, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(state);

        state.LastSucceededUtc = utcNow;
        state.ConsecutiveFailures = 0;
        state.LastError = null;
    }

    // Only the provider's error code is kept: the rest of the body can quote the request.
    private static string ErrorCode(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body.Length == 0 ? "{}"u8.ToArray() : body);
            var root = document.RootElement;

            if (root.TryGetProperty("error", out var error))
            {
                if (error.ValueKind == JsonValueKind.String)
                {
                    return error.GetString();
                }

                if (error.ValueKind == JsonValueKind.Object)
                {
                    if (error.TryGetProperty("code", out var code))
                    {
                        return code.ToString();
                    }

                    if (error.TryGetProperty("status", out var status))
                    {
                        return status.ToString();
                    }
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON: the status alone says what happened.
        }

        return null;
    }
}

/// <summary>
/// Thrown when a provider's mail API answers with an error. It holds the status and the provider's error code only.
/// </summary>
public sealed class EmailPushSourceException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    public EmailPushSourceException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    public EmailPushSourceException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The cause.</param>
    public EmailPushSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailPushSourceException"/> class.
    /// </summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="code">The provider's error code.</param>
    public EmailPushSourceException(int status, string code)
        : base(string.IsNullOrEmpty(code) ? $"The provider answered {status}." : $"The provider answered {status} ({code}).")
    {
        Status = status;
        Code = code;
    }

    /// <summary>
    /// Gets the HTTP status.
    /// </summary>
    public int Status { get; }

    /// <summary>
    /// Gets the provider's error code.
    /// </summary>
    public string Code { get; }
}
