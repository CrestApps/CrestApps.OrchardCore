namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// The people whose plans a user may see.
/// </summary>
public sealed class ResourcePlanScope
{
    /// <summary>
    /// Gets or sets whether the user sees everybody.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the staff members the user sees, when not everybody.
    /// </summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; } = [];

    /// <summary>
    /// Gets whether the scope covers a person's plan; a booking of a work role (no person) is always covered.
    /// </summary>
    /// <param name="staffMemberId">The person, or <see langword="null"/>.</param>
    /// <returns>Whether it does.</returns>
    public bool Allows(string staffMemberId)
        => All || string.IsNullOrEmpty(staffMemberId) || StaffMemberIds.Contains(staffMemberId, StringComparer.Ordinal);
}
