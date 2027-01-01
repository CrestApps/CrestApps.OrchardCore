namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// An enrolment method of a Moodle course.
/// </summary>
public sealed class MoodleEnrolment
{
    /// <summary>Gets or sets the plugin, such as <c>manual</c>, <c>self</c>, <c>guest</c> or <c>cohort</c>.</summary>
    public string Method { get; set; }

    /// <summary>Gets or sets whether the method is on.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets whether the method has a password (a self enrolment key). The password itself is never read.</summary>
    public bool HasPassword { get; set; }

    /// <summary>Gets or sets how long an enrolment lasts, in seconds, or 0 for no end.</summary>
    public long EnrolPeriodSeconds { get; set; }

    /// <summary>Gets or sets whether the method takes new enrolments (a self enrolment's <c>customint6</c>).</summary>
    public bool AllowsNewEnrolments { get; set; } = true;

    /// <summary>Gets or sets the name the enrolment instance was given, or <see langword="null"/>.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the Moodle id of the cohort of a cohort sync (<c>customint1</c>).</summary>
    public string CohortId { get; set; }

    /// <summary>Gets or sets the id number of the cohort of a cohort sync, when the backup carries it.</summary>
    public string CohortIdNumber { get; set; }

    /// <summary>Gets or sets the name of the cohort of a cohort sync, when the backup carries it.</summary>
    public string CohortName { get; set; }
}
