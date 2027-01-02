using CrestApps.OrchardCore.Rates.Models;

namespace CrestApps.OrchardCore.Rates.ViewModels;

public class RateGridCell
{
    public string RoleId { get; set; }

    public string StageId { get; set; }

    public RateLineKind Kind { get; set; }

    public string Value { get; set; }
}
