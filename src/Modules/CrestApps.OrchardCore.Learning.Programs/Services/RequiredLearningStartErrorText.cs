using CrestApps.OrchardCore.Learning.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// Says why a run could not enroll someone in what is required of them.
/// </summary>
public sealed class RequiredLearningStartErrorText
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredLearningStartErrorText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RequiredLearningStartErrorText(IStringLocalizer<RequiredLearningStartErrorText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the reason as a sentence.
    /// </summary>
    /// <param name="error">The error kept with the person's state: a code of <see cref="EnrollmentErrors"/>, or a sentence
    /// of the target.</param>
    /// <returns>The sentence, or <see langword="null"/> without an error.</returns>
    public string Get(string error)
        => error switch
        {
            null or "" => null,
            EnrollmentErrors.CourseNotFound => S["The course does not exist or is not published."],
            EnrollmentErrors.PrerequisitesNotMet => S["The course's prerequisites are not met."],
            EnrollmentErrors.Busy => S["The enrollment was being changed by someone else. The next run tries again."],

            // A target that refuses with a sentence says it itself.
            _ => error.Contains(' ') ? error : S["The enrollment was refused."],
        };
}
