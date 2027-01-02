using System.Text;
using System.Text.Encodings.Web;
using CrestApps.Core;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Orders.Services;

/// <summary>
/// Orders the store puts together for a buyer, such as from a phone call: priced like a cart (the buyer's own prices
/// when they have an account), kept as a draft the store can change, and emailed to the buyer to pay. The buyer pays
/// through the usual checkout, where shipping and tax are added.
/// </summary>
public sealed class DraftOrderService
{
    private static readonly System.ComponentModel.DataAnnotations.EmailAddressAttribute _emailAddress = new();

    private readonly ICartService _cartService;
    private readonly IOrderService _orderService;
    private readonly IOrderStore _orderStore;
    private readonly IOrderLinkService _links;
    private readonly UserManager<IUser> _userManager;
    private readonly IServiceProvider _serviceProvider;
    private readonly HtmlEncoder _encoder;
    private readonly IClock _clock;
    private readonly ICommerceEmailSender _emailSender;

    internal readonly IStringLocalizer S;

    public DraftOrderService(
        ICartService cartService,
        IOrderService orderService,
        IOrderStore orderStore,
        IOrderLinkService links,
        UserManager<IUser> userManager,
        IServiceProvider serviceProvider,
        HtmlEncoder encoder,
        IClock clock,
        IStringLocalizer<DraftOrderService> stringLocalizer,
        ICommerceEmailSender emailSender)
    {
        _cartService = cartService;
        _orderService = orderService;
        _orderStore = orderStore;
        _links = links;
        _userManager = userManager;
        _serviceProvider = serviceProvider;
        _encoder = encoder;
        _clock = clock;
        _emailSender = emailSender;
        S = stringLocalizer;
    }

    /// <summary>
    /// Prices the lines for the buyer, without saving anything, such as to show the store what the draft comes to. A
    /// saved draft keeps its currency, such as a quote the buyer asked for in theirs.
    /// </summary>
    public Task<CartPricing> PriceAsync(DraftOrderInput input, string cartId, string currency = null, CancellationToken cancellationToken = default)
        => PriceAsync(input, cartId, currency, existing: null, cancellationToken);

    /// <summary>
    /// Prices the lines for the buyer, keeping what the existing order's lines carry besides the product, such as their
    /// add-ons and a booking's dates, so a quote the buyer asked for is priced as they chose it.
    /// </summary>
    public async Task<CartPricing> PriceAsync(DraftOrderInput input, string cartId, string currency, Order existing, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var kept = (existing?.Lines ?? []).Where(line => !string.IsNullOrEmpty(line.LineId)).ToDictionary(line => line.LineId, StringComparer.Ordinal);

        // An invoice another module made for the draft doesn't follow it to another currency, and its payment settles it.
        var documentCurrency = existing is null ? null : await OrderDocumentLinks.GetCurrencyAsync(_serviceProvider?.GetServices<IOrderDocumentSender>(), existing, cancellationToken);

        var cart = new Cart
        {
            // An order's own id when it has no cart, such as a quote, so what it holds, such as a booking's dates, counts as its own.
            ItemId = cartId ?? existing?.ItemId ?? UniqueId.GenerateId(),
            UserId = await GetUserIdAsync(input.CustomerEmail, existing),
            Lines = input.Lines
                .Where(line => line.Quantity > 0 && !string.IsNullOrEmpty(line.ContentItemId))
                .Select(line => new CartLine
                {
                    LineId = string.IsNullOrEmpty(line.LineId) ? UniqueId.GenerateId() : line.LineId,
                    ContentItemId = line.ContentItemId,
                    VariantId = string.IsNullOrEmpty(line.VariantId) ? null : line.VariantId,
                    Quantity = line.Quantity,
                    AddedUtc = now,
                    AddOns = kept.TryGetValue(line.LineId ?? string.Empty, out var keptLine) && keptLine.ContentItemId == line.ContentItemId && keptLine.AddOns is { Count: > 0 } addOns
                        ? addOns.Where(addOn => !string.IsNullOrEmpty(addOn.AddOnId)).ToDictionary(addOn => addOn.AddOnId, addOn => addOn.Value ?? "true", StringComparer.Ordinal)
                        : null,
                    Details = kept.TryGetValue(line.LineId ?? string.Empty, out var detailed) && detailed.ContentItemId == line.ContentItemId && detailed.Details is { Count: > 0 } details
                        ? new Dictionary<string, string>(details, StringComparer.Ordinal)
                        : null,
                })
                .ToList(),
            Currency = documentCurrency ?? input.ShownCurrency ?? currency,
            CreatedUtc = now,
            ModifiedUtc = now,
        };

        // Its own currency, or its products' when it was stored without one, not that of a market, such as the one of the
        // browser staff change it from in a chat.
        cart.KeepsCurrency = existing is not null || !string.IsNullOrEmpty(cart.Currency);

        // Without a document, it moves to its products' currency once none of them is sold in its own, such as when staff take
        // out all that were.
        return documentCurrency is not null
            ? await _cartService.PriceAsync(cart, cancellationToken)
            : await _cartService.PriceOrChangeCurrencyAsync(cart, cancellationToken);
    }

