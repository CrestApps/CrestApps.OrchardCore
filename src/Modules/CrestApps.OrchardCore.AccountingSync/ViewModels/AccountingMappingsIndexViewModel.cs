using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.AccountingSync.ViewModels;

public class AccountingMappingsIndexViewModel
{
    public string Search { get; set; }

    public string Kind { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}
