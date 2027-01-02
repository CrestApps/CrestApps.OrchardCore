using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

public class RecurringPlansAdminIndexViewModel
{
    public RecurringPlansAdminIndexOptions Options { get; set; } = new();

    public AdminListContext List { get; set; }

    public bool CanCreate { get; set; }
}
