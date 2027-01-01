using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Fundraising.Indexes;
using CrestApps.OrchardCore.Fundraising.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Fundraising.Services;

public interface IDonationStore : ICatalog<Donation>
{
    Task<IReadOnlyList<Donation>> ListByCampaignAsync(string campaignId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Donation>> ListByOrderAsync(string orderId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Donation>> ListByDonorAsync(string userId, CancellationToken cancellationToken = default);
}

public sealed class DonationStore : DocumentCatalog<Donation, DonationIndex>, IDonationStore
{
    public DonationStore(ISession session)
        : base(session)
    {
        CollectionName = FundraisingConstants.CollectionName;
    }

    public async Task<IReadOnlyList<Donation>> ListByCampaignAsync(string campaignId, CancellationToken cancellationToken = default)
        => [.. await Session.Query<Donation, DonationIndex>(index => index.CampaignId == campaignId, collection: CollectionName).ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Donation>> ListByOrderAsync(string orderId, CancellationToken cancellationToken = default)
        => [.. await Session.Query<Donation, DonationIndex>(index => index.OrderId == orderId, collection: CollectionName).ListAsync(cancellationToken)];

    public async Task<IReadOnlyList<Donation>> ListByDonorAsync(string userId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? []
            : [.. await Session.Query<Donation, DonationIndex>(index => index.DonorUserId == userId, collection: CollectionName).OrderByDescending(index => index.CreatedUtc).ListAsync(cancellationToken)];
}

/// <summary>
/// A campaign's progress: what's been given toward its goal, by how many donors, and the days left.
/// </summary>
public sealed record CampaignProgress(decimal Raised, decimal Goal, int Donors, string Currency, int? DaysLeft)
{
    /// <summary>
    /// Gets how far toward the goal it is, from 0 to 100.
    /// </summary>
    public int Percent
        => Goal <= 0m ? 0 : (int)Math.Clamp(Math.Floor(Raised / Goal * 100m), 0m, 100m);
}

/// <summary>
/// Donations: recorded when their order is paid, with a receipt, taken back by a refund, and added up toward each
/// campaign's goal.
/// </summary>
public sealed class DonationService
{
    /// <summary>
    /// The kind of the donation receipt email, which the store can write its own template of. The template reads the
    /// donation as <c>{{ Donation }}</c>.
    /// </summary>
    public const string ReceiptEmailKind = "donation-receipt";

    private readonly IDonationStore _donations;
    private readonly IContentManager _contentManager;
    private readonly ISiteService _siteService;
    private readonly ICommerceEmailSender _emailSender;
    private readonly HtmlEncoder _encoder;
    private readonly IClock _clock;
    private readonly ILocalClock _localClock;
    private readonly IShopperCurrency _shopperCurrency;

    internal readonly IStringLocalizer S;

    public DonationService(
        IDonationStore donations,
        IContentManager contentManager,
        ISiteService siteService,
        ICommerceEmailSender emailSender,
        HtmlEncoder encoder,
        IClock clock,
        ILocalClock localClock,
        IStringLocalizer<DonationService> stringLocalizer,
        IShopperCurrency shopperCurrency)
    {
        _donations = donations;
        _contentManager = contentManager;
        _siteService = siteService;
        _emailSender = emailSender;
        _encoder = encoder;
        _clock = clock;
        _localClock = localClock;
        _shopperCurrency = shopperCurrency;
        S = stringLocalizer;
    }

    /// <summary>
    /// Records a paid order's donations, each with its receipt number, and emails the receipts. An order paid later is no
    /// gift received, and has no receipt, until its money is in. Recording an order twice records nothing more.
    /// </summary>
    public async Task<IReadOnlyList<Donation>> RecordAsync(Order order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!order.IsPaymentCollected || (await _donations.ListByOrderAsync(order.ItemId, cancellationToken)).Count > 0)
        {
            return [];
        }

        var now = _clock.UtcNow;
        var recorded = new List<Donation>();

        // What was given back while the order was still owed was never received.
        var refunded = GetShare(order, order.RefundedAmount);

        foreach (var line in order.Lines ?? [])
        {
            var campaign = await _contentManager.GetPurchasedAsync(line);

            if (campaign?.TryGet<FundraisingCampaignPart>(out var part) != true)
            {
                continue;
            }

            var campaignCurrency = campaign.TryGet<ProductPart>(out var product) && !string.IsNullOrEmpty(product.Currency) ? product.Currency : order.Currency;
            var amount = line.LineTotal;
            var campaignAmount = await _shopperCurrency.ConvertOrKeepAsync(amount, order.Currency, campaignCurrency, isPrice: false, cancellationToken);

            var donation = new Donation
            {
                ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                CampaignId = campaign.ContentItemId,
                CampaignTitle = campaign.DisplayText,
                OrderId = order.ItemId,
                OrderNumber = order.OrderNumber,
                LineId = line.LineId,
                DonorUserId = order.UserId,
                DonorName = order.CustomerName,
                DonorEmail = order.CustomerEmail,
                Amount = amount,
                Currency = order.Currency,
                Refunded = Money.Round(amount * refunded, order.Currency),
                CampaignAmount = campaignAmount,
                Tribute = line.Details?.GetValueOrDefault(FundraisingConstants.TributeDetail),
                TaxDeductible = part.TaxDeductible,

                // One per order line, and the same on every receipt printed of it.
                ReceiptNumber = $"{order.OrderNumber}-{order.Lines.IndexOf(line) + 1}",
                CreatedUtc = now,
            };

            await _donations.CreateAsync(donation, cancellationToken);
            recorded.Add(donation);
        }

        var settings = await _siteService.GetSettingsAsync<FundraisingSettings>();

        if (settings.EmailReceipts)
        {
            foreach (var donation in recorded.Where(donation => donation.TaxDeductible && donation.Refunded < donation.Amount))
            {
                await SendReceiptAsync(donation, settings, cancellationToken);
            }
        }

        return recorded;
    }

    /// <summary>
    /// Takes a refund off the order's donations, in proportion to what each was.
    /// </summary>
    public async Task RefundAsync(Order order, OrderRefund refund, CancellationToken cancellationToken = default)
    {
        var donations = await _donations.ListByOrderAsync(order.ItemId, cancellationToken);
        var refunded = GetShare(order, refund.Amount);

        foreach (var donation in donations)
        {
            var share = Money.Round(donation.Amount * refunded, order.Currency);

            donation.Refunded = Math.Min(donation.Amount, donation.Refunded + share);
            await _donations.UpdateAsync(donation, cancellationToken);
        }
    }

    // How much of the order an amount is, from none to all of it.
    private static decimal GetShare(Order order, decimal amount)
    {
        var total = order.Total ?? order.Subtotal;

        return total <= 0m ? 0m : Math.Clamp(amount / total, 0m, 1m);
    }

    /// <summary>
    /// Returns a campaign's progress toward its goal.
    /// </summary>
    public async Task<CampaignProgress> GetProgressAsync(ContentItem campaign, CancellationToken cancellationToken = default)
    {
        campaign.TryGet<FundraisingCampaignPart>(out var part);

        var donations = await _donations.ListByCampaignAsync(campaign.ContentItemId, cancellationToken);
        var raised = donations.Sum(donation => donation.Amount <= 0m ? 0m : donation.CampaignAmount * (donation.Amount - donation.Refunded) / donation.Amount);
        var donors = donations.Where(donation => donation.Refunded < donation.Amount).Select(donation => donation.DonorUserId ?? donation.DonorEmail ?? donation.OrderId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var currency = campaign.TryGet<ProductPart>(out var product) ? product.Currency : null;
        int? daysLeft = part?.EndsUtc is { } ends ? Math.Max(0, (int)Math.Ceiling((ends - _clock.UtcNow).TotalDays)) : null;

        return new CampaignProgress(Money.Round(raised, currency), part?.Goal ?? 0m, donors, currency, daysLeft);
    }

    private Task<bool> SendReceiptAsync(Donation donation, FundraisingSettings settings, CancellationToken cancellationToken)
        => _emailSender.SendAsync(new CommerceEmail
        {
            Kind = ReceiptEmailKind,
            To = donation.DonorEmail,
            Models = new Dictionary<string, object>(StringComparer.Ordinal) { ["Donation"] = donation },
            Reference = donation.ItemId,
        }, _ => BuildReceiptAsync(donation, settings), cancellationToken);

    private async Task<CommerceEmailContent> BuildReceiptAsync(Donation donation, FundraisingSettings settings)
    {
        var site = await _siteService.GetSiteSettingsAsync();
        var organization = string.IsNullOrWhiteSpace(settings.OrganizationName) ? site.SiteName : settings.OrganizationName;
        var amount = ProductPriceFormatter.Format(donation.Amount - donation.Refunded, donation.Currency);

        // The day the gift was received, in the site's time zone.
        var received = (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(donation.CreatedUtc, DateTimeKind.Utc))).DateTime;
        var lines = new List<string>
        {
            S["Receipt {0}", donation.ReceiptNumber],
            S["Received from {0} on {1}", donation.DonorName ?? donation.DonorEmail, received.ToString("D", CultureInfo.CurrentCulture)],
            S["Donation to {0}: {1}", donation.CampaignTitle, amount],
        };

        if (!string.IsNullOrWhiteSpace(donation.Tribute))
        {
            lines.Add(S["In honor of {0}", donation.Tribute]);
        }

        if (!string.IsNullOrWhiteSpace(settings.TaxId))
        {
            lines.Add(S["{0}, tax ID {1}", organization, settings.TaxId]);
        }

        if (!string.IsNullOrWhiteSpace(settings.ReceiptStatement))
        {
            lines.Add(settings.ReceiptStatement);
        }

        var text = new StringBuilder().AppendLine(S["Thank you for your donation to {0}.", organization]).AppendLine();
        var html = new StringBuilder().Append("<p>").Append(_encoder.Encode(S["Thank you for your donation to {0}.", organization])).Append("</p><table style=\"border-collapse:collapse\">");

        foreach (var line in lines)
        {
            text.AppendLine(line);
            html.Append("<tr><td style=\"padding:2px 0\">").Append(_encoder.Encode(line)).Append("</td></tr>");
        }

        html.Append("</table><p>").Append(_encoder.Encode(S["Keep this receipt for your records. You'll also find it under 'Donations' in your account."])).Append("</p>");
        text.AppendLine().AppendLine(S["Keep this receipt for your records. You'll also find it under 'Donations' in your account."]);

        return new CommerceEmailContent
        {
            Subject = S["Your donation receipt {0}: {1}", donation.ReceiptNumber, amount],
            Text = text.ToString(),
            Html = html.ToString(),
        };
    }
}
