using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Adds Commerce &gt; Billing Review and Commerce &gt; Billing Posting Rules.
/// </summary>
public sealed class BillingReviewAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public BillingReviewAdminMenu(IStringLocalizer<BillingReviewAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Commerce"], commerce => commerce
                .Add(S["Billing review"], S["Billing review"].PrefixPosition("4.5"), review => review
                    .Id("billingReview")
                    .Action("Index", "BillingReview", new RouteValueDictionary { { "area", InvoicingConstants.Features.Area } })
                    .Permission(InvoicingPermissions.ReviewAccountBilling)
                    .LocalNav())
                .Add(S["Billing posting rules"], S["Billing posting rules"].PrefixPosition("4.55"), rules => rules
                    .Id("billingPostingRules")
                    .Action("Index", "BillingPostingRules", new RouteValueDictionary { { "area", InvoicingConstants.Features.Area } })
                    .Permission(InvoicingPermissions.ReviewBilling)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