    /// <summary>
    /// Saves the draft: a new order, or new lines and details for one not checked out yet. Returns the order, or the
    /// problems for the store.
    /// </summary>
    public async Task<(Order Order, IReadOnlyList<string> Problems)> SaveAsync(Order existing, DraftOrderInput input, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var problems = new List<string>();
        var email = input.CustomerEmail?.Trim();

        if (string.IsNullOrEmpty(email) || !_emailAddress.IsValid(email))
        {
            problems.Add(S["Enter the buyer's email address; the invoice goes there."]);
        }

        if (existing is not null && (existing.Status != OrderStatus.Draft || existing.Invoice is null))
        {
            problems.Add(S["The buyer has started paying this order, so it can't be changed now."]);
        }

        var pricing = await PriceAsync(input, existing?.CartId, existing?.Currency, existing, cancellationToken);

        if (pricing.Lines.Count == 0)
        {
            problems.Add(S["Add at least one product."]);
        }

        problems.AddRange(pricing.Lines.Where(line => line.Problem is not null).Select(line => $"{line.Title}: {line.Problem.Value}"));

        if (await GetDocumentProblemAsync(existing, pricing, cancellationToken) is { } documentProblem)
        {
            problems.Add(documentProblem);
        }
        else if (GetCurrencyProblem(input, existing, pricing) is { } currencyProblem)
        {
            problems.Add(currencyProblem);
        }

        if (problems.Count > 0)
        {
            return (null, problems);
        }

        var hadNoCurrency = existing is not null && string.IsNullOrEmpty(existing.Currency);
        IReadOnlyList<string> closedPage = [];

        // The pages the buyer has open are closed before the order changes, and its link opens a new one.
        if (existing is not null && _serviceProvider?.GetService<OrderOpenCheckouts>() is { } checkouts)
        {
            var (canChange, hasClosed) = await checkouts.CloseAllAsync(existing, cancellationToken);

            if (hasClosed)
            {
                closedPage = [S["The page the buyer had open for this order was closed. The order's link opens a new one."]];
            }

            if (!canChange)
            {
                return (null, [S["The buyer has started a payment for this order that may still go through, so it can't be changed now. Try again later, or make a new order."], .. closedPage]);
            }
        }

        var order = existing;

        if (order is null)
        {
            // Made by staff, so the order doesn't take their language.
            var created = await _orderService.CreateFromCartAsync(pricing, draft =>
            {
                draft.Channel = OrderChannels.Draft;
                draft.Culture = null;
            }, cancellationToken);

            if (!created.Succeeded)
            {
                return (null, created.Problems);
            }

            order = created.Order;
            order.Invoice = new OrderInvoice { CreatedBy = actorName };

            if (!string.IsNullOrEmpty(input.AddsToOrderId) && await _orderStore.FindByIdAsync(input.AddsToOrderId, cancellationToken) is { } original)
            {
                order.Invoice.AddsToOrderId = original.ItemId;
                order.Invoice.AddsToOrderNumber = original.OrderNumber;
            }
        }
        else
        {
            var refused = await _orderService.ReplaceLinesAsync(order, pricing, cancellationToken);

            if (refused.Count > 0)
            {
                return (null, [.. refused, .. closedPage]);
            }
        }

        ApplyPrices(order, input.Lines);

        var previousEmail = order.CustomerEmail;
        var previousUserId = order.UserId;

        order.CustomerEmail = email;
        order.CustomerName = string.IsNullOrWhiteSpace(input.CustomerName) ? order.CustomerName ?? email : input.CustomerName.Trim();

        await ChangeUserAsync(order, pricing.Cart.UserId, previousEmail, cancellationToken);
        order.Invoice.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        order.Invoice.DueUtc = input.DueUtc;

        // An order kept for an approval is the store's from now on, unless it is still for the user who placed it, who finds it
        // among theirs.
        if (order.Invoice.IsForApproval && (order.UserId is null || !string.Equals(order.UserId, previousUserId, StringComparison.Ordinal)))
        {
            order.Invoice.IsForApproval = false;
            order.Invoice.CreatedBy = actorName;
        }

        // With Customers enabled, an order for someone with an account belongs to their customer.
        if (order.UserId is not null && _serviceProvider.GetService<ICustomerService>() is { } customers &&
            await customers.GetOrCreateForUserAsync(order.UserId, cancellationToken) is { } customer)
        {
            order.CustomerId = customer.ItemId;
        }

        order.ModifiedUtc = _clock.UtcNow;
        await _orderStore.UpdateAsync(order, cancellationToken);

        // Stored before orders kept their currency, and listed for staff until now.
        if (hadNoCurrency && _serviceProvider?.GetService<OrderCurrencyIssues>() is { } issues)
        {
            await issues.CloseAsync(order, actorName, cancellationToken);
        }

        return (order, []);
    }

