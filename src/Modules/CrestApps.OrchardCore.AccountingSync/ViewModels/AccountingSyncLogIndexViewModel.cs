using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

public class AccountingSyncLogIndexViewModel
{
    public string Search { get; set; }

    public string Kind { get; set; }

    public string Status { get; set; }

    [BindNever]
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an accounting package is chosen, so entries can be sent.
    /// </summary>
    [BindNever]
    public bool HasProvider { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}
