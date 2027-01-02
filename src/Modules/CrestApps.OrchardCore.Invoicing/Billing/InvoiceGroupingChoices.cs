using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The choices of an invoice grouping select.
/// </summary>
public static class InvoiceGroupingChoices
{
    /// <summary>
    /// Lists the grouping policies to choose from, with names people read.
    /// </summary>
    /// <param name="policies">The registered policies.</param>
    /// <param name="S">The string localizer.</param>
    /// <param name="selected">The chosen policy.</param>
    /// <param name="withDefault">Whether to offer the site's default first.</param>
    /// <returns>The choices.</returns>
    public static List<SelectListItem> Of(IEnumerable<IInvoiceGroupingPolicy> policies, IStringLocalizer S, string selected, bool withDefault)
    {
        ArgumentNullException.ThrowIfNull(S);

        var choices = new List<SelectListItem>();

        if (withDefault)
        {
            choices.Add(new SelectListItem(S["The site's default"], string.Empty, string.IsNullOrEmpty(selected)));
        }

        foreach (var policy in (policies ?? []).DistinctBy(policy => policy.Name, StringComparer.OrdinalIgnoreCase))
        {
            var text = policy.Name switch
            {
                InvoicingConstants.BillingReview.CombinedPolicy => S["One invoice for all work"].Value,
                InvoicingConstants.BillingReview.SubjectPolicy => S["One invoice per ticket or work order"].Value,
                "Agreement" => S["One invoice per agreement"].Value,
                "Project" => S["One invoice per project"].Value,
                _ => policy.Name,
            };

            choices.Add(new SelectListItem(text, policy.Name, string.Equals(policy.Name, selected, StringComparison.OrdinalIgnoreCase)));
        }

        return choices;
    }
}
