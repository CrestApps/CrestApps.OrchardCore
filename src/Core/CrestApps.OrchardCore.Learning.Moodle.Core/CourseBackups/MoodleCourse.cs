namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// The course of a Moodle backup.
/// </summary>
public sealed class MoodleCourse
{
    /// <summary>Gets or sets the Moodle course id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the context id of the course, which its own files (its picture, its summary's pictures) belong to.</summary>
    public string ContextId { get; set; }

    /// <summary>Gets or sets the full name.</summary>
    public string FullName { get; set; }

    /// <summary>Gets or sets the short name.</summary>
    public string ShortName { get; set; }

    /// <summary>Gets or sets the id number, a code the site gave the course.</summary>
    public string IdNumber { get; set; }

    /// <summary>Gets or sets the summary, in HTML.</summary>
    public string Summary { get; set; }

    /// <summary>Gets or sets the course format, such as <c>topics</c> or <c>weeks</c>.</summary>
    public string Format { get; set; }

    /// <summary>Gets or sets the start date, in UTC.</summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>Gets or sets the end date, in UTC.</summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>Gets or sets whether students see the course.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Gets or sets whether completion tracking is on.</summary>
    public bool EnableCompletion { get; set; }

    /// <summary>Gets or sets the Moodle id of the course's category.</summary>
    public string CategoryId { get; set; }

    /// <summary>Gets or sets the name of the course's category. A backup keeps only the category itself, not the categories above it.</summary>
    public string CategoryName { get; set; }

    /// <summary>Gets or sets the most points of the course grade, from the course's grade item.</summary>
    public decimal? GradeMax { get; set; }

    /// <summary>Gets or sets the enrolment methods.</summary>
    public IList<MoodleEnrolment> Enrolments { get; set; } = [];

    /// <summary>Gets or sets the course completion criteria.</summary>
    public IList<MoodleCompletionCriterion> CompletionCriteria { get; set; } = [];

    /// <summary>Gets or sets whether any one of the criteria completes the course, instead of all of them.</summary>
    public bool CompletionAny { get; set; }

    /// <summary>
    /// Gets or sets whether completion tracking is on but the backup has no completion file, so the criteria of the course
    /// are not known. Moodle leaves the file out when an activity was left out of the backup.
    /// </summary>
    public bool CompletionCriteriaMissing { get; set; }
}
