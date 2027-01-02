using System.Text;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Emails buyers who left a checkout without paying, once per order, with what they chose and a link back.
/// </summary>
public sealed class CheckoutRecoveryService
{
    private const int PageSize = 200;

    // A buyer who left more than a week ago has moved on; a recovery email then is noise.
    private static readonly TimeSpan _window = TimeSpan.FromDays(7);

    private static readonly HtmlEncoder _encoder = HtmlEncoder.Default;

    private static readonly HashSet<OrderCancelReason> _leftReasons =
    [
        OrderCancelReason.CheckoutCanceled,
        OrderCancelReason.CheckoutExpired,
        OrderCancelReason.Abandoned,
        OrderCancelReason.PaymentFailed,
    ];

    private readonly IOrderStore _orderStore;
    private readonly ICheckoutSessionStore _sessionStore;
    private readonly CheckoutRecoveryLinks _links;
    private readonly ISiteService _siteService;
    private readonly ICommerceEmailSender _emailSender;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public CheckoutRecoveryService(
        IOrderStore orderStore,
        ICheckoutSessionStore sessionStore,
        CheckoutRecoveryLinks links,
        ISiteService siteService,
        ICommerceEmailSender emailSender,
        IClock clock,
        ILogger<CheckoutRecoveryService> logger,
        IStringLocalizer<CheckoutRecoveryService> stringLocalizer)
    {
        _orderStore = orderStore;
        _sessionStore = sessionStore;
        _links = links;
        _siteService = siteService;
        _emailSender = emailSender;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the orders whose buyer may be due a recovery email, by id. Each is checked again as its email is sent.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListCandidatesAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<OrderSettings>();

        if (!settings.SendRecoveryEmails || !_emailSender.CanSend)
        {
            return [];
        }

        var now = _clock.UtcNow;
        var leftBefore = GetLeftBefore(settings, now);

        var (_, orders) = await _orderStore.PageAsync(new OrderQuery
        {
            Statuses = [OrderStatus.AwaitingPayment, OrderStatus.Canceled],
            CreatedOnOrAfter = now - _window,
            CreatedBefore = leftBefore,
        }, 0, PageSize, cancellationToken);

        string[] candidates = [.. orders.Where(order => IsLeft(order, leftBefore)).Select(order => order.ItemId)];

        if (candidates.Length > 0 && string.IsNullOrEmpty(await _links.CreateUrlAsync(candidates[0])))
        {
            _logger.LogWarning("Recovery emails need the site's base URL to link back to the checkout; none was sent.");

            return [];
        }

        return candidates;
    }

    /// <summary>
    /// Sends an order's recovery email when it is due, and returns whether it was sent. The caller records it with
    /// <see cref="RecordSentAsync"/>, once: a failed send is tried again on the next run.
    /// </summary>
    public async Task<bool> SendAsync(string orderId, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<OrderSettings>();

        if (await _orderStore.FindByIdAsync(orderId, cancellationToken) is not { } order)
        {
            return false;
        }

        var (email, name) = await GetContactAsync(order);

        if (string.IsNullOrWhiteSpace(email) || !await IsDueAsync(order, email, GetLeftBefore(settings, _clock.UtcNow), cancellationToken))
        {
            return false;
        }

        var url = await _links.CreateUrlAsync(order.ItemId);

        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        var site = await _siteService.GetSiteSettingsAsync();

        // Written in the language the buyer shopped in.
        return await _emailSender.SendAsync(new CommerceEmail
        {
            Kind = OrderEmailKinds.Recovery,
            To = email,
            Models = OrderEmailModels.For(order),
            Culture = order.Culture,
            Reference = order.OrderNumber,
        }, _ =>
        {
            var (subject, text, html) = Build(order, name, url, site.SiteName);

            return Task.FromResult(new CommerceEmailContent
            {
                Subject = subject,
                Text = text,
                Html = html,
                Values = new Dictionary<string, string>
                {
                    ["RecoveryUrl"] = url,
                },
            });
        }, cancellationToken);
    }

    /// <summary>
    /// Records that an order's recovery email was sent, so it is never sent again.
    /// </summary>
    public async Task RecordSentAsync(string orderId)
    {
        if (await _orderStore.FindByIdAsync(orderId) is { } order)
        {
            order.RecoveryEmailSentUtc = _clock.UtcNow;
            await _orderStore.UpdateAsync(order);
        }
    }

    private static DateTime GetLeftBefore(OrderSettings settings, DateTime now)
        => now - TimeSpan.FromHours(Math.Max(1, settings.RecoveryDelayHours));

