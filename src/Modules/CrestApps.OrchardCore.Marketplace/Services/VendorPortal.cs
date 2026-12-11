using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Marketplace.Services;

/// <summary>
/// What a vendor's own page on the storefront account shows, there and through the AI tools: the vendor the signed-in
/// user runs, what it has sold and earned, its payouts and totals, and whether its payout account still has to be set
/// up. It always works on the vendor the user runs and never takes a vendor id. Setting up payouts, which hands out a
/// one-time Stripe link, stays on the page.
/// </summary>
public sealed class VendorPortal
{
    /// <summary>
    /// How many of the latest earnings the page reads.
    /// </summary>
    public const int EarningsRead = 500;

    /// <summary>
    /// How many of the latest payouts the page reads.
    /// </summary>
    public const int PayoutsRead = 100;

    private readonly IVendorStore _vendors;
    private readonly IVendorEarningStore _earnings;
    private readonly IVendorPayoutStore _payouts;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="VendorPortal"/> class.
    /// </summary>
    public VendorPortal(IVendorStore vendors, IVendorEarningStore earnings, IVendorPayoutStore payouts, IServiceProvider services)
    {
        _vendors = vendors;
        _earnings = earnings;
        _payouts = payouts;
        _services = services;
    }

    /// <summary>
    /// Finds the vendor a user runs: the first one they manage.
    /// </summary>
    /// <param name="userId">The signed-in user's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The vendor, or <see langword="null"/> when the user runs none.</returns>
    public async Task<Vendor> FindVendorAsync(string userId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(userId)
            ? null
            : await _vendors.ListByUserAsync(userId, cancellationToken) is { Count: > 0 } vendors ? vendors[0] : null;

    /// <summary>
    /// Builds the vendor's page: its payout account's state is read from Stripe first, when Stripe Connect is on.
    /// </summary>
    /// <param name="vendor">The vendor.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page.</returns>
    public async Task<VendorDashboardViewModel> BuildAsync(Vendor vendor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(vendor);

        var stripe = _services.GetService<StripeConnectVendorService>();

        if (stripe is not null)
        {
            await stripe.RefreshAsync(vendor, cancellationToken);
        }

        var earnings = await _earnings.ListByVendorAsync(vendor.ItemId, EarningsRead, cancellationToken);
        var payouts = await _payouts.ListByVendorAsync(vendor.ItemId, PayoutsRead, cancellationToken);

        return new VendorDashboardViewModel
        {
            Vendor = vendor,
            Earnings = [.. earnings],
            Payouts = [.. payouts],
            Totals = MarketplaceService.GetTotals(earnings),
            CanConnectStripe = stripe is not null && !vendor.PayoutsEnabled,
        };
    }
}
