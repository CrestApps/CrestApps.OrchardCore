using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// What a guest can find out about their orders without signing in, for the Track my order and Find my order pages and
/// the storefront AI tools alike: a paid order found by its number together with the email it was placed with, and an
/// email with the signed links to every recent order placed with an address, sent only to that address. The guesses are
/// limited per client address (and, for the email, per address emailed), so neither can be used to probe the store.
/// </summary>
public sealed class GuestOrderLookupService
{
    /// <summary>
    /// The most orders one Find my order email links to.
    /// </summary>
    public const int FindLimit = 10;

    /// <summary>
    /// The scope of the limit on Track my order guesses.
    /// </summary>
    public const string TrackScope = "track-order";

    /// <summary>
    /// The scope of the limit on Find my order requests per client address.
    /// </summary>
    public const string FindScope = "find-order";

    /// <summary>
    /// The scope of the limit on Find my order emails per address emailed.
    /// </summary>
    public const string FindEmailScope = "find-order-email";

    private static readonly TimeSpan _findWindow = TimeSpan.FromDays(365);
    private static readonly System.ComponentModel.DataAnnotations.EmailAddressAttribute _emailAddress = new();

    private readonly IOrderStore _orderStore;
    private readonly IOrderLinkService _orderLinks;
    private readonly OrderLinksEmailBuilder _linksEmailBuilder;
    private readonly IPaymentAttemptLimiter _limiter;
    private readonly ICommerceEmailSender _emailSender;
    private readonly IClock _clock;

    public GuestOrderLookupService(
        IOrderStore orderStore,
        IOrderLinkService orderLinks,
        OrderLinksEmailBuilder linksEmailBuilder,
        IPaymentAttemptLimiter limiter,
        ICommerceEmailSender emailSender,
        IClock clock)
    {
        _orderStore = orderStore;
        _orderLinks = orderLinks;
        _linksEmailBuilder = linksEmailBuilder;
        _limiter = limiter;
        _emailSender = emailSender;
        _clock = clock;
    }

    /// <summary>
    /// Returns whether the text is an email address.
    /// </summary>
    /// <param name="email">The text.</param>
    public static bool IsEmail(string email)
        => !string.IsNullOrWhiteSpace(email) && _emailAddress.IsValid(email.Trim());

    /// <summary>
    /// Finds a paid order by its number and the email it was placed with. Both must match, and the guesses are limited
    /// per client address, so a number alone or an email alone finds nothing.
    /// </summary>
    /// <param name="orderNumber">The order's number, with or without a leading #.</param>
    /// <param name="email">The email the order was placed with.</param>
    /// <param name="clientAddress">The client's address, such as its IP address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The order, or <see langword="null"/> when none matches or the guesses ran out.</returns>
    public async Task<Order> FindAsync(string orderNumber, string email, string clientAddress, CancellationToken cancellationToken = default)
    {
        var number = orderNumber?.Trim().TrimStart('#');
        email = email?.Trim();

        if (string.IsNullOrEmpty(number) || string.IsNullOrEmpty(email) ||
            !await _limiter.AcquireAsync(TrackScope, clientAddress ?? "unknown"))
        {
            return null;
        }

        var order = await _orderStore.FindByNumberAsync(number.ToUpperInvariant(), cancellationToken);

        return order is { Status: OrderStatus.Paid } && string.Equals(order.CustomerEmail?.Trim(), email, StringComparison.OrdinalIgnoreCase)
            ? order
            : null;
    }

    /// <summary>
    /// Emails the signed links to the orders placed with the address in the last year, to that address only. The answer
    /// is the same whether or not there are orders, so it never tells who has bought here; the limits keep it from
    /// flooding someone with email.
    /// </summary>
    /// <param name="email">The email address.</param>
    /// <param name="clientAddress">The client's address, such as its IP address.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> only when the text is not an email address.</returns>
    public async Task<bool> EmailLinksAsync(string email, string clientAddress, CancellationToken cancellationToken = default)
    {
        if (!IsEmail(email))
        {
            return false;
        }

        email = email.Trim();

        if (await _limiter.AcquireAsync(FindScope, clientAddress ?? "unknown") &&
            await _limiter.AcquireAsync(FindEmailScope, email.ToUpperInvariant()))
        {
            await SendLinksAsync(email, cancellationToken);
        }

        return true;
    }

    private async Task SendLinksAsync(string email, CancellationToken cancellationToken)
    {
        if (!_emailSender.CanSend)
        {
            return;
        }

        var since = _clock.UtcNow - _findWindow;
        var (_, orders) = await _orderStore.PageAsync(new OrderQuery
        {
            CustomerEmail = email,
            Statuses = [OrderStatus.Paid, OrderStatus.AwaitingPayment],
        }, 0, FindLimit, cancellationToken);

        var recent = new List<(Order Order, string Url)>();

        foreach (var order in orders.Where(order => order.CreatedUtc >= since))
        {
            if (await _orderLinks.CreateUrlAsync(order) is { } url)
            {
                recent.Add((order, url));
            }
        }

        if (recent.Count == 0)
        {
            return;
        }

        await _emailSender.SendAsync(new CommerceEmail
        {
            To = email,
            Reference = "Find my order",
        }, async _ =>
        {
            var message = await _linksEmailBuilder.BuildAsync(recent);

            return new CommerceEmailContent
            {
                Subject = message.Subject,
                Text = message.Text,
                Html = message.Html,
            };
        }, cancellationToken);
    }
}
