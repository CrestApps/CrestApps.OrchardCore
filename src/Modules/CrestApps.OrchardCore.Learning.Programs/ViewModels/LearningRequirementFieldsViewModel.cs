using CrestApps.OrchardCore.Learning.Programs.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Learning.Programs.ViewModels;

/// <summary>
/// The fields of a required learning rule as its AI record kind reads and writes them: those of the rule's page.
/// </summary>
public class LearningRequirementFieldsViewModel
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the rule is applied.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the kind of what is required.
    /// </summary>
    public string TargetKind { get; set; }

    /// <summary>
    /// Gets or sets what is required: its title or id.
    /// </summary>
    public string TargetId { get; set; }

    /// <summary>
    /// Gets or sets the audience it is required of.
    /// </summary>
    public string AudienceName { get; set; }

    /// <summary>
    /// Gets or sets the user names of other people it is required of, separated by commas.
    /// </summary>
    public string UserNames { get; set; }

    /// <summary>
    /// Gets or sets how the due date is set.
    /// </summary>
    public RequiredLearningDueRule DueRule { get; set; }

    /// <summary>
    /// Gets or sets the due day, as <c>yyyy-MM-dd</c>, for a fixed date.
    /// </summary>
    public string DueDate { get; set; }

    /// <summary>
    /// Gets or sets the number of days, for the rules that count days.
    /// </summary>
    public int DueDays { get; set; }

    /// <summary>
    /// Gets or sets how many days before the due date reminders are sent, separated by commas.
    /// </summary>
    public string ReminderDays { get; set; }

    /// <summary>
    /// Gets or sets how many days after the due date the manager is told.
    /// </summary>
    public int? EscalateAfterDays { get; set; }

    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TargetKindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the audiences to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> AudienceNameOptions { get; set; } = [];
}
