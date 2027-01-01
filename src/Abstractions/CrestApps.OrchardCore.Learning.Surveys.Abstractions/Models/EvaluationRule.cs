using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Learning.Surveys.Models;

/// <summary>
/// Asks a learner, or their manager, to answer a survey some days after the learner completes a course.
/// </summary>
public sealed class EvaluationRule : CatalogItem, IDisplayTextAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// The most days after the completion a rule may ask.
    /// </summary>
    public const int MaximumDays = 730;

    /// <summary>
    /// Gets or sets the rule's name.
    /// </summary>
    public string DisplayText { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the rule asks anyone. When it is off, no completion is scheduled and what is
    /// already scheduled is skipped.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the survey to answer.
    /// </summary>
    public string SurveyId { get; set; }

    /// <summary>
    /// Gets or sets the courses the rule is for. With no course and no category it is for every course.
    /// </summary>
    public IList<string> CourseIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the course categories the rule is for, with the categories under them.
    /// </summary>
    public IList<string> CategoryIds { get; set; } = [];

    /// <summary>
    /// Gets or sets who answers.
    /// </summary>
    public EvaluationRespondent Who { get; set; }

    /// <summary>
    /// Gets or sets how many days after the completion the survey is sent.
    /// </summary>
    public int DaysAfterCompletion { get; set; } = 30;

    /// <summary>
    /// Gets or sets the fewest days between two invitations of the rule about one learner, so a person who completes several
    /// courses in a week isn't asked about each of them. Zero asks about every course.
    /// </summary>
    public int MinimumDaysBetween { get; set; } = 30;

    /// <summary>
    /// Gets or sets a value indicating whether the learner may read what their manager answered.
    /// </summary>
    public bool ShareWithLearner { get; set; }

    /// <summary>
    /// Gets or sets when the rule was created, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }
}
