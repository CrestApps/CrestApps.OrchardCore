namespace CrestApps.OrchardCore.Teams.ViewModels;

/// <summary>
/// One team membership row of the staff editor.
/// </summary>
public class StaffTeamMembershipRowViewModel
{
    public string TeamId { get; set; }

    public string Role { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }
}
