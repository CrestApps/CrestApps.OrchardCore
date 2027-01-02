using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Rates.ViewModels;

public class RateCardGridViewModel
{
    public IList<RateGridCell> Cells { get; set; } = [];

    [BindNever]
    public IList<RateGridAxis> Roles { get; set; } = [];

    [BindNever]
    public IList<RateGridAxis> Stages { get; set; } = [];

    [BindNever]
    public string Currency { get; set; }
}
