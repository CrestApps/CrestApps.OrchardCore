using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Teams.ViewModels;

/// <summary>
/// The Teams card of the staff editor.
/// </summary>
public class StaffTeamsEditViewModel
{
    public IList<StaffTeamMembershipRowViewModel> Memberships { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> TeamOptions { get; set; } = [];
}
