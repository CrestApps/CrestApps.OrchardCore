using System.Text.Json;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Webhooks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.DeliveryEvents;

/// <summary>
/// Reads Mailgun's webhooks: a JSON object with <c>signature</c> and <c>event-data</c>. A <c>failed</c> event is a hard
/// bounce when its severity is permanent and a deferral otherwise, since Mailgun reports each temporary failure of an
/// email it is still trying (a greylisting server, say) and only the permanent one ends it; an ESP block is a block.
/// When the tenant has the Mailgun signing key, the signature is checked; without it, every call is logged as unsigned.
/// </summary>
public sealed class MailgunDeliveryEventParser : IEmailDeliveryEventParser
{
    private readonly IEmailSecretProtector _secretProtector;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public MailgunDeliveryEventParser(
        IEmailSecretProtector secretProtector,
        IClock clock,
        ILogger<MailgunDeliveryEventParser> logger)
    {
        _secretProtector = secretProtector;
        _clock = clock;
        _logger = logger;
    }

    public string Name => EmailChannelConstants.Providers.Mailgun;

    public async Task<EmailDeliveryEventParseResult> ParseAsync(HttpRequest request, EmailInboundSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var document = await DeliveryEventJson.ReadAsync(request.Body, cancellationToken);

        var root = document?.RootElement ?? default;
        var storedKey = new StoredSecret(settings?.MailgunSigningKey, settings?.MailgunSigningKeySecretName);
        var signingKey = await _secretProtector.ReadAsync(storedKey);

        // A key that is set but can't be read can't vouch for the call; only a site that has set no key accepts calls
        // without a signature.
        if (storedKey.IsSet && string.IsNullOrEmpty(signingKey))
        {
            return EmailDeliveryEventParseResult.Unauthorized("The Mailgun signature can't be checked because the signing key can't be read.");
        }

        // The signature is checked before anything the caller sends can end the call early: a body that cannot be read
        // carries no valid signature either.
        if (!string.IsNullOrEmpty(signingKey) && !HasValidSignature(root, signingKey))
        {
            return EmailDeliveryEventParseResult.Unauthorized("The Mailgun signature is missing, wrong or too old.");
        }

        // Without the signing key only the webhook key protects the call, so every call says so until the key is set.
        if (string.IsNullOrEmpty(signingKey))
        {
            _logger.LogWarning("The email delivery events webhook accepted a Mailgun call without checking its signature because no Mailgun signing key is set in the email settings.");
        }

        if (document is null)
        {
            return EmailDeliveryEventParseResult.Invalid("The Mailgun payload is not valid JSON.");
        }

        var deliveryEvent = Parse(DeliveryEventJson.GetObject(root, "event-data"));

        return deliveryEvent is null
            ? EmailDeliveryEventParseResult.Handled("The Mailgun event is not one the channel acts on.")
            : EmailDeliveryEventParseResult.Of([deliveryEvent]);
    }

    private bool HasValidSignature(JsonElement root, string signingKey)
    {
        var signature = DeliveryEventJson.GetObject(root, "signature");

        return MailgunInboundEmailParser.IsSignatureValid(
            signingKey,
            DeliveryEventJson.GetString(signature, "timestamp"),
            DeliveryEventJson.GetString(signature, "token"),
            DeliveryEventJson.GetString(signature, "signature"),
            _clock.UtcNow);
    }

    /// <summary>
    /// Reads one event.
    /// </summary>
    /// <param name="data">The <c>event-data</c> object.</param>
    /// <returns>The event, or <see langword="null"/> when the channel does not act on it.</returns>
    public static EmailDeliveryEvent Parse(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var name = DeliveryEventJson.GetString(data, "event")?.ToLowerInvariant();
        var reason = DeliveryEventJson.GetString(data, "reason")?.ToLowerInvariant();

        EmailDeliveryEventKind? kind = name switch
        {
            "failed" when reason == "espblock" => EmailDeliveryEventKind.Blocked,
            "failed" when string.Equals(DeliveryEventJson.GetString(data, "severity"), "permanent", StringComparison.OrdinalIgnoreCase) => EmailDeliveryEventKind.HardBounce,
            "failed" => EmailDeliveryEventKind.Deferred,
            "complained" => EmailDeliveryEventKind.Complaint,
            "unsubscribed" => EmailDeliveryEventKind.Unsubscribed,
            "delivered" => EmailDeliveryEventKind.Delivered,
            _ => null,
        };

        if (kind is null)
        {
            return null;
        }

        var status = DeliveryEventJson.GetObject(data, "delivery-status");
        var headers = DeliveryEventJson.GetObject(DeliveryEventJson.GetObject(data, "message"), "headers");

        return new EmailDeliveryEvent
        {
            Kind = kind.Value,
            Recipient = DeliveryEventJson.GetString(data, "recipient"),
            MessageId = DeliveryEventJson.GetString(headers, "message-id"),
            EventId = DeliveryEventJson.GetString(data, "id"),
            Status = DeliveryEventJson.GetString(status, "enhanced-code", "code"),
            Reason = DeliveryEventJson.GetString(status, "description", "message") ?? reason,
            OccurredUtc = DeliveryEventJson.GetTime(data, "timestamp"),
            Provider = EmailChannelConstants.Providers.Mailgun,
        };
    }
}
