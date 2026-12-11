using CrestApps.OrchardCore.Learning.Programs.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Learning.Programs.ViewModels;

/// <summary>
/// The fields of a required-learning rule the generic record tools read and write: what the rule editor posts.
/// </summary>
public class LearningRequirementFieldsViewModel
{
    /// <summary>
    /// Gets or sets the rule's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets whether the rule runs.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets what is required: Course, LearningPath or CertificationPath.
    /// </summary>
    public string TargetKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the course or path that is required.
    /// </summary>
    public string TargetId { get; set; }

    /// <summary>
    /// Gets or sets the user audience the rule covers, or nothing.
    /// </summary>
    public string AudienceName { get; set; }

    /// <summary>
    /// Gets or sets the named people the rule covers, by user name, separated by commas.
    /// </summary>
    public string UserNames { get; set; }

    /// <summary>
    /// Gets or sets how the due date is set.
    /// </summary>
    public RequiredLearningDueRule DueRule { get; set; }

    /// <summary>
    /// Gets or sets the fixed due date, as yyyy-MM-dd.
    /// </summary>
    public string DueDate { get; set; }

    /// <summary>
    /// Gets or sets the days after being required or hired the learning is due.
    /// </summary>
    public int DueDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets the days before the due date reminders go, separated by commas.
    /// </summary>
    public string ReminderDays { get; set; } = "7, 1";

    /// <summary>
    /// Gets or sets the days after the due date the manager is told, or nothing.
    /// </summary>
    public int? EscalateAfterDays { get; set; }

    /// <summary>
    /// Gets or sets the kinds of what can be required.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TargetKindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the user audiences.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> AudienceNameOptions { get; set; } = [];
}
