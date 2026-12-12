using CrestApps.OrchardCore.Psa.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Psa.ViewModels;

public class PsaSettingsViewModel
{
    public TimeApprovalPeriod TimeApprovalPeriod { get; set; }

    public List<PsaDeskStageViewModel> Desks { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Stages { get; set; } = [];
}

public class PsaDeskStageViewModel
{
    public string DeskId { get; set; }

    [BindNever]
    public string DeskName { get; set; }

    public string StageId { get; set; }
}
