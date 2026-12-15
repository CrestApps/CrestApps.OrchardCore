using CrestApps.OrchardCore.Rates.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Rates.ViewModels;

public class RatePreviewViewModel
{
    public DateOnly? Date { get; set; }

    public string WorkRoleId { get; set; }

    public string StageId { get; set; }

    public string AccountId { get; set; }

    public string Currency { get; set; }

    public string StaffMemberId { get; set; }

    [BindNever]
    public bool CanViewCost { get; set; }

    [BindNever]
    public RateResolution Result { get; set; }

    [BindNever]
    public string SourceCardName { get; set; }

    [BindNever]
    public string BaseCardName { get; set; }

    [BindNever]
    public IList<SelectListItem> WorkRoles { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Stages { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Accounts { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> StaffMembers { get; set; } = [];

    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; }
}
