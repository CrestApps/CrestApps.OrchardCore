using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Skills.Models;

/// <summary>
/// A certification that the people in some roles or in a user audience must hold, such as "every coach holds a valid
/// safeguarding certificate", with the day by which they must hold it.
/// </summary>
public sealed class RequiredCertification : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the unique name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets why the certification is required.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the certification the people must hold.
    /// </summary>
    public string CertificationId { get; set; }

    /// <summary>
    /// Gets or sets the roles whose users must hold it.
    /// </summary>
    public List<string> Roles { get; set; } = [];

    /// <summary>
    /// Gets or sets the name of the user audience whose members must hold it, besides the roles.
    /// </summary>
    public string AudienceName { get; set; }

    /// <summary>
    /// Gets or sets how the day by which a person must hold the certification is set.
    /// </summary>
    public RequiredCertificationDueRule DueRule { get; set; }

    /// <summary>
    /// Gets or sets the day, for <see cref="RequiredCertificationDueRule.FixedDate"/>.
    /// </summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// Gets or sets the number of days, for <see cref="RequiredCertificationDueRule.DaysAfterCovered"/>.
    /// </summary>
    public int DueDays { get; set; }

    /// <summary>
    /// Gets or sets how many days before a certificate expires it is shown as expiring; 0 never.
    /// </summary>
    public int ExpiringDays { get; set; }

    /// <summary>
    /// Gets or sets whether the requirement applies.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets when the requirement was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the requirement was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// How a required certification sets the day by which a person must hold the certification.
/// </summary>
public enum RequiredCertificationDueRule
{
    /// <summary>
    /// From the day the person comes under the requirement.
    /// </summary>
    Immediately,

    /// <summary>
    /// By a fixed day.
    /// </summary>
    FixedDate,

    /// <summary>
    /// Some days after the person comes under the requirement, such as when they are given the role.
    /// </summary>
    DaysAfterCovered,
}
