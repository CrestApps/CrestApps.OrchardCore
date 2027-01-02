using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

public class RecurringPlanDetailViewModel
{
    public RecurringPlan Plan { get; set; }

    public IReadOnlyList<DateOnly> Upcoming { get; set; } = [];

    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether another feature decides what the plan bills, so the plan is only run here, never changed.
    /// </summary>
    public bool IsManagedElsewhere { get; set; }

    /// <summary>
    /// Gets or sets the names and units of the meters the plan's usage charges bill, by id.
    /// </summary>
    public IReadOnlyDictionary<string, UsageMeter> Meters { get; set; } = new Dictionary<string, UsageMeter>();
}