    private async Task ChangeUserAsync(Order order, string userId, string previousEmail, CancellationToken cancellationToken)
    {
        var previousUserId = order.UserId;
        var isSameEmail = string.Equals(previousEmail, order.CustomerEmail, StringComparison.OrdinalIgnoreCase);

        order.UserId = userId;

        // Without a user, the email alone says who it is for.
        if (string.Equals(previousUserId, userId, StringComparison.Ordinal) && (userId is not null || isSameEmail))
        {
            return;
        }

        foreach (var handler in _serviceProvider?.GetServices<IOrderEventHandler>() ?? [])
        {
            await handler.UserChangedAsync(new OrderUserChangedContext(order, previousUserId), cancellationToken);
        }
    }

    /// <summary>
    /// Emails the buyer the order and a link to pay it. Returns whether it went.
    /// </summary>
    public async Task<bool> SendInvoiceAsync(Order order, string actorName, CancellationToken cancellationToken = default)
        => (await SendAsync(order, actorName, cancellationToken)).Sent;

    /// <summary>
    /// Sends the buyer the order to pay: as another module's document when one sends it (an invoicing module's invoice,
    /// or its estimate for a quote; see <see cref="IOrderDocumentSender"/>), otherwise as the order's own invoice or quote
    /// e-mail with its pay link. Either way the buyer pays through the order's own pay link and checkout.
    /// </summary>
    public async Task<OrderDocumentSendResult> SendAsync(Order order, string actorName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (order.Invoice is null || order.Status is OrderStatus.Paid or OrderStatus.Canceled)
        {
            return new OrderDocumentSendResult().Fail(S["Only a draft order that isn't paid or canceled can be sent."]);
        }

        if (OrderCurrencyService.IsOnHold(order))
        {
            return new OrderDocumentSendResult().Fail(S["This order has no currency, so the buyer couldn't pay it. Edit it, check its prices and save it, then send it."]);
        }

        OrderDocumentSendResult handled = null;

        foreach (var documentSender in _serviceProvider?.GetServices<IOrderDocumentSender>() ?? [])
        {
            handled = await documentSender.SendAsync(order, cancellationToken);

            if (handled is not null)
            {
                break;
            }
        }

        if (handled is not null)
        {
            if (!handled.Sent)
            {
                return handled;
            }

            // The other module may have saved and committed; the order is read again before it is marked sent.
            order = await _orderStore.FindByIdAsync(order.ItemId, cancellationToken) ?? order;
        }
        else if (!await SendOwnEmailAsync(order, cancellationToken))
        {
            return new OrderDocumentSendResult().Fail(S["The invoice couldn't be emailed. Check the email settings and the site's base URL."]);
        }

        order.Invoice.SentUtc = _clock.UtcNow;
        order.Invoice.NotEmailed = handled is not null && !handled.Emailed;
        order.Invoice.SentAs = handled?.DocumentNumber;

        // A quote is offered once it's sent, until the date to pay by.
        if (order.Quote is { Status: OrderQuoteStatus.Requested or OrderQuoteStatus.Sent } quote)
        {
            quote.Status = OrderQuoteStatus.Sent;
            quote.SentUtc = order.Invoice.SentUtc;
            quote.ExpiresUtc = order.Invoice.DueUtc;
        }

        await _orderStore.UpdateAsync(order, cancellationToken);
        await _orderService.AddNoteAsync(order, handled?.Note ?? (order.Quote is null
            ? S["Invoice emailed to {0}.", order.CustomerEmail]
            : S["Quote emailed to {0}.", order.CustomerEmail]), OrderNoteKind.Event, actorName, cancellationToken);

        var result = handled ?? new OrderDocumentSendResult();

        result.Message ??= order.Quote is null
            ? S["Invoice emailed to {0}.", order.CustomerEmail]
            : S["Quote emailed to {0}.", order.CustomerEmail];

        return result;
    }

