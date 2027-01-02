using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

public class RecurringPlansAdminIndexOptions
{
    public string Search { get; set; }

    public RecurringPlanStatus? Status { get; set; }

    public List<SelectListItem> Statuses { get; set; }
}
