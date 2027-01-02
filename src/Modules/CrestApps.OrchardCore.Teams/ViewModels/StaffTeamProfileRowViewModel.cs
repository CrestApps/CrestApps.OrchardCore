namespace CrestApps.OrchardCore.Teams.ViewModels;

/// <summary>
/// One team a person is or was in, on their profile.
/// </summary>
public class StaffTeamProfileRowViewModel
{
    public string TeamName { get; set; }

    public string Role { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    public bool IsMain { get; set; }
}