    // The order's own invoice or quote e-mail, with the link to its pay page.
    private async Task<bool> SendOwnEmailAsync(Order order, CancellationToken cancellationToken)
    {
        var sent = await _emailSender.SendAsync(new CommerceEmail
        {
            Kind = order.Quote is null ? OrderEmailKinds.Invoice : OrderEmailKinds.Quote,
            To = order.CustomerEmail,
            Models = OrderEmailModels.For(order),
            Reference = order.ItemId,
        }, async _ =>
        {
            var payUrl = await _links.CreatePayUrlAsync(order);

            if (string.IsNullOrEmpty(payUrl))
            {
                return null;
            }

            var (subject, text, html) = BuildInvoiceEmail(order, payUrl);

            return new CommerceEmailContent
            {
                Subject = subject,
                Text = text,
                Html = html,
                Values = new Dictionary<string, string>
                {
                    ["PayUrl"] = payUrl,
                },
            };
        }, cancellationToken);

        return sent;
    }

    /// <summary>
    /// Sets the price staff entered for each unit on the lines that have one, in place of the catalog's.
    /// </summary>
    internal static void ApplyPrices(Order order, IReadOnlyList<DraftOrderLineInput> lines)
    {
        var prices = lines
            .Where(line => line.UnitPrice is >= 0)
            .ToDictionary(line => line.LineId, line => Money.Round(line.UnitPrice.Value, order.Currency), StringComparer.Ordinal);

        foreach (var line in order.Lines)
        {
            if (prices.TryGetValue(line.LineId, out var price))
            {
                line.QuotedUnitPrice = price;
                line.UnitPrice = price;
                line.LineTotal = price * line.Quantity;
            }
        }

        order.Subtotal = order.Lines.Sum(line => line.LineTotal);
    }

