namespace CrestApps.OrchardCore.Benchmarks.ProfessionalServices.ReferenceData;

/// <summary>
/// A generated staff member. A benchmark maps it onto the Staff module's staff record and an Orchard user.
/// </summary>
public sealed record GeneratedStaff
{
    /// <summary>
    /// Gets the zero-based position of the record within its kind.
    /// </summary>
    public int Index { get; init; }

    /// <summary>
    /// Gets the stable identifier, such as <c>staff-0001</c>.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the user name of the staff member's user, such as <c>staff0001</c>.
    /// </summary>
    public string UserName { get; init; }

    /// <summary>
    /// Gets the display name.
    /// </summary>
    public string DisplayName { get; init; }

    /// <summary>
    /// Gets the work role, one of <see cref="ProfessionalServicesReferenceVocabulary.WorkRoles"/>.
    /// </summary>
    public string WorkRoleId { get; init; }

    /// <summary>
    /// Gets the team, such as <c>team-1</c>.
    /// </summary>
    public string TeamId { get; init; }

    /// <summary>
    /// Gets the IANA time zone the staff member works in.
    /// </summary>
    public string TimeZoneId { get; init; }

    /// <summary>
    /// Gets the contracted working minutes per working day (Monday to Friday).
    /// </summary>
    public int ContractMinutesPerDay { get; init; }
}
