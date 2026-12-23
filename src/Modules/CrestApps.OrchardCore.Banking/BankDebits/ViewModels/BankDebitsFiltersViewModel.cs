using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Banking.BankDebits.ViewModels;

/// <summary>
/// The filters of the list of bank debits.
/// </summary>
public class BankDebitsFiltersViewModel
{
    /// <summary>
    /// Gets or sets the statuses to choose from.
    /// </summary>
    public IList<SelectListItem> StatusOptions { get; set; } = [];
}
