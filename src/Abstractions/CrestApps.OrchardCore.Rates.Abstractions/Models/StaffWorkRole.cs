namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// The work role a staff member bills as when a piece of work names none, kept on the staff member.
/// </summary>
public sealed class StaffWorkRole
{
    /// <summary>
    /// Gets or sets the id of the work role, or <see langword="null"/> for none.
    /// </summary>
    public string DefaultWorkRoleId { get; set; }
}
