using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Marketplace.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Marketplace.AI;

/// <summary>
/// Shows a signed-in vendor their own vendor account, as their vendor page on the storefront account does
/// (<see cref="VendorPortal"/>): their earnings held, available and paid out per currency, their recent earnings and
/// payouts, whether payouts are set up, and the link to the vendor page. It acts only on the vendor the caller runs and
/// takes no vendor id. It never returns the one-time Stripe onboarding link nor the Stripe account id: payouts are set up
/// on the vendor page only.
/// </summary>
internal sealed class GetMyVendorAccountTool : MarketplaceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMyVendorAccount";

    private const int Shown = 20;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a signed-in vendor: shows their own earnings held, available and paid out, their recent earnings and payouts, whether payouts are set up, and the link to their vendor page, where payouts are set up. It takes no vendor and works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var portal = services.GetRequiredService<VendorPortal>();

        if (await portal.FindVendorAsync(caller.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken) is not { } vendor)
        {
            return "Nothing was found: you don't run a vendor on this store. The store adds the users who manage a vendor.";
        }

        // As the vendor page: the payout account's state is read from Stripe before it is shown.
        var page = await portal.BuildAsync(vendor, cancellationToken);

        if (await CommitAsync(services, cancellationToken) is { } error)
        {
            return error;
        }

        var earnings = new List<object>();

        foreach (var earning in page.Earnings.OrderByDescending(earning => earning.CreatedUtc).Take(Shown))
        {
            earnings.Add(new
            {
                orderNumber = earning.OrderNumber,
                title = earning.Title,
                kind = ToCamel(earning.Kind.ToString()),
                status = ToCamel(earning.Status.ToString()),
                currency = earning.Currency,
                gross = earning.Gross,
                commission = earning.Commission,
                net = earning.Net,
                holdUntil = await LocalTimeAsync(services, earning.HoldUntilUtc),
                awaitsFulfillment = earning.AwaitsFulfillment,
                paidOut = !string.IsNullOrEmpty(earning.PayoutId),
                createdAt = await LocalTimeAsync(services, earning.CreatedUtc),
            });
        }

        var payouts = new List<object>();

        foreach (var payout in page.Payouts.OrderByDescending(payout => payout.CreatedUtc).Take(Shown))
        {
            payouts.Add(new
            {
                orderNumber = payout.OrderNumber,
                amount = payout.Amount,
                currency = payout.Currency,
                status = ToCamel(payout.Status.ToString()),
                failure = payout.Failure,
                createdAt = await LocalTimeAsync(services, payout.CreatedUtc),
            });
        }

        var vendorPage = GetVendorPagePath(services);

        return Json(new
        {
            vendor = vendor.Name,
            status = ToCamel(vendor.Status.ToString()),
            commissionPercent = vendor.CommissionPercent,
            usesStoreCommission = vendor.CommissionPercent is null,
            payoutsSetUp = vendor.PayoutsEnabled,
            totals = page.Totals.Select(total => new
            {
                currency = total.Currency,
                held = total.Held,
                available = total.Available,
                paidOut = total.PaidOut,
            }),
            totalsCoverLatestEarningsOnly = page.Earnings.Count >= VendorPortal.EarningsRead,
            earnings,
            payouts,
            vendorPage,
            note = page.CanConnectStripe
                ? "Payouts aren't set up yet: the vendor sets them up from their vendor page with the Set Up Payouts button, which opens Stripe."
                : vendor.PayoutsEnabled ? "Payouts are set up; the store pays out what is available." : null,
        });
    }

    private static string GetVendorPagePath(IServiceProvider services)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var linkGenerator = services.GetService<LinkGenerator>();

        if (httpContext is null || linkGenerator is null)
        {
            return null;
        }

        try
        {
            return linkGenerator.GetPathByRouteValues(httpContext, "VendorPortal", values: null);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
