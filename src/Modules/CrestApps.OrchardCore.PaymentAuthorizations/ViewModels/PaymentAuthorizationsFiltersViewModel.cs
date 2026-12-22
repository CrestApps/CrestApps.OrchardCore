using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The filters of the payment authorizations list.
/// </summary>
public class PaymentAuthorizationsFiltersViewModel
{
    /// <summary>
    /// Gets or sets the states to filter by.
    /// </summary>
    public IList<SelectListItem> StatusOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the payment rails to filter by.
    /// </summary>
    public IList<SelectListItem> RailOptions { get; set; } = [];
}
