namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// The settings of a Moodle assignment the site keeps on coursework.
/// </summary>
public sealed class MoodleAssignment
{
    /// <summary>Gets or sets the due date, in UTC.</summary>
    public DateTime? DueUtc { get; set; }

    /// <summary>Gets or sets the most points.</summary>
    public decimal MaxPoints { get; set; } = 100;

    /// <summary>Gets or sets whether it is graded, with points or on a scale.</summary>
    public bool IsGraded { get; set; }

    /// <summary>Gets or sets whether the assignment is graded on a scale, which is not imported.</summary>
    public bool UsesScale { get; set; }

    /// <summary>Gets or sets whether learners write an online text.</summary>
    public bool AcceptsText { get; set; }

    /// <summary>Gets or sets whether learners hand in files.</summary>
    public bool AcceptsFiles { get; set; }

    /// <summary>Gets or sets the most files, or <see langword="null"/> for the default.</summary>
    public int? MaxFiles { get; set; }

    /// <summary>Gets or sets the largest file, in megabytes, or <see langword="null"/> for the default.</summary>
    public int? MaxFileSizeMb { get; set; }

    /// <summary>Gets or sets whether a learner may hand in again.</summary>
    public bool AllowResubmission { get; set; }

    /// <summary>Gets or sets whether handing in completes the activity.</summary>
    public bool CompletesOnSubmit { get; set; }
}
