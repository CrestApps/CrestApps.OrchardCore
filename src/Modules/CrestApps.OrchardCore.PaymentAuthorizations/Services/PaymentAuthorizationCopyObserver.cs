using System.Net;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Sends the person who signed their copy of the authorization, and confirms when it is revoked: as a notification when
/// they have an account and Notifications is on, by e-mail otherwise.
/// </summary>
internal sealed class PaymentAuthorizationCopyObserver : IPaymentAuthorizationObserver
{
    private readonly ITemplatedEmailOutbox _outbox;
    private readonly IPaymentAuthorizationUserNotifier _notifier;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly SiteUrlGenerator _urls;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationCopyObserver(
        ITemplatedEmailOutbox outbox,
        IEnumerable<IPaymentAuthorizationUserNotifier> notifiers,
        PaymentAuthorizationDescriptions descriptions,
        SiteUrlGenerator urls,
        ILogger<PaymentAuthorizationCopyObserver> logger,
        IStringLocalizer<PaymentAuthorizationCopyObserver> stringLocalizer)
    {
        _outbox = outbox;
        _notifier = notifiers.LastOrDefault();
        _descriptions = descriptions;
        _urls = urls;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task GrantedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        await SendAsync(authorization, PaymentAuthorizationsConstants.EmailKinds.Copy, new PaymentAuthorizationMessage(
            S["Your copy: {0}", authorization.TextTitle],
            [S["Thank you, {0}. This is your copy of the payment authorization you signed for {1}. Please keep it.", authorization.SignerName, authorization.PayerName]],
            authorization.Text,
            await GetUrlAsync(authorization),
            S["See or revoke this authorization"]), cancellationToken);
    }

    /// <inheritdoc/>
    public async Task RevokedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        await SendAsync(authorization, PaymentAuthorizationsConstants.EmailKinds.Revoked, new PaymentAuthorizationMessage(
            S["Revoked: {0}", authorization.TextTitle],
            [
                S["The payment authorization of {0} for {1} was revoked. No new payment is taken with it.", authorization.PayerName, GetMethod(authorization)],
                S["A payment that was already sent may still complete."],
            ],
            AuthorizationText: null,
            await GetUrlAsync(authorization),
            S["See this authorization"]), cancellationToken);
    }

    private async Task SendAsync(PaymentAuthorization authorization, string kind, PaymentAuthorizationMessage message, CancellationToken cancellationToken)
    {
        if (_notifier is not null
            && !string.IsNullOrEmpty(authorization.SignerUserId)
            && await _notifier.NotifyAsync(authorization.SignerUserId, authorization, message, cancellationToken))
        {
            return;
        }

        if (string.IsNullOrEmpty(authorization.SignerEmail))
        {
            _logger.LogWarning("The signer of the payment authorization '{AuthorizationId}' has no e-mail address and can't be notified, so they got no copy.", authorization.ItemId.SanitizeLogValue());

            return;
        }

        await _outbox.SendAsync(new TemplatedEmail
        {
            Kind = kind,
            To = authorization.SignerEmail,
            Reference = authorization.ItemId,
            Source = new RecordRef(PaymentAuthorizationsConstants.RecordKind, authorization.ItemId),
        }, _ => Task.FromResult(new TemplatedEmailContent
        {
            Subject = message.Subject,
            Text = message.ToText(),
            Html = string.Concat(message.Lines.Select(line => $"<p>{WebUtility.HtmlEncode(line)}</p>"))
                + (message.AuthorizationText is null ? null : $"<div style=\"white-space: pre-wrap; border: 1px solid #ccc; padding: 12px\">{WebUtility.HtmlEncode(message.AuthorizationText)}</div>")
                + (message.Url is null ? null : $"<p><a href=\"{WebUtility.HtmlEncode(message.Url)}\">{WebUtility.HtmlEncode(message.LinkText)}</a></p>"),
            Values = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Text"] = message.AuthorizationText ?? string.Empty,
                ["PayerName"] = authorization.PayerName ?? string.Empty,
                ["SignerName"] = authorization.SignerName ?? string.Empty,
                ["Method"] = GetMethod(authorization),
                ["Url"] = message.Url ?? string.Empty,
            },
        }), cancellationToken);
    }

    private string GetMethod(PaymentAuthorization authorization)
        => string.IsNullOrEmpty(authorization.Last4)
            ? authorization.MethodLabel ?? _descriptions.GetRail(authorization.Rail)
            : S["{0}, ending in {1}", authorization.MethodLabel, authorization.Last4].Value;

    // The page needs an account: someone without one has the whole text in the message.
    private Task<string> GetUrlAsync(PaymentAuthorization authorization)
        => _urls.GetUrlAsync(PaymentAuthorizationsConstants.RouteNames.MyAuthorization, new
        {
            area = PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
            controller = "MyPaymentAuthorizations",
            action = "Details",
            id = authorization.ItemId,
        });
}
