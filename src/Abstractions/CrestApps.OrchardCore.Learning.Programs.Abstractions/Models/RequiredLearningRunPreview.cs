namespace CrestApps.OrchardCore.Learning.Programs.Models;

/// <summary>
/// What a run of a required learning rule would do now.
/// </summary>
public sealed class RequiredLearningRunPreview
{
    /// <summary>
    /// Gets or sets why the rule can't run, such as an audience that no longer exists, or <see langword="null"/>.
    /// </summary>
    public string Problem { get; set; }

    /// <summary>
    /// Gets or sets how many people the rule covers.
    /// </summary>
    public int Covered { get; set; }

    /// <summary>
    /// Gets or sets the people it would be required of from now on.
    /// </summary>
    public IReadOnlyList<RequiredLearningRunPerson> Required { get; set; } = [];

    /// <summary>
    /// Gets or sets the ids of the users it would no longer be required of.
    /// </summary>
    public IReadOnlyList<string> Released { get; set; } = [];

    /// <summary>
    /// Gets or sets the people it was required of before who are not enrolled, and whom the run would try to enroll.
    /// </summary>
    public IReadOnlyList<RequiredLearningRunPerson> ToStart { get; set; } = [];

    /// <summary>
    /// Gets or sets the people it was required of before who are enrolled but were never told, and whom the run tells.
    /// </summary>
    public IReadOnlyList<RequiredLearningRunPerson> ToTell { get; set; } = [];
}
