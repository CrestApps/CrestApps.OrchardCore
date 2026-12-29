using System.Text;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Reviews.Models;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Reviews.Services;

/// <summary>
/// Asks buyers to review what they bought: one email for each paid order, a number of days after it was paid, with a
/// link to each product's reviews. Only buyers who accept marketing are asked, and only within 60 days of paying.
/// </summary>
public sealed class ReviewRequestService
{
    public const int BatchSize = 200;

    /// <summary>
    /// The kind of the review request email, which the store can write its own template of.
    /// </summary>
    public const string EmailKind = "review-request";

    // Orders paid longer ago than this aren't asked about.
    private const int WindowDays = 60;

    private readonly IOrderStore _orders;
    private readonly ICustomerStore _customers;
    private readonly ICommerceEmailSender _emailSender;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly LinkGenerator _linkGenerator;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public ReviewRequestService(
        IOrderStore orders,
        ICustomerStore customers,
        ICommerceEmailSender emailSender,
        ISiteService siteService,
        IClock clock,
        IStringLocalizer<ReviewRequestService> stringLocalizer,
        LinkGenerator linkGenerator,
        IContentDefinitionManager contentDefinitionManager,
        ILogger<ReviewRequestService> logger)
    {
        _orders = orders;
        _customers = customers;
        _emailSender = emailSender;
        _siteService = siteService;
        _clock = clock;
        _linkGenerator = linkGenerator;
        _contentDefinitionManager = contentDefinitionManager;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the orders whose buyer is due a review request, by id, up to a batch.
    /// </summary>
    public async Task<IReadOnlyList<string>> ListDueAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<ReviewSettings>();
        var site = await _siteService.GetSiteSettingsAsync();

        if (!settings.SendReviewRequests || string.IsNullOrWhiteSpace(site.BaseUrl))
        {
            return [];
        }

        // A server that hasn't served a page of the site yet has no routes, and the links would lead to the home page.
        // An order is asked about once, so it waits for the next run.
        if (string.IsNullOrEmpty(GetProductPath("product")))
        {
            _logger.LogWarning("The links of the review requests can't be built before this server has served a page of the site, so the requests wait for the next run.");

            return [];
        }

        var now = _clock.UtcNow;
        var paidBefore = now.AddDays(-Math.Clamp(settings.ReviewRequestDelayDays, 0, WindowDays));
        var due = new List<Order>();

        // Orders placed in the window, read a page at a time until a batch is found; those already asked are skipped.
        for (var skip = 0; due.Count < BatchSize; skip += 500)
        {
            var (_, page) = await _orders.PageAsync(new OrderQuery
            {
                Statuses = [OrderStatus.Paid],
                CreatedOnOrAfter = now.AddDays(-WindowDays),
                CreatedBefore = paidBefore,
            }, skip, 500, cancellationToken);

            due.AddRange(page.Where(order => order.ReviewRequestSentUtc is null && (order.PaidUtc ?? order.CreatedUtc) <= paidBefore));

            if (page.Count < 500)
            {
                break;
            }
        }

        return [.. due.Take(BatchSize).Select(order => order.ItemId)];
    }

    /// <summary>
    /// Emails an order's review request to a buyer who accepts marketing, and returns whether it went. The caller records
    /// that the buyer was asked with <see cref="RecordAskedAsync"/>, whether it went or not.
    /// </summary>
    public async Task<bool> SendAsync(string orderId, CancellationToken cancellationToken = default)
    {
        if (await _orders.FindByIdAsync(orderId, cancellationToken) is not { Status: OrderStatus.Paid, ReviewRequestSentUtc: null } order)
        {
            return false;
        }

        // Only a line bought as a content item has a page to review: an amount rung up in a register department
        // names no content type the site has.
        var contentTypes = (await _contentDefinitionManager.ListTypeDefinitionsAsync()).Select(type => type.Name).ToHashSet(StringComparer.Ordinal);

        var customer = string.IsNullOrEmpty(order.CustomerId) ? null : await _customers.FindByIdAsync(order.CustomerId, cancellationToken);

        if (customer is not { AcceptsMarketing: true } || string.IsNullOrWhiteSpace(order.CustomerEmail) || !order.Lines.Any(line => IsReviewable(line, contentTypes)))
        {
            return false;
        }

        var site = await _siteService.GetSiteSettingsAsync();

        return await _emailSender.SendAsync(new CommerceEmail
        {
            Kind = EmailKind,
            To = order.CustomerEmail,
            Models = OrderEmailModels.For(order),
            Culture = order.Culture,
            Reference = order.OrderNumber,
        }, _ =>
        {
            var (subject, text, html) = Build(order, site.BaseUrl, site.SiteName, contentTypes);

            return Task.FromResult(new CommerceEmailContent { Subject = subject, Text = text, Html = html });
        }, cancellationToken);
    }

    /// <summary>
    /// Records that the buyer of an order was asked for a review, so they are never asked again.
    /// </summary>
    public async Task RecordAskedAsync(string orderId)
    {
        if (await _orders.FindByIdAsync(orderId) is { } order)
        {
            order.ReviewRequestSentUtc = _clock.UtcNow;
            await _orders.UpdateAsync(order);
        }
    }

    // A line names a product to review when it has a content item of a type the site has; a line without a type kept
    // is taken as one, as orders from before types were kept on lines are.
    internal static bool IsReviewable(OrderLine line, IReadOnlySet<string> contentTypes)
        => !string.IsNullOrEmpty(line?.ContentItemId) &&
            (string.IsNullOrEmpty(line.ContentType) || contentTypes is null || contentTypes.Contains(line.ContentType));

    internal (string Subject, string Text, string Html) Build(Order order, string baseUrl, string storeName, IReadOnlySet<string> contentTypes = null)
    {
        var encoder = HtmlEncoder.Default;
        var subject = S["How was your order from {0}?", storeName].Value;
        var lead = string.IsNullOrWhiteSpace(order.CustomerName)
            ? S["Thanks for your order {0}. Would you tell other shoppers what you think of it?", order.OrderNumber].Value
            : S["Hi {0}, thanks for your order {1}. Would you tell other shoppers what you think of it?", order.CustomerName, order.OrderNumber].Value;

        var text = new StringBuilder().AppendLine(lead).AppendLine();
        var html = new StringBuilder("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#212529;max-width:600px\">")
            .Append("<p>").Append(encoder.Encode(lead)).Append("</p><ul>");

        foreach (var line in order.Lines.Where(line => IsReviewable(line, contentTypes)).DistinctBy(line => line.ContentItemId))
        {
            // The site's address holds the tenant's prefix, so the route's path goes after it as is.
            var path = GetProductPath(line.ContentItemId);
            var url = $"{baseUrl.TrimEnd('/')}{path}#reviews";
            var review = S["Review {0}", line.Title].Value;

            text.AppendLine($"{review}: {url}");
            html.Append("<li style=\"margin:6px 0\"><a href=\"").Append(encoder.Encode(url)).Append("\">").Append(encoder.Encode(review)).Append("</a></li>");
        }

        var why = S["You're getting this because you said yes to news from us. Change that in your account."].Value;

        text.AppendLine().AppendLine(why);
        html.Append("</ul><p style=\"font-size:12px;color:#6c757d\">").Append(encoder.Encode(why)).Append("</p></div>");

        return (subject, text.ToString(), html.ToString());
    }

    private string GetProductPath(string contentItemId)
        => _linkGenerator.GetPathByAction("Display", "Item", new { area = "OrchardCore.Contents", contentItemId });
}
