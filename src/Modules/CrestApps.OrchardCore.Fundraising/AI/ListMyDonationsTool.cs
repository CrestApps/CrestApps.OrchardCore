using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Fundraising.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Fundraising.AI;

/// <summary>
/// For a signed-in donor: lists their own donations, newest first, with the campaign, amount, refunds, receipt number and
/// the link to each receipt, as the account's Donations page does (<c>AccountDonationsController</c>, which reads
/// <see cref="IDonationStore.ListByDonorAsync"/> for the signed-in user). It acts only for the signed-in person, never takes
/// another donor's id, and needs no permission beyond being signed in, as the page.
/// </summary>
internal sealed class ListMyDonationsTool : FundraisingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyDonations";

    private const string DonationsRouteName = "AccountDonations";
    private const string ReceiptRouteName = "AccountDonationReceipt";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "page": { "type": "integer", "description": "The page to return, from 1." },
        "pageSize": { "type": "integer", "description": "How many donations per page, up to 50 (default 20)." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For the signed-in donor: lists their own donations, newest first, with the campaign, amount, refunds, receipt number and the link to print each receipt, plus the link to their Donations page.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // As the Donations page: the donor is the signed-in user, by their id.
        var userId = caller.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (string.IsNullOrEmpty(userId))
        {
            return NotAllowedMessage;
        }

        var (page, pageSize) = ReadPaging(arguments);
        var all = (await services.GetRequiredService<IDonationStore>().ListByDonorAsync(userId, cancellationToken))
            .Where(donation => string.Equals(donation.DonorUserId, userId, StringComparison.Ordinal))
            .OrderByDescending(donation => donation.CreatedUtc)
            .ToList();
        var items = new List<object>();

        foreach (var donation in all.Skip((page - 1) * pageSize).Take(pageSize))
        {
            items.Add(new
            {
                id = donation.ItemId,
                campaign = donation.CampaignTitle,
                campaignId = donation.CampaignId,
                amount = donation.Amount,
                currency = donation.Currency,
                refunded = donation.Refunded == 0m ? (decimal?)null : donation.Refunded,
                fullyRefunded = donation.Amount > 0m && donation.Refunded >= donation.Amount ? true : (bool?)null,
                tribute = donation.Tribute,
                taxDeductible = donation.TaxDeductible,
                receiptNumber = donation.ReceiptNumber,
                receiptUrl = GetPath(services, ReceiptRouteName, new { id = donation.ItemId }, $"/account/donations/{Uri.EscapeDataString(donation.ItemId ?? string.Empty)}/receipt"),
                orderNumber = donation.OrderNumber,
                givenAt = await LocalTimeAsync(services, donation.CreatedUtc),
            });
        }

        return Json(new
        {
            items,
            total = all.Count,
            page,
            pageSize,
            truncated = (page - 1) * pageSize + items.Count < all.Count,
            donationsUrl = GetPath(services, DonationsRouteName, new { }, "/account/donations"),
            message = all.Count == 0 ? "You have made no donations while signed in." : null,
        });
    }

    // The storefront page's link through its route, or its fixed address under the site's path.
    private static string GetPath(IServiceProvider services, string routeName, object values, string fallback)
        => GetAdminPath(services, routeName, values)
            ?? $"{services.GetService<IHttpContextAccessor>()?.HttpContext?.Request.PathBase}{fallback}";
}
