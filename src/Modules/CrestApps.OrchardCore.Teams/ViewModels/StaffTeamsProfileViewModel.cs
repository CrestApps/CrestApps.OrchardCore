namespace CrestApps.OrchardCore.Teams.ViewModels;

/// <summary>
/// The Teams section of the staff profile.
/// </summary>
public class StaffTeamsProfileViewModel
{
    public IList<StaffTeamProfileRowViewModel> Memberships { get; set; } = [];
}
