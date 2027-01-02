using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>The editor of an expense policy.</summary>
public class ExpensePolicyViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string CategoryId { get; set; }

    public string[] RoleNames { get; set; } = [];

    public decimal? LimitPerItem { get; set; }

    public decimal? LimitPerDay { get; set; }

    public decimal? ReceiptRequiredAbove { get; set; }

    public string AllowedCurrencies { get; set; }

    public bool Enabled { get; set; }

    [BindNever]
    public List<SelectListItem> Categories { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Roles { get; set; } = [];
}
