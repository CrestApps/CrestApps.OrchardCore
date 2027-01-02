using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Expenses.ViewModels;

/// <summary>The editor of the expense settings.</summary>
public class ExpenseSettingsViewModel
{
    public int DuplicateWindowDays { get; set; }

    public string ReimbursementPayCodeId { get; set; }

    [BindNever]
    public List<SelectListItem> PayCodes { get; set; }
}