    /// <summary>
    /// Returns why the draft has to be looked at again before it's saved: its products moved it to another currency than staff
    /// were shown, or than it was saved in, or to its first one when it was stored without any. A price they set, or the buyer
    /// was quoted, would become the same number of it. Returns <see langword="null"/> when it's in the same one.
    /// </summary>
    internal string GetCurrencyProblem(DraftOrderInput input, Order existing, CartPricing pricing)
    {
        var shown = input.ShownCurrency ?? existing?.Currency;

        if (string.IsNullOrEmpty(pricing.Currency) || string.Equals(shown, pricing.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!string.IsNullOrEmpty(shown))
        {
            return S["This order was in {0} and is now in {1}. Check its prices, then save it.", shown, pricing.Currency];
        }

        return existing is null ? null : S["This order had no currency and is now in {0}. Check its prices, then save it.", pricing.Currency];
    }

    // Why a product priced in another currency can't be on the draft, when that is because of a document made for it: staff can
    // edit as they like, but only ending the document lets the draft go to another currency.
    private async Task<string> GetDocumentProblemAsync(Order existing, CartPricing pricing, CancellationToken cancellationToken)
        => existing is not null &&
            pricing.Lines.Any(line => line.Price is not null && !string.Equals(line.Price.Currency, pricing.Currency, StringComparison.OrdinalIgnoreCase)) &&
            await OrderDocumentLinks.GetCurrencyAsync(_serviceProvider?.GetServices<IOrderDocumentSender>(), existing, cancellationToken) is { } currency
                ? S["An invoice or estimate in {0} was made for this order, which keeps it in {0}. To sell it in another currency, void the invoice or cancel the estimate first. Delete it instead while it's still a draft.", currency]
                : null;

    /// <summary>
    /// Returns what a priced line comes to at the price staff entered for each unit, or else the catalog's. A line priced in
    /// another currency than the order's is refused, so it comes to nothing that can be shown or added up in the order's.
    /// </summary>
    internal static decimal? GetLineTotal(CartPricing pricing, CartLinePricing line, decimal? unitPrice)
    {
        if (line.Price is not null && !string.Equals(line.Price.Currency, pricing.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return unitPrice is { } price ? price * line.Line.Quantity : line.LineTotal;
    }

    internal (string Subject, string Text, string Html) BuildInvoiceEmail(Order order, string payUrl)
    {
        var isQuote = order.Quote is not null;
        var subject = isQuote
            ? S["Your quote {0} is ready", order.OrderNumber].Value
            : S["Your order {0} is ready to pay", order.OrderNumber].Value;
        var lead = (isQuote, string.IsNullOrWhiteSpace(order.CustomerName)) switch
        {
            (true, true) => S["Here's the quote you asked for. Accept it by paying; shipping and tax are added then."].Value,
            (true, false) => S["Hi {0}, here's the quote you asked for. Accept it by paying; shipping and tax are added then.", order.CustomerName].Value,
            (false, true) => S["Here's the order we put together for you. Shipping and tax are added when you pay."].Value,
            _ => S["Hi {0}, here's the order we put together for you. Shipping and tax are added when you pay.", order.CustomerName].Value,
        };

        var text = new StringBuilder().AppendLine(lead).AppendLine();
        var html = new StringBuilder("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#212529;max-width:600px\">")
            .Append("<p>").Append(_encoder.Encode(lead)).Append("</p>");

        if (!string.IsNullOrWhiteSpace(order.Invoice?.Note))
        {
            text.AppendLine(order.Invoice.Note).AppendLine();
            html.Append("<p style=\"white-space:pre-line\">").Append(_encoder.Encode(order.Invoice.Note)).Append("</p>");
        }

        html.Append("<table style=\"border-collapse:collapse;width:100%\">");

        foreach (var line in order.Lines)
        {
            var title = OrderLineText.Describe(line);
            var amount = ProductPriceFormatter.Format(line.LineTotal, order.Currency);

            text.AppendLine($"{line.Quantity} × {title}  {amount}");
            html.Append("<tr><td style=\"padding:4px 0\">").Append(line.Quantity).Append(" × ").Append(_encoder.Encode(title)).Append("</td>")
                .Append("<td style=\"padding:4px 0;text-align:right\">").Append(_encoder.Encode(amount)).Append("</td></tr>");
        }

        var subtotal = S["Subtotal: {0}", ProductPriceFormatter.Format(order.Subtotal, order.Currency)].Value;

        text.AppendLine().AppendLine(subtotal);
        html.Append("</table><p><strong>").Append(_encoder.Encode(subtotal)).Append("</strong></p>");

        if (order.Invoice?.DueUtc is { } due)
        {
            var dueText = isQuote ? S["The quote is offered until {0:D}.", due].Value : S["Please pay by {0:D}.", due].Value;

            text.AppendLine(dueText);
            html.Append("<p>").Append(_encoder.Encode(dueText)).Append("</p>");
        }

        var pay = isQuote ? S["Review and accept"].Value : S["Review and pay"].Value;

        text.AppendLine().AppendLine($"{pay}: {payUrl}");
        html.Append("<p><a href=\"").Append(_encoder.Encode(payUrl)).Append("\" style=\"display:inline-block;padding:10px 18px;background:#0d6efd;color:#fff;text-decoration:none;border-radius:4px\">")
            .Append(_encoder.Encode(pay)).Append("</a></p></div>");

        return (subject, text.ToString(), html.ToString());
    }

    // Who the draft is for. Staff who leave the customer's email as it was keep the customer, also one who signs in with another
    // email by now. When their user is gone, whoever signed up with the email since gets it.
    private async Task<string> GetUserIdAsync(string email, Order existing)
    {
        var keptId = string.Equals(existing?.CustomerEmail, email?.Trim(), StringComparison.OrdinalIgnoreCase) ? existing?.UserId : null;

        if (keptId is not null && await _userManager.FindByIdAsync(keptId) is not null)
        {
            return keptId;
        }

        return await FindUserAsync(email) is { } user ? await _userManager.GetUserIdAsync(user) : keptId;
    }

    private async Task<IUser> FindUserAsync(string email)
        => string.IsNullOrWhiteSpace(email) || !_emailAddress.IsValid(email.Trim()) ? null : await _userManager.FindByEmailAsync(email.Trim());
}

/// <summary>
/// What the store entered for a draft order.
/// </summary>
public sealed class DraftOrderInput
{
    public string CustomerEmail { get; init; }

    public string CustomerName { get; init; }

    public string Note { get; init; }

    public DateTime? DueUtc { get; init; }

    public string AddsToOrderId { get; init; }

    /// <summary>
    /// Gets the currency staff were shown the draft in, which the prices they set are in and it's priced in while one of its
    /// products is sold in it, or <see langword="null"/> for the saved draft's. It's kept in upper case, as currencies are.
    /// </summary>
    public string ShownCurrency
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToUpperInvariant();
    }

    public IReadOnlyList<DraftOrderLineInput> Lines { get; init; } = [];
}

/// <summary>
/// A line of a draft: the product and how many, and the price for each unit staff set, such as on a quote, or none
/// for the catalog's.
/// </summary>
public sealed record DraftOrderLineInput(string LineId, string ContentItemId, string VariantId, int Quantity, decimal? UnitPrice = null);