    // An unpaid order takes its customer's email only when it is paid; until then it is on the checkout's contact step.
    private async Task<(string Email, string Name)> GetContactAsync(Order order)
    {
        if (!string.IsNullOrWhiteSpace(order.CustomerEmail))
        {
            return (order.CustomerEmail, order.CustomerName);
        }

        if (string.IsNullOrEmpty(order.CheckoutSessionId) ||
            await _sessionStore.GetAsync(order.CheckoutSessionId) is not { } session ||
            !session.TryGet<CheckoutContactInfo>(out var contact) ||
            contact is null)
        {
            return (null, null);
        }

        return (contact.Email, contact.DisplayName);
    }

    private async Task<bool> IsDueAsync(Order order, string email, DateTime leftBefore, CancellationToken cancellationToken)
    {
        if (!IsLeft(order, leftBefore))
        {
            return false;
        }

        // A buyer who came back and paid since needs no reminder.
        var (paidSince, _) = await _orderStore.PageAsync(new OrderQuery
        {
            CustomerEmail = email,
            Statuses = [OrderStatus.Paid],
            CreatedOnOrAfter = order.CreatedUtc,
        }, 0, 1, cancellationToken);

        return paidSince == 0;
    }

    private static bool IsLeft(Order order, DateTime leftBefore)
    {
        if (order.Status is not (OrderStatus.AwaitingPayment or OrderStatus.Canceled))
        {
            return false;
        }

        if (order.RecoveryEmailSentUtc.HasValue || (order.Lines?.Count ?? 0) == 0)
        {
            return false;
        }

        // Its amounts can't be shown, and it can't be paid, until staff checked it.
        if (OrderCurrencyService.IsOnHold(order))
        {
            return false;
        }

        // Canceled only because the buyer left, failed to pay, or let the checkout expire; and left a while ago.
        if (order.Status == OrderStatus.Canceled && (order.CancelReason is not { } reason || !_leftReasons.Contains(reason) || order.CanceledUtc > leftBefore))
        {
            return false;
        }

        return order.Status != OrderStatus.AwaitingPayment || order.ModifiedUtc <= leftBefore;
    }

    internal (string Subject, string Text, string Html) Build(Order order, string customerName, string url, string siteName)
    {
        string Money(decimal amount) => ProductPriceFormatter.Format(amount, order.Currency);

        var store = string.IsNullOrWhiteSpace(siteName) ? S["our store"].Value : siteName;
        var greeting = string.IsNullOrWhiteSpace(customerName)
            ? S["You left something behind."].Value
            : S["{0}, you left something behind.", customerName].Value;
        var lead = S["Your checkout at {0} wasn't finished. Here's what you chose; it's waiting for you.", store].Value;
        var action = S["Return to your cart"].Value;
        var footer = S["You're getting this one email because you started a checkout. If you've changed your mind, there's nothing to do."].Value;

        var text = new StringBuilder().AppendLine(greeting).AppendLine(lead).AppendLine();
        var html = new StringBuilder()
            .Append("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#212529;max-width:600px\">")
            .Append("<p style=\"font-size:16px;font-weight:bold\">").Append(_encoder.Encode(greeting)).Append("</p>")
            .Append("<p>").Append(_encoder.Encode(lead)).Append("</p>")
            .Append("<table style=\"width:100%;border-collapse:collapse\">");

        foreach (var line in order.Lines)
        {
            var title = string.IsNullOrEmpty(line.VariantTitle) ? line.Title : $"{line.Title} ({line.VariantTitle})";

            if (line.AddOns is { Count: > 0 })
            {
                title += " · " + string.Join(" · ", line.AddOns.Select(OrderLineText.DescribeAddOn));
            }

            text.AppendLine($"{line.Quantity} × {title}  {Money(line.LineTotal)}");
            html.Append("<tr><td style=\"padding:6px 0;border-bottom:1px solid #f1f3f5\">").Append(line.Quantity).Append(" × ").Append(_encoder.Encode(title ?? string.Empty)).Append("</td>")
                .Append("<td style=\"padding:6px 0;border-bottom:1px solid #f1f3f5;text-align:right\">").Append(_encoder.Encode(Money(line.LineTotal))).Append("</td></tr>");
        }

        html.Append("</table>")
            .Append("<p style=\"margin:24px 0\"><a href=\"").Append(_encoder.Encode(url)).Append("\" style=\"background:#0d6efd;color:#ffffff;text-decoration:none;padding:12px 20px;border-radius:6px;display:inline-block\">")
            .Append(_encoder.Encode(action)).Append("</a></p>")
            .Append("<p style=\"color:#6c757d;font-size:12px\">").Append(_encoder.Encode(footer)).Append("</p>")
            .Append("</div>");

        text.AppendLine().AppendLine($"{action}: {url}").AppendLine().AppendLine(footer);

        return (S["You left something in your cart at {0}", store].Value, text.ToString(), html.ToString());
    }
}
