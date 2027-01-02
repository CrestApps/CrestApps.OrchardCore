using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

public class RecurringPlanRowViewModel
{
    public RecurringPlan Plan { get; set; }

    public bool CanEdit { get; set; }
}
