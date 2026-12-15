using CrestApps.OrchardCore.Skills.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Skills.ViewModels;

/// <summary>
/// The fields of the required certification editor, shared by its cards.
/// </summary>
public class RequiredCertificationEditViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets why the certification is required.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the certification that is required.
    /// </summary>
    public string CertificationId { get; set; }

    /// <summary>
    /// Gets or sets the roles whose users must hold it.
    /// </summary>
    public string[] Roles { get; set; } = [];

    /// <summary>
    /// Gets or sets the user audience whose members must hold it.
    /// </summary>
    public string AudienceName { get; set; }

    /// <summary>
    /// Gets or sets how the due day is set.
    /// </summary>
    public RequiredCertificationDueRule DueRule { get; set; }

    /// <summary>
    /// Gets or sets the due day, for a fixed day.
    /// </summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// Gets or sets the days after a person comes under the requirement.
    /// </summary>
    public int DueDays { get; set; }

    /// <summary>
    /// Gets or sets how many days before expiry a certificate is shown as expiring.
    /// </summary>
    public int ExpiringDays { get; set; }

    /// <summary>
    /// Gets or sets whether the requirement applies.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the certifications to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CertificationOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the roles to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> RoleOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the audiences to choose from; empty when User Audiences is off.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> AudienceOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets whether User Audiences is on.
    /// </summary>
    [BindNever]
    public bool AudiencesEnabled { get; set; }
}
