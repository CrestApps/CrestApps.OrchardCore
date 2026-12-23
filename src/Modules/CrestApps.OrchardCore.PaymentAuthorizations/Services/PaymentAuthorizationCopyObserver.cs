using System.Net;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Sends the person who signed their copy of the authorization, tells the payer's billing contact and the people who
/// manage its billing that it was signed, and confirms when it is revoked. These are messages a person must be able to
/// keep, so they always go by e-mail, and someone who has an account is notified too while Notifications is on.
/// </summary>
internal sealed class PaymentAuthorizationCopyObserver : IPaymentAuthorizationObserver
{
    private readonly ITemplatedEmailOutbox _outbox;
    private readonly IPaymentAuthorizationUserNotifier _notifier;
    private readonly PaymentAuthorizationRecipients _recipients;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly ISiteService _siteService;
    private readonly SiteUrlGenerator _urls;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public PaymentAuthorizationCopyObserver(
        ITemplatedEmailOutbox outbox,
        IEnumerable<IPaymentAuthorizationUserNotifier> notifiers,
        PaymentAuthorizationRecipients recipients,
        PaymentAuthorizationDescriptions descriptions,
        ISiteService siteService,
        SiteUrlGenerator urls,
        ILogger<PaymentAuthorizationCopyObserver> logger,
        IStringLocalizer<PaymentAuthorizationCopyObserver> stringLocalizer)
    {
        _outbox = outbox;
        _notifier = notifiers.LastOrDefault();
        _recipients = recipients;
        _descriptions = descriptions;
        _siteService = siteService;
        _urls = urls;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task GrantedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        var signer = await _recipients.GetSignerAsync(authorization, cancellationToken);

        if (string.IsNullOrEmpty(signer.UserId) && string.IsNullOrEmpty(signer.Email))
        {
            _logger.LogWarning("The signer of the payment authorization '{AuthorizationId}' has no e-mail address and can't be notified, so they got no copy.", authorization.ItemId.SanitizeLogValue());
        }
        else
        {
            var url = await GetUrlAsync(authorization, signer);

            await SendAsync(authorization, signer, PaymentAuthorizationsConstants.EmailKinds.Copy, new PaymentAuthorizationMessage(
                S["Your copy: {0}", authorization.TextTitle],
                [
                    S["Thank you, {0}. This is your copy of the payment authorization you signed for {1}. Please keep it.", authorization.SignerName, authorization.PayerName],
                    .. await GetInstructionsAsync(url),
                ],
                authorization.Text,
                url,
                S["See or revoke this authorization"],
                S["You signed: {0}", authorization.TextTitle],
                S["You signed a payment authorization for {0}.", authorization.PayerName],
                S["You signed a payment authorization for {0}. Your copy comes by e-mail.", authorization.PayerName]), cancellationToken);
        }

        // Someone else may have signed in the payer's name, so the payer hears of it too.
        foreach (var contact in await _recipients.GetPayerContactsAsync(authorization, cancellationToken))
        {
            var url = await GetUrlAsync(authorization, contact);

            await SendAsync(authorization, contact, PaymentAuthorizationsConstants.EmailKinds.PayerCopy, new PaymentAuthorizationMessage(
                S["Signed for {0}: {1}", authorization.PayerName, authorization.TextTitle],
                [
                    S["{0} signed a payment authorization for {1}. You get a copy because you look after the billing of {1}.", authorization.SignerName, authorization.PayerName],
                    S["If nobody at {0} agreed to it, tell {1} right away.", authorization.PayerName, await GetCompanyAsync()],
                    .. await GetInstructionsAsync(url),
                ],
                authorization.Text,
                url,
                S["See or revoke this authorization"],
                // Without the signer: whoever has the link typed that name, and a subject is read before anything else.
                S["Authorization signed for {0}", authorization.PayerName],
                S["{0} signed a payment authorization for {1}. If nobody at {1} agreed to it, tell {2} right away.", authorization.SignerName, authorization.PayerName, await GetCompanyAsync()]), cancellationToken);
        }
    }

    /// <inheritdoc/>
    public async Task RevokedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        var signer = await _recipients.GetSignerAsync(authorization, cancellationToken);

        if (string.IsNullOrEmpty(signer.UserId) && string.IsNullOrEmpty(signer.Email))
        {
            return;
        }

