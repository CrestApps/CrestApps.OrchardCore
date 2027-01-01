using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of the limit of a kind of garnishment order.
/// </summary>
public class GarnishmentLimitViewModel
{
    public GarnishmentType Type { get; set; }

    public DateOnly? FirstDay { get; set; }

    public DateOnly? LastDay { get; set; }

    public decimal? LimitPercent { get; set; }

    public decimal? LimitPercentWithDependents { get; set; }

    public decimal? ArrearsPoints { get; set; }

    public decimal? ProtectedWeeklyAmount { get; set; }

    public int? Priority { get; set; }

    public string Source { get; set; }

    public string SourcePage { get; set; }
}
