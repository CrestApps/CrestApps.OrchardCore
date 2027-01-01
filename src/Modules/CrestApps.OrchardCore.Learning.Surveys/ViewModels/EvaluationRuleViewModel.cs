using CrestApps.OrchardCore.Learning.Surveys.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Learning.Surveys.ViewModels;

/// <summary>
/// The editor of an evaluation rule.
/// </summary>
public class EvaluationRuleViewModel
{
    /// <summary>
    /// Gets or sets the rule's name.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule asks anyone.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the survey.
    /// </summary>
    public string SurveyId { get; set; }

    /// <summary>
    /// Gets or sets the courses.
    /// </summary>
    public string[] CourseIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the course categories.
    /// </summary>
    public string[] CategoryIds { get; set; } = [];

    /// <summary>
    /// Gets or sets who answers.
    /// </summary>
    public EvaluationRespondent Who { get; set; }

    /// <summary>
    /// Gets or sets how many days after the completion the survey is sent.
    /// </summary>
    public int DaysAfterCompletion { get; set; }

    /// <summary>
    /// Gets or sets the fewest days between two invitations about one learner.
    /// </summary>
    public int MinimumDaysBetween { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the learner can read what their manager answered.
    /// </summary>
    public bool ShareWithLearner { get; set; }

    /// <summary>
    /// Gets or sets the surveys to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Surveys { get; set; } = [];

    /// <summary>
    /// Gets or sets the course categories to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets the chosen courses, as the course picker's initial items.
    /// </summary>
    [BindNever]
    public string CoursesJson { get; set; } = "[]";

    /// <summary>
    /// Gets or sets a value indicating whether the site has staff records, which name a learner's manager.
    /// </summary>
    [BindNever]
    public bool HasStaff { get; set; }
}