        List<string> lines =
        [
            S["The payment authorization of {0} for {1} was revoked. No new payment is taken with it.", authorization.PayerName, GetMethod(authorization)],
            S["A payment that was already sent may still complete."],
        ];

        if (!signer.CanOpen)
        {
            lines.Add(S["If you have questions, contact {0}.", await GetCompanyAsync()]);
        }

        await SendAsync(authorization, signer, PaymentAuthorizationsConstants.EmailKinds.Revoked, new PaymentAuthorizationMessage(
            S["Revoked: {0}", authorization.TextTitle],
            lines,
            AuthorizationText: null,
            await GetUrlAsync(authorization, signer),
            S["See this authorization"],
            S["No longer in force: {0}", authorization.TextTitle],
            lines[0]), cancellationToken);
    }

    private async Task SendAsync(PaymentAuthorization authorization, PaymentAuthorizationRecipient recipient, string kind, PaymentAuthorizationMessage message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(recipient.Email))
        {
            var isNotified = await NotifyAsync(authorization, recipient, message, cancellationToken);

            _logger.LogWarning("Someone to tell of the payment authorization '{AuthorizationId}' has no e-mail address. Notified on the site instead: {IsNotified}.", authorization.ItemId.SanitizeLogValue(), isNotified);

            return;
        }

        var sent = await _outbox.SendAsync(new TemplatedEmail
        {
            Kind = kind,
            To = recipient.Email,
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

        if (sent.Status == TemplatedEmailOutboxStatus.Skipped)
        {
            _logger.LogWarning("The '{Kind}' e-mail of the payment authorization '{AuthorizationId}' was not sent, because the site turned it off or can't send e-mail.", kind, authorization.ItemId.SanitizeLogValue());
        }

        // After the e-mail, so it promises one only when the e-mail service took it. One that waits may never be sent.
        await NotifyAsync(
            authorization,
            recipient,
            sent.Status == TemplatedEmailOutboxStatus.Sent && message.NoticeWhenSent is not null ? message with { Notice = message.NoticeWhenSent } : message,
            cancellationToken);
    }

    // A notification comes besides the e-mail. One that fails must not make the queue tell this observer again, which would
    // send the e-mails before it twice.
    private async Task<bool> NotifyAsync(PaymentAuthorization authorization, PaymentAuthorizationRecipient recipient, PaymentAuthorizationMessage message, CancellationToken cancellationToken)
    {
        if (_notifier is null || string.IsNullOrEmpty(recipient.UserId))
        {
            return false;
        }

        try
        {
            return await _notifier.NotifyAsync(recipient, authorization, message, cancellationToken);
        }
        catch (Exception exception) when (!(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            _logger.LogError(exception, "Someone to tell of the payment authorization '{AuthorizationId}' could not be notified on the site. Their e-mail is not affected.", authorization.ItemId.SanitizeLogValue());

            return false;
        }
    }

    // A message without a link, because the person can't open the page or the site's address isn't known, still says how to
    // revoke.
    private async Task<IReadOnlyList<string>> GetInstructionsAsync(string url)
    {
        if (url is not null)
        {
            return [];
        }

        var settings = await _siteService.GetSettingsAsync<PaymentAuthorizationSettings>();

        return [string.IsNullOrWhiteSpace(settings.RevocationInstructions)
            ? S["To revoke it, contact {0} before the next payment.", await GetCompanyAsync()]
            : settings.RevocationInstructions];
    }

    private async Task<string> GetCompanyAsync()
    {
        var site = await _siteService.GetSiteSettingsAsync();
        var company = site.GetOrCreate<PaymentAuthorizationSettings>().CompanyName;

        return string.IsNullOrWhiteSpace(company) ? site.SiteName : company;
    }

    private string GetMethod(PaymentAuthorization authorization)
        => string.IsNullOrEmpty(authorization.Last4)
            ? authorization.MethodLabel ?? _descriptions.GetRail(authorization.Rail)
            : S["{0}, ending in {1}", authorization.MethodLabel, authorization.Last4].Value;

    private async Task<string> GetUrlAsync(PaymentAuthorization authorization, PaymentAuthorizationRecipient recipient)
        => recipient.CanOpen
            ? await _urls.GetUrlAsync(PaymentAuthorizationsConstants.RouteNames.MyAuthorization, new
            {
                area = PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
                controller = "MyPaymentAuthorizations",
                action = "Details",
                id = authorization.ItemId,
            })
            : null;
}
