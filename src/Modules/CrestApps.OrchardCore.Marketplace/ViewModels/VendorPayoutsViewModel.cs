using CrestApps.OrchardCore.Marketplace.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Marketplace.ViewModels;

/// <summary>
/// The page that lists every payout of a vendor.
/// </summary>
public class VendorPayoutsViewModel
{
    /// <summary>
    /// Gets or sets the vendor.
    /// </summary>
    [BindNever]
    public Vendor Vendor { get; set; }

    /// <summary>
    /// Gets or sets the page of payouts, the latest first.
    /// </summary>
    [BindNever]
    public AdminListContext<VendorPayout> List { get; set; }
}
